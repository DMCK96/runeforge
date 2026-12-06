using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>What differs between two projects, reported by frame name.</summary>
public sealed record ChangeSet(
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Removed,
    IReadOnlyList<string> Changed,
    bool OrderChanged,
    bool MetadataChanged)
{
    /// <summary>The change set of two identical projects.</summary>
    public static ChangeSet Empty { get; } = new([], [], [], false, false);

    /// <summary>True when nothing differs.</summary>
    public bool IsEmpty =>
        Added.Count == 0 && Removed.Count == 0 && Changed.Count == 0 && !OrderChanged && !MetadataChanged;

    /// <summary>Compares two projects. Pure function of its arguments.</summary>
    public static ChangeSet Between(Project before, Project after)
    {
        var beforeByName = before.Frames.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.First());
        var afterByName = after.Frames.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.First());

        var added = after.Frames.Select(f => f.Name).Where(n => !beforeByName.ContainsKey(n)).ToArray();
        var removed = before.Frames.Select(f => f.Name).Where(n => !afterByName.ContainsKey(n)).ToArray();
        var changed = before.Frames.Select(f => f.Name)
            .Where(n => afterByName.TryGetValue(n, out var now) && now != beforeByName[n])
            .ToArray();

        var commonBefore = before.Frames.Select(f => f.Name).Where(afterByName.ContainsKey);
        var commonAfter = after.Frames.Select(f => f.Name).Where(beforeByName.ContainsKey);
        var orderChanged = !commonBefore.SequenceEqual(commonAfter);

        var metadataChanged = !(before with { Frames = after.Frames }).Equals(after);

        return new ChangeSet(added, removed, changed, orderChanged, metadataChanged);
    }
}
