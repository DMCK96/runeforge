using Runeforge.Core.Models;
using Runeforge.Sim;

namespace Runeforge.Desktop.Assets;

/// <summary>
/// Runs one panel from a game client in the Lua simulator against mock data and hands back the frames it built. The client's
/// base UI (GlueXML or FrameXML) is loaded first so the panel finds its templates and helper Lua; the panel is loaded last so
/// everything it created can be told apart from the environment.
/// </summary>
public sealed class SimulationSession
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
        var world = new SimWorld(null, SimProfile.Ascension) { Files = files, Data = Data };
        World = world;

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

        var environment = _target.Path.Contains("\\GlueXML\\", StringComparison.OrdinalIgnoreCase)
            ? "Interface\\GlueXML\\GlueXML.toc"
            : "Interface\\FrameXML\\FrameXML.toc";
        if (files.ReadText(environment) is not null)
            world.LoadToc(environment, path => path.Equals(targetPath, StringComparison.OrdinalIgnoreCase));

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

    public IReadOnlyList<string> Errors => World?.Errors ?? [];

    public IReadOnlyDictionary<string, int> Missing => World?.Missing ?? new SortedDictionary<string, int>();
}
