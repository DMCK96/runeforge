using Runeforge.Core.Models;
using Runeforge.Sim;

namespace Runeforge.Desktop.Assets;

/// <summary>
/// Runs one panel from a game client in the Lua simulator against mock data and hands back the frames it built. The client's
/// base UI (GlueXML or FrameXML) is loaded first so the panel finds its templates and helper Lua; the panel is loaded last so
/// everything it created can be told apart from the environment.
/// </summary>
public sealed partial class SimulationSession
{
    private readonly IReadOnlyList<GameUiEntry> _entries;
    private readonly GameUiEntry _target;

    public SimulationSession(IReadOnlyList<GameUiEntry> entries, GameUiEntry target)
    {
        _entries = entries;
        _target = target;
        Data = MockGenerators.Default();
        Events = DefaultEvents(target);
    }

    public GameUiEntry Target => _target;

    public MockData Data { get; set; }

    /// <summary>The client's texture paths without extension, so <c>GetTexture</c> can tell a missing file from an existing one.</summary>
    public IReadOnlySet<string>? Textures { get; set; }

    public static HashSet<string> ScanTextures(string clientRoot) => new(
        GameUiCatalog.Scan(clientRoot, null, [".blp", ".tga"]).Select(e => TextureKey(e.Path)), StringComparer.OrdinalIgnoreCase);

    private static string TextureKey(string path)
    {
        var normalized = DictionaryFileSource.Normalize(path);
        var dot = normalized.LastIndexOf('.');
        return dot > normalized.LastIndexOf((char)92) ? normalized[..dot] : normalized;
    }

    /// <summary>Events fired after the panel loads, one per entry, as the game would when its screen opens.</summary>
    public IReadOnlyList<string> Events { get; set; }

    public SimWorld? World { get; private set; }

    public Project? Panel { get; private set; }

    public static IReadOnlyList<string> DefaultEvents(GameUiEntry target) =>
        target.Path.Contains("RealmList", StringComparison.OrdinalIgnoreCase)
            ? ["OPEN_REALM_LIST"]
            : ["ADDON_LOADED", "VARIABLES_LOADED", "PLAYER_LOGIN", "PLAYER_ENTERING_WORLD"];

