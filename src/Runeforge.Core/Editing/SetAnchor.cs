using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Sets a frame's primary anchor.</summary>
public sealed record SetAnchor(
    string Name,
    AnchorPoint Point,
    string? RelativeTo,
    AnchorPoint RelativePoint,
    double OffsetX,
    double OffsetY) : ProjectCommand
{
    public override string Description => $"Anchor {Name}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Editable(project, Name);
        if (frame.SetAllPoints)
            throw new CommandRejectedException($"Frame '{Name}' uses SetAllPoints, so it has no editable anchor.");
        if (RelativeTo is not null)
            CommandGuards.Existing(project, RelativeTo);
        if (AnchorGraph.WouldCycle(project, Name, RelativeTo ?? frame.Parent))
            throw new CommandRejectedException($"Anchoring '{Name}' to '{RelativeTo}' would create a cycle.");
        if (!double.IsFinite(OffsetX) || !double.IsFinite(OffsetY))
            throw new CommandRejectedException("Offsets must be finite numbers.");

        return CommandGuards.Replace(project, frame with
        {
            Point = Point,
            RelativeTo = RelativeTo,
            RelativePoint = RelativePoint,
            OffsetX = OffsetX,
            OffsetY = OffsetY,
        });
    }
}
