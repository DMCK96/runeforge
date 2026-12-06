using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Nudges a frame by adding to its anchor offsets; consecutive moves of one frame are one undo step.</summary>
public sealed record MoveFrameBy(string Name, double DeltaX, double DeltaY) : ProjectCommand
{
    public override string Description => $"Move {Name}";

    public override string? CoalesceKey => $"move:{Name}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Editable(project, Name);
        if (frame.SetAllPoints)
            throw new CommandRejectedException($"Frame '{Name}' uses SetAllPoints, so it cannot be moved.");
        if (!double.IsFinite(DeltaX) || !double.IsFinite(DeltaY))
            throw new CommandRejectedException("A move must be a finite distance.");

        return CommandGuards.Replace(project, frame with
        {
            OffsetX = frame.OffsetX + DeltaX,
            OffsetY = frame.OffsetY + DeltaY,
        });
    }
}
