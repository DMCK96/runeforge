using Runeforge.Core.Geometry;
using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Copies a frame and its subtree under unique names, at the end of the frame list.</summary>
public sealed record DuplicateFrame(string Name, string? NewName = null) : ProjectCommand
{
    public override string Description => $"Duplicate {Name}";

    public override Project Apply(Project project)
    {
        CommandGuards.Existing(project, Name);
        if (NewName is not null)
        {
            CommandGuards.ValidName(NewName);
            if (project.Contains(NewName))
                throw new CommandRejectedException($"A frame named '{NewName}' already exists.");
        }

        var used = project.Frames.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        string Unused(string baseName)
        {
            var candidate = baseName;
            for (var counter = 2; used.Contains(candidate); counter++)
                candidate = baseName + counter;
            used.Add(candidate);
            return candidate;
        }

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var original in FrameHierarchy.Subtree(project, Name))
        {
            map[original] = original == Name && NewName is not null
                ? Unused(NewName)
                : Unused(original + "_copy");
        }

        string? Remap(string? value) => value is not null && map.TryGetValue(value, out var copy) ? copy : value;

        var copies = FrameHierarchy.Subtree(project, Name).Select(original =>
        {
            var frame = project.Find(original)!;
            return frame with
            {
                Name = map[original],
                Parent = original == Name ? frame.Parent : Remap(frame.Parent),
                RelativeTo = Remap(frame.RelativeTo),
                ExtraAnchors = frame.ExtraAnchors.Count == 0
                    ? frame.ExtraAnchors
                    : [.. frame.ExtraAnchors.Select(a => a with { RelativeTo = Remap(a.RelativeTo) })],
                SourceName = null,
                SourceLocation = null,
                Anonymous = false,
            };
        }).ToArray();

        var editor = project.Editor;
        var copiedObjects = editor.DesignObjects
            .Where(d => map.ContainsKey(d.FrameName))
            .Select(d => d with { FrameName = map[d.FrameName] });

        return project with
        {
            Frames = [.. project.Frames, .. copies],
            Editor = editor with { DesignObjects = [.. editor.DesignObjects, .. copiedObjects] },
        };
    }
}
