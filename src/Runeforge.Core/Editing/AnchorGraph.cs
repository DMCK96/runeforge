using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>The anchor dependency graph: every frame depends on its anchor target.</summary>
public static class AnchorGraph
{
    /// <summary>The frame a frame is anchored against: its explicit target, otherwise its parent.</summary>
    public static string? Target(FrameDef frame) => frame.RelativeTo ?? frame.Parent;

    /// <summary>
    /// True when anchoring <paramref name="frame"/> to <paramref name="newTarget"/> would make the frame
    /// depend on itself. A null or unknown target never cycles.
    /// </summary>
    public static bool WouldCycle(Project project, string frame, string? newTarget)
    {
        var at = newTarget;
        for (var steps = 0; at is not null && steps <= project.Frames.Count; steps++)
        {
            if (at == frame)
                return true;
            at = project.Find(at) is { } next ? Target(next) : null;
        }

        return false;
    }
}
