using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Re-anchors frames whose anchors point at missing frames or form a cycle.</summary>
public static class AnchorRepair
{
    /// <summary>
    /// Returns the project with every dangling or cyclic anchor pointed at its frame's parent. The input
    /// instance is returned unchanged when nothing needed repair.
    /// </summary>
    public static Project Fix(Project project)
    {
        var current = project;
        foreach (var original in project.Frames)
        {
            var frame = current.Find(original.Name);
            if (frame is null)
                continue;

            var repaired = frame;
            if (frame.RelativeTo is not null
                && (!current.Contains(frame.RelativeTo) || FormsCycle(current, frame)))
            {
                repaired = repaired with { RelativeTo = frame.Parent };
            }

            if (frame.ExtraAnchors.Any(a => a.RelativeTo is not null && !current.Contains(a.RelativeTo)))
            {
                repaired = repaired with
                {
                    ExtraAnchors = [.. frame.ExtraAnchors.Select(a =>
                        a.RelativeTo is not null && !current.Contains(a.RelativeTo)
                            ? a with { RelativeTo = frame.Parent }
                            : a)],
                };
            }

            if (!ReferenceEquals(repaired, frame))
            {
                current = current with
                {
                    Frames = [.. current.Frames.Select(f => f.Name == frame.Name ? repaired : f)],
                };
            }
        }

        return current;
    }

    private static bool FormsCycle(Project project, FrameDef frame)
    {
        var at = AnchorGraph.Target(frame);
        for (var steps = 0; at is not null && steps <= project.Frames.Count; steps++)
        {
            if (at == frame.Name)
                return true;
            at = project.Find(at) is { } next ? AnchorGraph.Target(next) : null;
        }

        return false;
    }
}
