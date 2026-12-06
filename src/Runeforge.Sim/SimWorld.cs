using System.Globalization;
using MoonSharp.Interpreter;
using Runeforge.Core.Geometry;
using Runeforge.Core.Models;

namespace Runeforge.Sim;

/// <summary>
/// A running copy of the WoW 3.3.5a UI: a Lua environment, the live frame tree it builds, an event bus and a manual
/// clock. Everything is deterministic; time only moves when <see cref="Advance"/> is called.
/// </summary>
public sealed partial class SimWorld
{
    private readonly Script _lua = new(CoreModules.Preset_SoftSandbox);
    private readonly Dictionary<Table, SimObject> _byTable = [];
    private readonly List<SimObject> _objects = [];
    private readonly HashSet<string> _usedNames = new(StringComparer.Ordinal);
    private readonly WidgetMethods _methods;
    private int _version;
    private int _layoutVersion = -1;
    private LayoutResult? _layout;
    private Project? _layoutProject;

    public SimWorld(Screen? screen = null, SimProfile profile = SimProfile.Stock335)
    {
        Screen = screen ?? Screen.Default;
        Profile = profile;
        _lua.Options.DebugPrint = _ => { };
        _lua.Globals["print"] = DynValue.NewCallback((_, args) =>
        {
            Output.Add(string.Join('\t', Enumerable.Range(0, args.Count).Select(i => args[i].ToPrintString())));
            return DynValue.Nil;
        });
        _lua.Globals["GetTime"] = DynValue.NewCallback((_, _) => DynValue.NewNumber(Time));
        _lua.Globals["GetScreenWidth"] = DynValue.NewCallback((_, _) => DynValue.NewNumber(Screen.Width));
        _lua.Globals["GetScreenHeight"] = DynValue.NewCallback((_, _) => DynValue.NewNumber(Screen.Height));
        _lua.Globals["__missing"] = DynValue.NewCallback((_, args) =>
        {
            var name = args[0].CastToString();
            Missing[name] = Missing.GetValueOrDefault(name) + 1;
            return DynValue.Nil;
        });
        _lua.DoString(BaseLibrary.Source, null, "base-library");
        ApiLibrary.Install(this);

        _methods = new WidgetMethods(this);
        _lua.Globals["CreateFrame"] = DynValue.NewCallback((_, args) => CreateFrameFromLua(args), "CreateFrame");

        UIParent = Create(SimKind.Frame, "UIParent", null, null);
        UIParent.Width = Screen.Width;
        UIParent.Height = Screen.Height;
    }

    public Screen Screen { get; }

    public SimProfile Profile { get; }

    /// <summary>What the API layer reads: the player, realms and client settings the panel sees.</summary>
    public MockData Data { get; set; } = MockGenerators.Default();

    public SimObject UIParent { get; }

    /// <summary>Lua errors, in order, each prefixed with the chunk that raised it.</summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// APIs a panel called that the simulator does not implement, with call counts. Names starting with <c>C_</c> are
    /// absorbed (the call returns nil) so a panel that merely probes a namespace keeps running.
    /// </summary>
    public SortedDictionary<string, int> Missing { get; } = new(StringComparer.Ordinal);

    /// <summary>What <c>print</c> wrote.</summary>
    public List<string> Output { get; } = [];

    /// <summary>Simulated seconds since the world was created.</summary>
    public double Time { get; private set; }

    /// <summary>Every frame and region in creation order, UIParent first.</summary>
    public IReadOnlyList<SimObject> Objects => _objects;

    internal Script Lua => _lua;

    internal int Version => _version;

    internal void Touch() => _version++;

    /// <summary>Runs Lua. Returns false, and records the error, when it raises one.</summary>
    public bool Run(string code, string chunkName = "chunk")
    {
        try
        {
            _lua.DoString(code, null, chunkName);
            return true;
        }
        catch (ScriptRuntimeException ex)
        {
            Errors.Add($"{chunkName}: {NameTheCall(ex.DecoratedMessage, code)}");
        }
        catch (SyntaxErrorException ex)
        {
            Errors.Add($"{chunkName}: {ex.DecoratedMessage}");
        }
        catch (InternalErrorException ex)
        {
            Errors.Add($"{chunkName}: engine error (MoonSharp): {ex.Message}");
        }

        return false;
    }

