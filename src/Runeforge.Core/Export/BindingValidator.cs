using Runeforge.Core.Models;

namespace Runeforge.Core.Export;

/// <summary>
/// Checks <see cref="EditorMetadata.Bindings"/>: each path starts at a frame name and follows child <c>parentKey</c>s, the
/// way the panel's code reaches its frames (<c>CoAEnchantingFrame.Workbench.List</c>). A frame whose name merely
/// matches the path does not count.
/// </summary>
public static class BindingValidator
{
    public static IReadOnlyList<ExportDiagnostic> Validate(Project project)
    {
        var diagnostics = new List<ExportDiagnostic>();
        var byName = project.Frames.GroupBy(f => f.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var children = project.Frames.Where(f => f.Parent is not null).ToLookup(f => f.Parent!, StringComparer.Ordinal);
        foreach (var path in project.Editor.Bindings)
        {
            var segments = path.Split('.');
            var at = byName.GetValueOrDefault(segments[0]);
            for (var i = 1; at is not null && i < segments.Length; i++)
                at = children[at.Name].FirstOrDefault(child => child.ParentKey == segments[i]);

            if (at is null)
                diagnostics.Add(new ExportDiagnostic(ExportSeverity.Error, "binding-missing", $"The panel's code looks up {path}, which this layout does not have."));
        }

        return diagnostics;
    }
}
