using Runeforge.Core.Geometry;
using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Deletes a frame with its whole subtree, or only the frame when its children are kept.</summary>
public sealed record DeleteFrame(string Name, bool KeepChildren = false) : ProjectCommand
{
    public override string Description => $"Delete {Name}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Existing(project, Name);
        var removed = KeepChildren
            ? new HashSet<string>(StringComparer.Ordinal) { Name }
            : [.. FrameHierarchy.Subtree(project, Name)];
        foreach (var name in removed)
        {
            if (project.Editor.IsLocked(name))
                throw new CommandRejectedException($"Frame '{name}' is locked.");
        }

        var frames = project.Frames
            .Where(f => !removed.Contains(f.Name))
            .Select(f => KeepChildren && f.Parent == Name ? f with { Parent = frame.Parent } : f)
            .ToArray();

        var editor = project.Editor;
        var next = project with
        {
            Frames = frames,
            Editor = editor with
            {
                DesignObjects = [.. editor.DesignObjects.Where(d => !removed.Contains(d.FrameName))],
                Groups = [.. editor.Groups.Select(g => g with { Members = [.. g.Members.Where(m => !removed.Contains(m))] })],
                LockedElements = [.. editor.LockedElements.Where(n => !removed.Contains(n))],
                DesignOrder = [.. editor.DesignOrder.Where(n => !removed.Contains(n))],
            },
        };
        return AnchorRepair.Fix(next);
    }
}
