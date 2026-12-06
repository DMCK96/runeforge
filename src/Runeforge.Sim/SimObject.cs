using MoonSharp.Interpreter;

namespace Runeforge.Sim;

/// <summary>Which client's API the simulator imitates.</summary>
public enum SimProfile
{
    /// <summary>Stock 3.3.5a: methods added after 3.3.5 (<c>SetSize</c>, <c>SetShown</c>, <c>SetAtlas</c>) do not exist.</summary>
    Stock335,

    /// <summary>Ascension's client, which adds retail-style methods to the 3.3.5a widgets.</summary>
    Ascension,
}

/// <summary>The widget types the simulator models.</summary>
public enum SimKind
{
    Frame,
    Button,
    CheckButton,
    EditBox,
    ScrollFrame,
    Slider,
    StatusBar,
    Model,
    Cooldown,
    MessageFrame,
    Texture,
    FontString,
}

/// <summary>One anchor set by <c>SetPoint</c>.</summary>
public sealed record SimPoint(string Point, SimObject? RelativeTo, string RelativePoint, double X, double Y);

/// <summary>A frame or region of the live simulated UI. Its Lua face is <see cref="Table"/>.</summary>
public sealed class SimObject
{
    internal SimObject(SimWorld world, SimKind kind, string? name, SimObject? parent, Table table, int serial)
    {
        World = world;
        Kind = kind;
        Name = name;
        Parent = parent;
        Table = table;
        Serial = serial;
    }

    public SimWorld World { get; }

    public SimKind Kind { get; }

    public string? Name { get; internal set; }

    public SimObject? Parent { get; internal set; }

    /// <summary>
    /// The instance whose inherited template created this object, or null when the panel wrote or created it itself. The
    /// client recreates such objects from the template, so exporters leave them out.
    /// </summary>
    public SimObject? TemplateOwner { get; internal set; }

    public Table Table { get; }

    internal int Serial { get; }

    /// <summary>The name this object has in a snapshot: its global name, made unique when the game reused one.</summary>
    internal string UniqueName { get; set; } = string.Empty;

    public bool IsRegion => Kind is SimKind.Texture or SimKind.FontString;

    public List<SimObject> Children { get; } = [];

    public List<SimObject> Regions { get; } = [];

    public List<SimPoint> Points { get; } = [];

    public SimObject? AllPointsTarget { get; internal set; }

    public bool SetAllPoints { get; internal set; }

    public double Width { get; internal set; }

    public double Height { get; internal set; }

    public bool Shown { get; internal set; } = true;

    public double Alpha { get; internal set; } = 1;

    public double Scale { get; internal set; } = 1;

    public string? Strata { get; internal set; }

    public int? Level { get; internal set; }

    public int Id { get; internal set; }

    public bool MouseEnabled { get; internal set; }

    public string? Inherits { get; internal set; }

    public string? Text { get; internal set; }

    public string? Texture { get; internal set; }

    /// <summary>The atlas name set with <c>SetAtlas</c>, when the texture came from one.</summary>
    public string? Atlas { get; internal set; }

    public double[]? TexCoords { get; internal set; }

    public double[]? Color { get; internal set; }

    public string? BlendMode { get; internal set; }

    public string DrawLayer { get; internal set; } = "ARTWORK";

    public string? JustifyH { get; internal set; }

    public string? JustifyV { get; internal set; }

    public string? FontPath { get; internal set; }

    public double FontSize { get; internal set; } = 12;

    public string? FontObject { get; internal set; }

    public bool Enabled { get; internal set; } = true;

    /// <summary>A button's visual state: NORMAL, or PUSHED while held.</summary>
    public string ButtonState { get; internal set; } = "NORMAL";

    public double Min { get; internal set; }

    public double Max { get; internal set; } = 1;

    public double Value { get; internal set; }

    public string? BarTexture { get; internal set; }

    public Dictionary<string, DynValue> Attributes { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, DynValue> Scripts { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, List<DynValue>> Hooks { get; } = new(StringComparer.Ordinal);

    /// <summary>Events registered with Ascension's <c>HookEvent</c>: each is delivered by calling the method of the same name.</summary>
    public bool AllEvents { get; set; }

    public double HorizontalScroll { get; set; }

    /// <summary>The <c>ButtonText</c> region of a button: the label the client draws, which <c>SetText</c> keeps in step.</summary>
    public SimObject? ButtonFontString { get; internal set; }

    public HashSet<string> HookedEvents { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Events { get; } = new(StringComparer.Ordinal);

    /// <summary>The widget tag it was declared as when that differs from its kind (DressUpModel, ScrollingMessageFrame).</summary>
    public string? Tag { get; internal set; }

    public string TypeName => Tag ?? Kind.ToString();

    /// <summary>True when this object and every ancestor is shown.</summary>
    public bool IsVisible
    {
        get
        {
            for (var at = this; at is not null; at = at.Parent)
            {
                if (!at.Shown)
                    return false;
            }

            return true;
        }
    }
}