    /// <summary>
    /// MoonSharp reports "attempt to call a nil value" without saying what was called. The client says
    /// "attempt to call global 'X' (a nil value)", so the position in the message is used to find X in the source, which is
    /// <paramref name="code"/> or, for an error inside a loaded file, that file. A call to an undefined global is also
    /// counted in <see cref="Missing"/>.
    /// </summary>
    private string NameTheCall(string message, string? code)
    {
        const string plain = "attempt to call a nil value";
        if (!message.Contains(plain, StringComparison.Ordinal))
            return message;

        var located = System.Text.RegularExpressions.Regex.Match(message, @"([^\s:][^:]*?\.lua):\((\d+),(\d+)-(\d+)\)");
        string? source = code;
        string[] groups;
        if (located.Success && Files?.ReadText(located.Groups[1].Value) is { } fileText)
        {
            source = fileText;
            groups = [located.Groups[2].Value, located.Groups[3].Value];
        }
        else
        {
            var plainPosition = System.Text.RegularExpressions.Regex.Match(message, @"\((\d+),(\d+)-(\d+)\)");
            if (!plainPosition.Success || source is null)
                return message;
            groups = [plainPosition.Groups[1].Value, plainPosition.Groups[2].Value];
        }

        var lines = source.Split('\n');
        var line = int.Parse(groups[0], CultureInfo.InvariantCulture) - 1;
        var column = int.Parse(groups[1], CultureInfo.InvariantCulture) - 1;
        if (line < 0 || line >= lines.Length || column < 0 || column > lines[line].Length)
            return message;

        var rest = lines[line][column..];
        string kind;
        string name;
        var member = System.Text.RegularExpressions.Regex.Match(rest, @"^[.:]\s*([A-Za-z_]\w*)\s*\(");
        if (member.Success)
        {
            kind = rest[0] == ':' ? "method" : "field";
            name = member.Groups[1].Value;
        }
        else
        {
            var chained = System.Text.RegularExpressions.Regex.Match(rest, @"^([A-Za-z_]\w*(?:\s*[.:]\s*[A-Za-z_]\w*)*)\s*\(");
            if (!chained.Success)
                return message;

            var path = chained.Groups[1].Value.Replace(" ", string.Empty);
            var lastSeparator = path.LastIndexOfAny([':', '.']);
            if (lastSeparator < 0)
            {
                kind = "global";
                name = path;
                Missing[path] = Missing.GetValueOrDefault(path) + 1;
            }
            else
            {
                kind = path[lastSeparator] == ':' ? "method" : "field";
                name = path[(lastSeparator + 1)..];
                if (kind == "field" && !path[..lastSeparator].Contains('.') && Global(path[..lastSeparator]) is { Type: DataType.Table })
                    Missing[path] = Missing.GetValueOrDefault(path) + 1;
            }
        }

        return message.Replace(plain, $"attempt to call {kind} '{name}' (a nil value)");
    }

    public DynValue Global(string name) => _lua.Globals.Get(name);

    public string? GlobalString(string name)
    {
        var value = Global(name);
        return value.IsNil() ? null : value.CastToString();
    }

    public SimObject? Find(string name) => Global(name) is { Type: DataType.Table } table ? ResolveTable(table.Table) : null;

    internal SimObject? ResolveTable(Table table) => _byTable.GetValueOrDefault(table);

    internal SimObject Resolve(DynValue value) =>
        value.Type == DataType.Table && _byTable.TryGetValue(value.Table, out var found)
            ? found
            : throw new ScriptRuntimeException("Usage: the method must be called on a frame or region (use ':' not '.').");