    /// <summary>Builds a fresh world, loads the environment and the panel, fires the events and snapshots the panel.</summary>
    public bool Run()
    {
        var files = new ClientFileSource(_entries);
        var world = new SimWorld(null, SimProfile.Ascension) { Files = files, Data = Data, InGlue = _target.Path.Contains((char)92 + "GlueXML" + (char)92, StringComparison.OrdinalIgnoreCase) };
        World = world;
        if (Textures is { } textures)
            world.TextureExists = file => textures.Contains(TextureKey(file));

        var targetPath = DictionaryFileSource.Normalize(_target.Path);
        foreach (var entry in _entries.Where(e => e.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                                                  && (e.Path.Contains("\\FrameXML\\", StringComparison.OrdinalIgnoreCase)
                                                      || e.Path.Contains("\\GlueXML\\", StringComparison.OrdinalIgnoreCase)
                                                      || e.Path.Contains("\\SharedXML\\", StringComparison.OrdinalIgnoreCase)
                                                      || e.Addon.Equals(_target.Addon, StringComparison.OrdinalIgnoreCase))))
        {
            if (files.ReadText(entry.Path) is { } text)
                world.RegisterTemplates(text);
        }

        if (files.ReadText("Interface\\FrameXML\\GlobalStrings.lua") is not null)
            world.LoadFile("Interface\\FrameXML\\GlobalStrings.lua");

        world.ApplyDataGlobals();
        LoadSharedXml(world, files);

        var environment = _target.Path.Contains("\\GlueXML\\", StringComparison.OrdinalIgnoreCase)
            ? "Interface\\GlueXML\\GlueXML.toc"
            : "Interface\\FrameXML\\FrameXML.toc";
        if (files.ReadText(environment) is not null)
            world.LoadToc(environment, path => ReplacedByTarget(path, targetPath));

        var directory = _target.Path[..(_target.Path.LastIndexOf((char)92) + 1)];
        foreach (var sibling in _entries.Where(e => e.Path.StartsWith(directory, StringComparison.OrdinalIgnoreCase)
                                                    && e.Path.IndexOf((char)92, directory.Length) < 0
                                                    && e.Path.EndsWith("Templates.xml", StringComparison.OrdinalIgnoreCase)
                                                    && !e.Path.Equals(_target.Path, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase))
        {
            world.LoadFile(sibling.Path);
        }

        _environmentErrors = world.Errors.Count;
        var before = world.Objects.Count;
        var ok = world.LoadFile(targetPath);
        foreach (var name in Events)
            world.FireEvent(name);

        Panel = world.Snapshot(before) with { Name = Path.GetFileNameWithoutExtension(_target.FileName) };
        Panel = ShowTopLevel(Panel);
        return ok;
    }

    /// <summary>Panels start hidden and a script shows them; for design the top-level frames are shown.</summary>
    private static Project ShowTopLevel(Project project) =>
        project with
        {
            Frames = [.. project.Frames.Select(f => f.Parent is null && !f.Visible && f.Kind != FrameKind.TEXTURE ? f with { Visible = true } : f)],
        };

    /// <summary>
    /// Carries the user's edits across a re-run: for every frame present before and after, the geometry and visibility the
    /// user changed since <paramref name="baseline"/> (the last run's result) is applied to <paramref name="fresh"/>;
    /// frames the user added are kept and frames the user deleted stay deleted.
    /// </summary>
    public static Project ReapplyEdits(Project baseline, Project edited, Project fresh)
    {
        var baselineByName = baseline.Frames.ToDictionary(f => f.Name, StringComparer.Ordinal);
        var editedByName = edited.Frames.ToDictionary(f => f.Name, StringComparer.Ordinal);
        var freshNames = fresh.Frames.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);

        var frames = new List<FrameDef>();
        foreach (var frame in fresh.Frames)
        {
            if (baselineByName.ContainsKey(frame.Name) && !editedByName.ContainsKey(frame.Name))
                continue;

            if (baselineByName.TryGetValue(frame.Name, out var before) && editedByName.TryGetValue(frame.Name, out var after))
            {
                frames.Add(frame with
                {
                    Width = after.Width != before.Width ? after.Width : frame.Width,
                    Height = after.Height != before.Height ? after.Height : frame.Height,
                    Point = after.Point != before.Point ? after.Point : frame.Point,
                    RelativeTo = after.RelativeTo != before.RelativeTo ? after.RelativeTo : frame.RelativeTo,
                    RelativePoint = after.RelativePoint != before.RelativePoint ? after.RelativePoint : frame.RelativePoint,
                    OffsetX = after.OffsetX != before.OffsetX ? after.OffsetX : frame.OffsetX,
                    OffsetY = after.OffsetY != before.OffsetY ? after.OffsetY : frame.OffsetY,
                    Visible = after.Visible != before.Visible ? after.Visible : frame.Visible,
                });
            }
            else
            {
                frames.Add(frame);
            }
        }

        frames.AddRange(edited.Frames.Where(f => !baselineByName.ContainsKey(f.Name) && !freshNames.Contains(f.Name)));
        return fresh with { Frames = frames, Editor = edited.Editor };
    }

    /// <summary>
    /// True for the target itself and for the stock file an addon-style panel replaces: a panel at
    /// <c>GlueXML\RealmList\RealmList.xml</c> stands in for <c>GlueXML\RealmList.xml</c>, which the toc still lists.
    /// </summary>
    private static bool ReplacedByTarget(string path, string target)
    {
        if (path.Equals(target, StringComparison.OrdinalIgnoreCase))
            return true;

        var separator = (char)92;
        var fileName = path[(path.LastIndexOf(separator) + 1)..];
        var directory = path[..(path.LastIndexOf(separator) + 1)];
        return target.EndsWith(separator + fileName, StringComparison.OrdinalIgnoreCase)
               && target.StartsWith(directory, StringComparison.OrdinalIgnoreCase);
    }

    private int _environmentErrors;

    /// <summary>Errors raised while loading the client's base UI before the panel; they are the environment's, not the panel's.</summary>
    public int EnvironmentErrors => _environmentErrors;

    /// <summary>The errors the client's base UI raised while loading, for diagnosing the environment.</summary>
    public IReadOnlyList<string> EnvironmentProblems => World is null ? [] : [.. World.Errors.Take(_environmentErrors)];

    /// <summary>Errors from loading the panel and firing its events.</summary>
    public IReadOnlyList<string> Errors => World is null ? [] : [.. World.Errors.Skip(_environmentErrors)];

    public IReadOnlyDictionary<string, int> Missing => World?.Missing ?? new SortedDictionary<string, int>();
}
