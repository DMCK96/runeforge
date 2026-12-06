using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Shared refusals so every command words its reasons the same way.</summary>
internal static class CommandGuards
{
    /// <summary>The frame, or a refusal containing "not found".</summary>
    public static FrameDef Existing(Project project, string name) =>
        project.Find(name) ?? throw new CommandRejectedException($"Frame '{name}' was not found.");

    /// <summary>The frame, refusing a missing or locked one.</summary>
    public static FrameDef Editable(Project project, string name)
    {
        var frame = Existing(project, name);
        if (project.Editor.IsLocked(name))
            throw new CommandRejectedException($"Frame '{name}' is locked.");
        return frame;
    }

    /// <summary>Refuses a name that is not a valid identifier.</summary>
    public static void ValidName(string? name)
    {
        if (!FrameNames.IsValid(name))
            throw new CommandRejectedException(
                $"'{name}' is not a valid name; use letters, digits and underscores, not starting with a digit.");
    }

    /// <summary>Refuses a frame kind that cannot hold child frames.</summary>
    public static void CanHoldFrames(FrameDef parent)
    {
        if (parent.Kind is FrameKind.TEXTURE or FrameKind.FONTSTRING)
            throw new CommandRejectedException($"A {parent.Kind} ('{parent.Name}') cannot hold other frames.");
    }

    /// <summary>Replaces one frame in the list, keeping its position.</summary>
    public static Project Replace(Project project, FrameDef frame) =>
        project with { Frames = [.. project.Frames.Select(f => f.Name == frame.Name ? frame : f)] };
}
