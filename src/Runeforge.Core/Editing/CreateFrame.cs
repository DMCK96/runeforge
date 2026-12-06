using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Adds a frame at the end of the list, anchored to its parent's top-left corner.</summary>
public sealed record CreateFrame(
    string Name,
    string? Parent,
    FrameKind Kind = FrameKind.FRAME,
    double Width = 100,
    double Height = 100) : ProjectCommand
{
    public override string Description => $"Create {Name}";

    public override Project Apply(Project project)
    {
        CommandGuards.ValidName(Name);
        if (project.Contains(Name))
            throw new CommandRejectedException($"A frame named '{Name}' already exists.");
        if (Parent is not null)
            CommandGuards.CanHoldFrames(CommandGuards.Existing(project, Parent));

        var frame = new FrameDef
        {
            Name = Name,
            Parent = Parent,
            Kind = Kind,
            Width = Width,
            Height = Height,
            Point = AnchorPoint.TOPLEFT,
            RelativeTo = Parent,
            RelativePoint = AnchorPoint.TOPLEFT,
        };
        return project with { Frames = [.. project.Frames, frame] };
    }
}
