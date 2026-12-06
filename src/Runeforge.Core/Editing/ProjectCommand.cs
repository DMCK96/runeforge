using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>A typed edit: a pure function from one project to the next.</summary>
public abstract record ProjectCommand
{
    /// <summary>Human-readable step name used for undo menus and tool results.</summary>
    public abstract string Description { get; }

    /// <summary>Consecutive commands with the same key merge into one undo step; null never merges.</summary>
    public virtual string? CoalesceKey => null;

    /// <summary>Computes the next project, or throws <see cref="CommandRejectedException"/> with the reason.</summary>
    public abstract Project Apply(Project project);
}
