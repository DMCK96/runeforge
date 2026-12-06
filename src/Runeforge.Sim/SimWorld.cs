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
    private readonly WidgetMethods _methods;
    private int _version;
    private int _layoutVersion = -1;
    private LayoutResult? _layout;
    private Project? _layoutProject;

    public SimWorld(Screen? screen = null)
    {
        Screen = screen ?? Screen.Default;
        _lua.Options.DebugPrint = _ => { };
        _lua.Globals["print"] = DynValue.NewCallback((_, args) =>
        {
            Output.Add(string.Join('\t', Enumerable.Range(0, args.Count).Select(i => args[i].ToPrintString())));
            return DynValue.Nil;
        });
        _lua.Globals["GetTime"] = DynValue.NewCallback((_, _) => DynValue.NewNumber(Time));
        _lua.Globals["GetScreenWidth"] = DynValue.NewCallback((_, _) => DynValue.NewNumber(Screen.Width));
        _lua.Globals["GetScreenHeight"] = DynValue.NewCallback((_, _) => DynValue.NewNumber(Screen.Height));
        _lua.DoString(BaseLibrary.Source, null, "base-library");

        _methods = new WidgetMethods(this);
        _lua.Globals["CreateFrame"] = DynValue.NewCallback((_, args) => CreateFrameFromLua(args), "CreateFrame");

        UIParent = Create(SimKind.Frame, "UIParent", null, null);
        UIParent.Width = Screen.Width;
        UIParent.Height = Screen.Height;
    }

    public Screen Screen { get; }

    public SimObject UIParent { get; }

    /// <summary>Lua errors, in order, each prefixed with the chunk that raised it.</summary>
    public List<string> Errors { get; } = [];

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

        return false;
    }

    /// <summary>
    /// MoonSharp reports "attempt to call a nil value" without saying what was called. The client says
    /// "attempt to call method 'X' (a nil value)", so the position in the message is used to find X in the source.
    /// </summary>
    private static string NameTheCall(string message, string code)
    {
        const string plain = "attempt to call a nil value";
        var at = message.IndexOf(plain, StringComparison.Ordinal);
        if (at < 0)
            return message;

        var position = System.Text.RegularExpressions.Regex.Match(message, @"\((\d+),(\d+)-(\d+)\)");
        if (!position.Success)
            return message;

        var lines = code.Split('\n');
        var line = int.Parse(position.Groups[1].Value, CultureInfo.InvariantCulture) - 1;
        var column = int.Parse(position.Groups[2].Value, CultureInfo.InvariantCulture) - 1;
        if (line < 0 || line >= lines.Length || column < 0 || column > lines[line].Length)
            return message;

        var called = System.Text.RegularExpressions.Regex.Match(lines[line][column..], @"^[^()]*?([:.])\s*([A-Za-z_]\w*)\s*\(");
        if (!called.Success)
            return message;

        var kind = called.Groups[1].Value == ":" ? "method" : "field";
        return message.Replace(plain, $"attempt to call {kind} '{called.Groups[2].Value}' (a nil value)");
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
        if (!Enum.TryParse<SimKind>(typeName, ignoreCase: false, out var kind) || kind is SimKind.Texture or SimKind.FontString)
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
                Errors.Add($"{item.Name ?? item.TypeName}:{script}: {ex.DecoratedMessage}");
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
