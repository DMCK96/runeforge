using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Sets a frame's size; consecutive resizes of one frame are one undo step.</summary>
public sealed record ResizeFrame(string Name, double Width, double Height) : ProjectCommand
{
    public override string Description => $"Resize {Name}";

    public override string? CoalesceKey => $"resize:{Name}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Editable(project, Name);
        if (frame.SetAllPoints)
            throw new CommandRejectedException($"Frame '{Name}' uses SetAllPoints, so its size follows its parent.");
        if (!double.IsFinite(Width) || !double.IsFinite(Height) || Width <= 0 || Height <= 0)
            throw new CommandRejectedException("A size must be finite and greater than zero.");

        return CommandGuards.Replace(project, frame with { Width = Width, Height = Height });
    }
}
