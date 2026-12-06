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
    private readonly Dictionary<string, string> _chunkSources = new(StringComparer.Ordinal);
    private readonly HashSet<string> _usedNames = new(StringComparer.Ordinal);
    private readonly WidgetMethods _methods;
    private int _version;
    private int _layoutVersion = -1;
    private readonly Dictionary<SimObject, FrameRect?> _rects = [];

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
        _lua.Globals["__logError"] = DynValue.NewCallback((_, args) =>
        {
            Errors.Add($"C_Logger.Error: {args[0].CastToString()}");
            return DynValue.Nil;
        });
        _lua.DoString(BaseLibrary.Source, null, "base-library");
        ApiLibrary.Install(this);
        ItemApi.Install(this);

        _methods = new WidgetMethods(this);
        _lua.Globals["CreateFrame"] = DynValue.NewCallback((_, args) => CreateFrameFromLua(args), "CreateFrame");

        UIParent = Create(SimKind.Frame, "UIParent", null, null);
        UIParent.Width = Screen.Width;
        UIParent.Height = Screen.Height;
    }

    public Screen Screen { get; }

    public SimProfile Profile { get; }

    /// <summary>True when the simulated UI is the login screens (GlueXML), which is what <c>InGlue()</c> reports.</summary>
    public bool InGlue { get; set; }

    /// <summary>What the API layer reads: the player, realms and client settings the panel sees.</summary>
    public MockData Data { get; set; } = MockGenerators.Default();

    /// <summary>Whether a texture file exists in the client; <c>GetTexture</c> reports nil for one that does not. Null accepts everything.</summary>
    public Func<string, bool>? TextureExists { get; set; }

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
        var chunkMatch = System.Text.RegularExpressions.Regex.Match(message, @"^(.*?):\((\d+),(\d+)-(\d+)\)");
        if (chunkMatch.Success && _chunkSources.TryGetValue(chunkMatch.Groups[1].Value, out var wrapped))
        {
            source = wrapped;
            groups = [chunkMatch.Groups[2].Value, chunkMatch.Groups[3].Value];
        }
        else if (located.Success && Files?.ReadText(located.Groups[1].Value) is { } fileText)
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

        // MoonSharp's span for a failed call starts at the last character of the callee's name (or at the ':' of a method
        // call) and runs to the closing parenthesis, so the callee is found by reading backwards from the span start.
        var text = lines[line];
        var rest = text[column..];
        string kind;
        string name;
        var method = System.Text.RegularExpressions.Regex.Match(rest, @"^:\s*([A-Za-z_]\w*)\s*\(");
        if (method.Success)
        {
            kind = "method";
            name = method.Groups[1].Value;
        }
        else
        {
            var prefix = text[..Math.Min(text.Length, column + 1)];
            var chained = System.Text.RegularExpressions.Regex.Match(prefix, @"([A-Za-z_]\w*(?:\s*[.:]\s*[A-Za-z_]\w*)*)$");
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

    /// <summary>Sets a global string, as the client's string tables would.</summary>
    public void DefineString(string name, string value) => _lua.Globals[name] = DynValue.NewString(value);

    public string? GlobalString(string name)
    {
        var value = Global(name);
        return value.IsNil() ? null : value.CastToString();
    }

    /// <summary>
    /// Sets the Lua globals listed under <c>globals</c> in the mock data: strings and values the client engine supplies
    /// (such as realm expansion names) that no UI file defines.
    /// </summary>
    public void ApplyDataGlobals()
    {
        if (Data.Get("globals") is not System.Text.Json.Nodes.JsonObject globals)
            return;

        foreach (var (name, node) in globals)
        {
            if (node is not System.Text.Json.Nodes.JsonValue value)
                continue;

            if (value.TryGetValue<string>(out var text))
                _lua.Globals[name] = DynValue.NewString(text);
            else if (MockData.AsNumber(value) is { } number)
                _lua.Globals[name] = DynValue.NewNumber(number);
            else if (value.TryGetValue<bool>(out var flag))
                _lua.Globals[name] = DynValue.NewBoolean(flag);
        }
    }

    public SimObject? Find(string name) => Global(name) is { Type: DataType.Table } table ? ResolveTable(table.Table) : null;

    internal SimObject? ResolveTable(Table table) => _byTable.GetValueOrDefault(table);

    /// <summary>
    /// Templated instances whose template scripts are running: objects their scripts create under them belong to the
    /// template, as the frames the template declares do.
    /// </summary>
    private readonly Stack<SimObject> _initialising = new();

    private static bool IsWithin(SimObject? item, SimObject ancestor)
    {
        for (var at = item; at is not null; at = at.Parent)
        {
            if (at == ancestor)
                return true;
        }

        return false;
    }

    /// <summary>
    /// An estimate of the size a font string's text takes: the font object's height (or the string's own), 0.55 of it per
    /// visible character across and 1.2 of it per line down. Colour and texture codes take no room. The client measures
    /// with the real font; the editor does not have it, so this keeps layout that depends on text sizes plausible.
    /// </summary>
    internal (double Width, double Height) TextSize(SimObject item)
    {
        if (string.IsNullOrEmpty(item.Text))
            return (0, 0);

        var fontHeight = FontHeight(item.FontObject) ?? item.FontSize;
        var visible = System.Text.RegularExpressions.Regex.Replace(item.Text, @"\|c[0-9a-fA-F]{8}|\|r|\|T[^|]*\|t", string.Empty);
        var lines = visible.Split('\n');
        return (Math.Ceiling(lines.Max(l => l.Length) * fontHeight * 0.55), Math.Ceiling(fontHeight * 1.2 * lines.Length));
    }

    /// <summary>The frame or region a Lua value is, or null when it is not one.</summary>
    public SimObject? ObjectOf(DynValue value) =>
        value.Type == DataType.Table ? _byTable.GetValueOrDefault(value.Table) : null;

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
        if (_initialising.TryPeek(out var initialising) && IsWithin(parent, initialising))
            item.TemplateOwner = initialising;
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
        var aliased = typeName switch
        {
            "SimpleHTML" or "GameTooltip" => "Frame",
            "ScrollingMessageFrame" => "MessageFrame",
            "PlayerModel" or "DressUpModel" or "TabardModel" => "Model",
            _ => typeName,
        };
        if (!Enum.TryParse<SimKind>(aliased, ignoreCase: true, out var kind) || kind is SimKind.Texture or SimKind.FontString)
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

    /// <summary>
    /// Runs a typed slash command the way the client does: the command (case does not matter) is looked up among the
    /// <c>SLASH_&lt;KEY&gt;&lt;n&gt;</c> globals and <c>SlashCmdList[KEY]</c> is called with the rest of the line. Returns false,
    /// and records an error, when no command is registered under that name.
    /// </summary>
    public bool RunSlashCommand(string line)
    {
        var trimmed = line.Trim();
        var space = trimmed.IndexOf(' ');
        var command = space < 0 ? trimmed : trimmed[..space];
        var rest = space < 0 ? string.Empty : trimmed[(space + 1)..].Trim();
        foreach (var pair in _lua.Globals.Pairs)
        {
            if (pair.Key.Type != DataType.String || pair.Value.Type != DataType.String
                || System.Text.RegularExpressions.Regex.Match(pair.Key.String, @"^SLASH_(.+?)\d+$") is not { Success: true } match
                || !string.Equals(pair.Value.String, command, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (_lua.Globals.Get("SlashCmdList") is not { Type: DataType.Table } list
                || list.Table.Get(match.Groups[1].Value) is not { Type: DataType.Function } handler)
            {
                continue;
            }

            try
            {
                _lua.Call(handler, DynValue.NewString(rest));
            }
            catch (ScriptRuntimeException ex)
            {
                Errors.Add($"slash {command}: {NameTheCall(ex.DecoratedMessage, null)}");
            }

            return true;
        }

        Errors.Add($"unknown slash command {command}");
        return false;
    }

    /// <summary>Runs the mock data's <c>startup</c> entries in order: a line starting with <c>/</c> is a slash command, anything else is Lua.</summary>
    public void RunStartup()
    {
        foreach (var node in Data.GetArray("startup") ?? [])
        {
            if (node is System.Text.Json.Nodes.JsonValue value && value.TryGetValue<string>(out var entry))
                RunAction(entry);
        }
    }

    /// <summary>Runs one startup action: a slash command when it starts with <c>/</c>, Lua otherwise.</summary>
    public void RunAction(string entry)
    {
        if (entry.TrimStart().StartsWith('/'))
            RunSlashCommand(entry);
        else
            Run(entry, "startup");
    }

    /// <summary>Addon messages the panel sent with <c>SendAddonMessage</c>, in order.</summary>
    public List<SentAddonMessage> SentAddonMessages { get; } = [];

    /// <summary>
    /// Delivers the mock data's <c>addonMessages</c> in order as <c>CHAT_MSG_ADDON</c> whispers from the player, the way
    /// the server's replies reach a panel. Entries without a prefix or message are skipped.
    /// </summary>
    public void DeliverAddonMessages()
    {
        var player = Data.GetString("player.name", "Unknown") ?? "Unknown";
        foreach (var node in Data.GetArray("addonMessages") ?? [])
        {
            if (node is System.Text.Json.Nodes.JsonObject message
                && message["prefix"] is System.Text.Json.Nodes.JsonValue prefix && prefix.TryGetValue<string>(out var prefixText)
                && message["message"] is System.Text.Json.Nodes.JsonValue body && body.TryGetValue<string>(out var bodyText))
            {
                FireEvent("CHAT_MSG_ADDON", prefixText, bodyText, "WHISPER", player);
            }
        }
    }

    /// <summary>Delivers an event to every frame registered for it: <c>OnEvent(self, event, ...)</c>.</summary>
    public void FireEvent(string name, params object?[] arguments)
    {
        var values = arguments.Select(ToDyn).ToArray();
        foreach (var item in _objects.ToArray())
        {
            if (item.Events.Contains(name) || item.AllEvents)
                CallScript(item, "OnEvent", [DynValue.NewString(name), .. values]);
            if (item.HookedEvents.Contains(name))
                CallMethod(item, name, values);
        }
    }

    /// <summary>A frame's name, or the nearest named ancestor and its own type when it has none.</summary>
    internal static string Describe(SimObject item)
    {
        if (item.Name is { Length: > 0 } name)
            return name;

        for (var parent = item.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent.Name is { Length: > 0 } parentName)
                return $"{parentName}>{item.TypeName}";
        }

        return item.TypeName;
    }

    /// <summary>Calls <c>item[method](item, ...)</c> when the frame has such a function.</summary>
    internal void CallMethod(SimObject item, string method, DynValue[] arguments)
    {
        var function = item.Table.Get(method);
        if (function.Type != DataType.Function)
            return;

        try
        {
            _lua.Call(function, [DynValue.NewTable(item.Table), .. arguments]);
        }
        catch (ScriptRuntimeException ex)
        {
            Errors.Add($"{Describe(item)}:{method}: {NameTheCall(ex.DecoratedMessage, null)}");
        }
        catch (InternalErrorException ex)
        {
            Errors.Add($"{Describe(item)}:{method}: engine error (MoonSharp): {ex.Message}");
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
                Errors.Add($"{Describe(item)}:{script}: {NameTheCall(ex.DecoratedMessage, null)}");
            }
            catch (InternalErrorException ex)
            {
                Errors.Add($"{Describe(item)}:{script}: engine error (MoonSharp): {ex.Message}");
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

    /// <summary>
    /// The resolved rectangle of one frame or region, or null when it cannot be placed. Only the frames it depends on (its
    /// parents and anchor targets, transitively) are laid out, and the results are kept until the tree next changes: a
    /// panel asks for sizes thousands of times while it builds itself, and laying out every frame for each question is
    /// what made loading large panels slow.
    /// </summary>
    internal FrameRect? RectOf(SimObject item)
    {
        if (_layoutVersion != _version)
        {
            _rects.Clear();
            _layoutVersion = _version;
        }

        if (_rects.TryGetValue(item, out var cached))
            return cached;

        var closure = LayoutClosure(item);
        var layout = LayoutResolver.Resolve(Build(closure, clip: false));
        foreach (var member in closure)
            _rects[member] = layout.Rects.TryGetValue(InternalName(member), out var rect) ? rect : null;
        return _rects[item];
    }

    private HashSet<SimObject> LayoutClosure(SimObject item)
    {
        var closure = new HashSet<SimObject>();
        var pending = new Stack<SimObject>();
        pending.Push(item);
        while (pending.Count > 0)
        {
            var next = pending.Pop();
            if (next == UIParent || !closure.Add(next))
                continue;

            if (next.Parent is { } parent)
                pending.Push(parent);
            foreach (var point in next.Points)
            {
                if (point.RelativeTo is { } target)
                    pending.Push(target);
            }
        }

        return closure;
    }
}
