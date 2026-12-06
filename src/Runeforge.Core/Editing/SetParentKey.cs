using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>
/// Sets, or with an empty <see cref="Key"/> clears, the <c>parentKey</c> a frame is stored under on its parent, so the
/// panel's code reaches it as <c>parent.Key</c>. The key must work after a dot in Lua (an identifier that is not a keyword)
/// and be unique among the parent's children.
/// </summary>
public sealed record SetParentKey(string Name, string Key) : ProjectCommand
{
    public override string Description => string.IsNullOrEmpty(Key) ? $"Clear parentKey of {Name}" : $"Set parentKey of {Name} to {Key}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Editable(project, Name);
        if (frame.Parent is null)
            throw new CommandRejectedException($"'{Name}' has no parent frame to store it under.");

        if (string.IsNullOrEmpty(Key))
            return CommandGuards.Replace(project, frame with { ParentKey = null });

        if (!FrameNames.IsValidHook(Key))
            throw new CommandRejectedException($"'{Key}' cannot be used as parent.{Key}; use letters, digits and underscores, not starting with a digit, and not a Lua keyword.");

        var taken = project.Frames.Any(f => f.Parent == frame.Parent && f.Name != Name && f.ParentKey == Key);
        if (taken)
            throw new CommandRejectedException($"Another child of '{frame.Parent}' already uses the key '{Key}'.");

        return CommandGuards.Replace(project, frame with { ParentKey = Key });
    }
}
