using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Sets the texture file of a texture frame, keeping its other texture settings.</summary>
public sealed record SetTextureFile(string Name, string? File) : ProjectCommand
{
    public override string Description => $"Set texture of {Name}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Editable(project, Name);
        if (frame.Kind != FrameKind.TEXTURE)
            throw new CommandRejectedException($"Frame '{Name}' is a {frame.Kind}, not a texture.");

        var visual = frame.Visual ?? new FrameVisual();
        var texture = visual.Texture ?? new TextureVisual(null, TexCoords.Full);
        return CommandGuards.Replace(project, frame with
        {
            Visual = visual with { Texture = texture with { File = File } },
        });
    }
}
