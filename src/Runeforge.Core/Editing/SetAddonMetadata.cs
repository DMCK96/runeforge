using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Sets or clears the project's addon metadata.</summary>
public sealed record SetAddonMetadata(AddonMetadata? Addon) : ProjectCommand
{
    public override string Description => "Set addon metadata";

    public override Project Apply(Project project)
    {
        if (Addon is not null)
        {
            if (string.IsNullOrWhiteSpace(Addon.Title))
                throw new CommandRejectedException("The addon title must not be blank.");
            if (Addon.Interface <= 0)
                throw new CommandRejectedException("The addon interface number must be greater than zero.");
            if (!FrameNames.IsValid(Addon.Namespace))
                throw new CommandRejectedException(
                    $"'{Addon.Namespace}' is not a valid addon namespace; use letters, digits and underscores, not starting with a digit.");
        }

        return project with { Addon = Addon };
    }
}
