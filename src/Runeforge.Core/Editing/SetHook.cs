using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Sets or clears the hook name the exporters emit functions for.</summary>
public sealed record SetHook(string Name, string? Hook) : ProjectCommand
{
    public override string Description => $"Set hook of {Name}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Editable(project, Name);
        if (Hook is not null && !FrameNames.IsValidHook(Hook))
            throw new CommandRejectedException(
                $"'{Hook}' is not a valid hook name; use letters, digits and underscores, not starting with a digit.");

        return CommandGuards.Replace(project, frame with { Hook = Hook });
    }
}
