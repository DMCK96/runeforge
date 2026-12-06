using Runeforge.Core.Geometry;
using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Moves a frame, with its descendants, under another parent or to the root.</summary>
public sealed record ReparentFrame(string Name, string? NewParent) : ProjectCommand
{
    public override string Description => $"Move {Name} under {NewParent ?? "the root"}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Editable(project, Name);
        FrameDef? parent = null;
        if (NewParent is not null)
            parent = CommandGuards.Existing(project, NewParent);

        if (NewParent == Name || FrameHierarchy.WouldCreateCycle(project, Name, NewParent))
            throw new CommandRejectedException($"Moving '{Name}' under '{NewParent}' would create a cycle.");
        if (parent is not null)
            CommandGuards.CanHoldFrames(parent);
        if (frame.Parent == NewParent)
            return project;

        var moved = frame with
        {
            Parent = NewParent,
            Point = AnchorPoint.TOPLEFT,
            RelativeTo = NewParent,
            RelativePoint = AnchorPoint.TOPLEFT,
            OffsetX = 0,
            OffsetY = 0,
        };
        var frames = project.Frames.Where(f => f.Name != Name).Append(moved).ToArray();
        return AnchorRepair.Fix(project with { Frames = frames });
    }
}
