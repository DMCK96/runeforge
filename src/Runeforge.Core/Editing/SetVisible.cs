using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Shows or hides a frame.</summary>
public sealed record SetVisible(string Name, bool Visible) : ProjectCommand
{
    public override string Description => $"{(Visible ? "Show" : "Hide")} {Name}";

    public override Project Apply(Project project) =>
        CommandGuards.Replace(project, CommandGuards.Editable(project, Name) with { Visible = Visible });
}
