using Runeforge.Core.Models;
using Runeforge.Sim;

namespace Runeforge.Desktop.Assets;

/// <summary>One tab of a panel: its design state id and name, and the startup actions that open it.</summary>
public sealed record AddonTab(string Id, string Name, IReadOnlyList<string> Startup);

/// <summary>The tabs a panel is previewed with, read from the mock data's <c>tabs</c>: <c>[{ "id", "name", "startup": [...] }]</c>.</summary>
public static class AddonTabs
{
    /// <summary>The tabs in the data, or a single tab with id <c>main</c> when it lists none.</summary>
    public static IReadOnlyList<AddonTab> FromData(MockData data)
    {
        var tabs = new List<AddonTab>();
        foreach (var node in data.GetArray("tabs") ?? [])
        {
            if (node is not System.Text.Json.Nodes.JsonObject tab || tab["id"]?.GetValue<string>() is not { Length: > 0 } id)
                continue;

            var startup = (tab["startup"] as System.Text.Json.Nodes.JsonArray ?? [])
                .Select(entry => entry?.GetValue<string>()).OfType<string>().ToArray();
            tabs.Add(new AddonTab(id, tab["name"]?.GetValue<string>() ?? id, startup));
        }

        return tabs.Count > 0 ? tabs : [new AddonTab("main", "Main", [])];
    }
}

/// <summary>A game client to load the base UI from: its UI files and its folder.</summary>
public sealed record ClientEnvironment(IReadOnlyList<GameUiEntry> Entries, string Root);

/// <summary>
/// Runs an addon from a folder on disk, mounted where the client would load it (<c>Interface\AddOns\&lt;folder&gt;</c>), on
/// top of the client's base UI when one is given. Each tab runs in a fresh world (the data's <c>startup</c>, then the
/// tab's own, then the mock addon messages) and the snapshots merge into one project with a design state per tab.
/// </summary>
public static class AddonSimulation
{
    public static Project Run(string addonFolder, string tocFile, MockData data, IReadOnlyList<AddonTab> tabs, ClientEnvironment? client,
        out IReadOnlyList<string> errors)
    {
        var addon = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(addonFolder)));
        var mount = $@"Interface\AddOns\{addon}\";
        var allErrors = new List<string>();
        var snapshots = new List<(AddonTab Tab, Project Project)>();
        using var clientFiles = client is null ? null : new ClientFileSource(client.Entries, null, GameUiCatalog.DiscoverArchives(client.Root));
        foreach (var tab in tabs)
        {
            var files = new AddonFileSource(mount, addonFolder, clientFiles);
            var world = new SimWorld(null, SimProfile.Ascension) { Files = files, Data = data };
            if (client is not null)
            {
                world.TextureExists = file => clientFiles!.TextureExists(file, client.Root);
                SimulationSession.LoadClientEnvironment(world, client.Entries, files, glue: false, skip: null, addon);
            }
            else
            {
                world.ApplyDataGlobals();
            }

            var environmentErrors = world.Errors.Count;
            var before = world.Objects.Count;
            var tocPath = mount + tocFile;
            if (files.ReadText(tocPath) is null)
            {
                allErrors.Add($"[{tab.Name}] {tocPath}: toc file not found");
                continue;
            }

            world.LoadToc(tocPath);
            world.RunStartup();
            foreach (var action in tab.Startup)
                world.RunAction(action);
            world.DeliverAddonMessages();
            allErrors.AddRange(world.Errors.Skip(environmentErrors).Select(e => $"[{tab.Name}] {e}"));
            snapshots.Add((tab, world.Snapshot(before)));
        }

        errors = allErrors;
        return Merge(addon, tabs, snapshots);
    }

    private static Project Merge(string name, IReadOnlyList<AddonTab> tabs, List<(AddonTab Tab, Project Project)> snapshots)
    {
        var order = new List<string>();
        var shownIn = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var definitions = new Dictionary<string, FrameDef>(StringComparer.Ordinal);
        foreach (var (tab, project) in snapshots)
        {
            var visible = EffectivelyVisible(project);
            var inert = InertRoots(project);
            foreach (var frame in project.Frames)
            {
                if (inert.Contains(frame.Name))
                    continue;

                if (!definitions.ContainsKey(frame.Name))
                {
                    order.Add(frame.Name);
                    definitions[frame.Name] = frame;
                    shownIn[frame.Name] = [];
                }

                if (visible.Contains(frame.Name))
                {
                    if (shownIn[frame.Name].Count == 0)
                        definitions[frame.Name] = frame;
                    shownIn[frame.Name].Add(tab.Id);
                }
            }
        }

        var designObjects = new List<DesignObjectMetadata>();
        var frames = new List<FrameDef>();
        foreach (var frameName in order)
        {
            var frame = definitions[frameName];
            var states = shownIn[frameName];
            if (states.Count > 0 && states.Count < snapshots.Count)
            {
                frame = frame with { Visible = true };
                designObjects.Add(new DesignObjectMetadata { FrameName = frameName, StateIds = [.. states] });
            }

            frames.Add(frame);
        }

        return new Project
        {
            Name = name,
            Frames = frames,
            Editor = new EditorMetadata
            {
                DesignStates = [.. tabs.Select(t => new DesignState { Id = t.Id, Name = t.Name })],
                ActiveDesignStateId = tabs.Count > 0 ? tabs[0].Id : null,
                DesignObjects = designObjects,
            },
        };
    }

    /// <summary>
    /// Anonymous top-level frames with no size, no paint and nothing under them: event listeners and other helper frames
    /// an addon makes. They have no layout to edit, and exporting them would add empty unnamed frames to the window file.
    /// </summary>
    private static HashSet<string> InertRoots(Project project)
    {
        var parents = project.Frames.Where(f => f.Parent is not null).Select(f => f.Parent!).ToHashSet(StringComparer.Ordinal);
        return project.Frames
            .Where(f => f.Parent is null && f.Anonymous && f.Width == 0 && f.Height == 0 && f.Visual is null && f.Inherits is null && !parents.Contains(f.Name))
            .Select(f => f.Name)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static HashSet<string> EffectivelyVisible(Project project)
    {
        var byName = project.Frames.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.First());
        var visible = new HashSet<string>(StringComparer.Ordinal);
        foreach (var frame in project.Frames)
        {
            var shown = true;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var at = frame; at is not null && seen.Add(at.Name); at = at.Parent is { } parent ? byName.GetValueOrDefault(parent) : null)
                shown &= at.Visible;
            if (shown)
                visible.Add(frame.Name);
        }

        return visible;
    }

    /// <summary>Serves the addon folder under its client mount point and everything else from the client.</summary>
    private sealed class AddonFileSource(string mount, string folder, IFileSource? client) : IFileSource
    {
        private readonly FolderFileSource _folder = new(folder);

        public string? ReadText(string path)
        {
            var normalized = DictionaryFileSource.Normalize(path);
            if (normalized.StartsWith(mount, StringComparison.OrdinalIgnoreCase)
                && _folder.ReadText(normalized[mount.Length..]) is { } text)
            {
                return text;
            }

            return client?.ReadText(path);
        }
    }
}
