using Runeforge.Core.Geometry;
using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>
/// Turns a frame and its subtree into a virtual template named <see cref="TemplateName"/>, makes the frame an instance of
/// it (its children become template-made), and deletes <see cref="Copies"/>, the other runtime copies the panel's code
/// creates from the same template. Template children are named <c>&lt;Template&gt;.&lt;parentKey path&gt;</c>.
/// </summary>
public sealed record MakeTemplate(string Source, string TemplateName, IReadOnlyList<string> Copies) : ProjectCommand
{
    public override string Description => $"Make template {TemplateName} from {Source}";

    public override Project Apply(Project project)
    {
        var source = CommandGuards.Editable(project, Source);
        CommandGuards.ValidName(TemplateName);
        if (project.Contains(TemplateName))
            throw new CommandRejectedException($"The name '{TemplateName}' is already used by a frame.");
        foreach (var copy in Copies)
            CommandGuards.Existing(project, copy);

        var subtree = FrameHierarchy.Subtree(project, Source).ToHashSet(StringComparer.Ordinal);
        var renamed = new Dictionary<string, string>(StringComparer.Ordinal) { [Source] = TemplateName };
        foreach (var frame in project.Frames.Where(f => subtree.Contains(f.Name) && f.Name != Source))
            renamed[frame.Name] = TemplateChildName(project, frame, renamed);

        string? Remap(string? target) => target is null ? null : renamed.GetValueOrDefault(target);

        var template = source with
        {
            Name = TemplateName,
            Parent = null,
            ParentKey = null,
            Virtual = true,
            Visible = true,
            Point = AnchorPoint.TOPLEFT,
            RelativeTo = null,
            RelativePoint = AnchorPoint.TOPLEFT,
            OffsetX = 0,
            OffsetY = 0,
            ExtraAnchors = [],
            SetAllPoints = false,
        };
        var templateChildren = project.Frames
            .Where(f => subtree.Contains(f.Name) && f.Name != Source)
            .Select(f => f with
            {
                Name = renamed[f.Name],
                Parent = Remap(f.Parent),
                RelativeTo = Remap(f.RelativeTo),
                ExtraAnchors = [.. f.ExtraAnchors.Select(a => a with { RelativeTo = Remap(a.RelativeTo) })],
                FromTemplate = false,
            })
            .ToArray();

        var inherits = source.Inherits is { Length: > 0 } existing ? $"{TemplateName},{existing}" : TemplateName;
        var frames = project.Frames
            .Select(f => f.Name == Source ? f with { Inherits = inherits }
                : subtree.Contains(f.Name) ? f with { FromTemplate = true }
                : f)
            .Concat([template])
            .Concat(templateChildren)
            .ToArray();

        var next = project with { Frames = frames };
        foreach (var copy in Copies.Where(next.Contains))
            next = new DeleteFrame(copy).Apply(next);
        return next;
    }

    private string TemplateChildName(Project project, FrameDef frame, Dictionary<string, string> renamed)
    {
        var parentName = renamed[frame.Parent!];
        var siblings = project.Frames.Where(f => f.Parent == frame.Parent).ToList();
        var key = frame.ParentKey is { Length: > 0 } parentKey ? parentKey : siblings.IndexOf(frame).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"{parentName}.{key}";
    }
}