    internal SimObject Create(SimKind kind, string? name, SimObject? parent, string? inherits)
    {
        var table = new Table(_lua);
        table.MetaTable = _methods.MetaTableFor(kind);
        var item = new SimObject(this, kind, name, parent, table, _objects.Count)
        {
            Inherits = inherits,
        };
        item.UniqueName = name is { Length: > 0 } && _usedNames.Add(name) ? name : $"{(name is { Length: > 0 } ? name : kind.ToString())}#{item.Serial}";
        _usedNames.Add(item.UniqueName);
        _byTable[table] = item;
        _objects.Add(item);
        if (parent is not null)
        {
            if (item.IsRegion)
                parent.Regions.Add(item);
            else
                parent.Children.Add(item);
        }

        if (name is not null)
            _lua.Globals[name] = DynValue.NewTable(table);
        Touch();
        return item;
    }

    private DynValue CreateFrameFromLua(CallbackArguments args)
    {
        var typeName = args.Count > 0 ? args[0].CastToString() : null;
        if (!Enum.TryParse<SimKind>(typeName, ignoreCase: true, out var kind) || kind is SimKind.Texture or SimKind.FontString)
            throw new ScriptRuntimeException($"CreateFrame: Unknown frame type '{typeName}'");

        var name = args.Count > 1 && !args[1].IsNil() ? args[1].CastToString() : null;
        var parent = args.Count > 2 && args[2].Type == DataType.Table ? ResolveTable(args[2].Table) : UIParent;
        var inherits = args.Count > 3 && !args[3].IsNil() ? args[3].CastToString() : null;
        return DynValue.NewTable((inherits is null
            ? Create(kind, name, parent ?? UIParent, null)
            : CreateWithTemplate(kind, name, parent ?? UIParent, inherits)).Table);
    }

    /// <summary>Moves the clock forward and runs every visible frame's <c>OnUpdate</c> with the elapsed time.</summary>
    public void Advance(double seconds)
    {
        Time += seconds;
        foreach (var item in _objects.ToArray())
        {
            if (!item.IsRegion && item.IsVisible && item.Scripts.ContainsKey("OnUpdate"))
                CallScript(item, "OnUpdate", DynValue.NewNumber(seconds));
        }
    }

    /// <summary>Delivers an event to every frame registered for it: <c>OnEvent(self, event, ...)</c>.</summary>
    public void FireEvent(string name, params object?[] arguments)
    {
        var values = arguments.Select(ToDyn).ToArray();
        foreach (var item in _objects.ToArray())
        {
            if (item.Events.Contains(name))
                CallScript(item, "OnEvent", [DynValue.NewString(name), .. values]);
        }
    }

    internal void CallScript(SimObject item, string script, params DynValue[] arguments)
    {
        var handlers = new List<DynValue>();
        if (item.Scripts.TryGetValue(script, out var main))
            handlers.Add(main);
        if (item.Hooks.TryGetValue(script, out var hooks))
            handlers.AddRange(hooks);

        foreach (var handler in handlers)
        {
            try
            {
                _lua.Call(handler, [DynValue.NewTable(item.Table), .. arguments]);
            }
            catch (ScriptRuntimeException ex)
            {
                Errors.Add($"{item.Name ?? item.TypeName}:{script}: {NameTheCall(ex.DecoratedMessage, null)}");
            }
            catch (InternalErrorException ex)
            {
                Errors.Add($"{item.Name ?? item.TypeName}:{script}: engine error (MoonSharp): {ex.Message}");
            }
        }
    }

    private static DynValue ToDyn(object? value) => value switch
    {
        null => DynValue.Nil,
        string s => DynValue.NewString(s),
        bool b => DynValue.NewBoolean(b),
        int i => DynValue.NewNumber(i),
        double d => DynValue.NewNumber(d),
        SimObject o => DynValue.NewTable(o.Table),
        _ => DynValue.NewString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty),
    };

    /// <summary>The resolved layout of the current frame tree, recomputed only after the tree changed.</summary>
    internal (Project Project, LayoutResult Layout) Layout()
    {
        if (_layout is null || _layoutVersion != _version)
        {
            _layoutProject = Snapshot();
            _layout = LayoutResolver.Resolve(_layoutProject);
            _layoutVersion = _version;
        }

        return (_layoutProject!, _layout);
    }
}
