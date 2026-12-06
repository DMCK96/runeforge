using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Renames a frame in place and rewrites every reference to it.</summary>
public sealed record RenameFrame(string Name, string NewName) : ProjectCommand
{
    public override string Description => $"Rename {Name} to {NewName}";

    public override Project Apply(Project project)
    {
        if (NewName == Name && project.Contains(Name))
            return project;

        CommandGuards.Editable(project, Name);
        CommandGuards.ValidName(NewName);
        if (project.Contains(NewName))
            throw new CommandRejectedException($"A frame named '{NewName}' already exists.");

        string? Map(string? value) => value == Name ? NewName : value;
        string MapRequired(string value) => value == Name ? NewName : value;

        var editor = project.Editor;
        return project with
        {
            Frames = [.. project.Frames.Select(f => f with
            {
                Name = MapRequired(f.Name),
                Parent = Map(f.Parent),
                Hook = f.Name == Name ? Map(f.Hook) : f.Hook,
                RelativeTo = Map(f.RelativeTo),
                ExtraAnchors = f.ExtraAnchors.Count == 0
                    ? f.ExtraAnchors
                    : [.. f.ExtraAnchors.Select(a => a with { RelativeTo = Map(a.RelativeTo) })],
            })],
            Editor = editor with
            {
                DesignObjects = [.. editor.DesignObjects.Select(d => d with { FrameName = MapRequired(d.FrameName) })],
                Groups = [.. editor.Groups.Select(g => g with { Members = [.. g.Members.Select(MapRequired)] })],
                LockedElements = [.. editor.LockedElements.Select(MapRequired)],
                DesignOrder = [.. editor.DesignOrder.Select(MapRequired)],
            },
        };
    }
}
