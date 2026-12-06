using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Sets the literal text of a font string or button, keeping its justification and font.</summary>
public sealed record SetTextLiteral(string Name, string? Text) : ProjectCommand
{
    public override string Description => $"Set text of {Name}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Editable(project, Name);
        if (frame.Kind is not (FrameKind.FONTSTRING or FrameKind.BUTTON))
            throw new CommandRejectedException($"Frame '{Name}' is a {frame.Kind}, which has no text.");

        var visual = frame.Visual ?? new FrameVisual();
        var text = visual.Text ?? new TextVisual(null);
        return CommandGuards.Replace(project, frame with
        {
            Visual = visual with { Text = text with { Text = Text } },
        });
    }
}
