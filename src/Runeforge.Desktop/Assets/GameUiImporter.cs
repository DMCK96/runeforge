using System.Text;
using Runeforge.Core.Models;
using Runeforge.Core.Import;

namespace Runeforge.Desktop.Assets;

/// <summary>Imports a UI XML file out of a game client's files through the normal FrameXML importer.</summary>
public static class GameUiImporter
{
    /// <summary>
    /// Imports the entry with the given client path (backslashes or slashes, case-insensitive).
    /// Returns null when the client has no such entry or it cannot be read.
    /// </summary>
    public static FrameXmlImportResult? Import(
        string clientRoot,
        string entryPath,
        IWoWArchiveReader? archives = null,
        IReadOnlyList<GameUiEntry>? catalog = null)
    {
        var wanted = entryPath.Replace('/', '\\');
        var entries = catalog ?? GameUiCatalog.Scan(clientRoot, archives);
        var entry = entries.FirstOrDefault(e => e.Path.Equals(wanted, StringComparison.OrdinalIgnoreCase));
        return entry is null ? null : Import(entry, archives, entries);
    }

    /// <summary>
    /// Imports one entry. With <paramref name="clientEntries"/> (the client's scan), templates the file inherits from
    /// other files of the client are resolved and applied.
    /// </summary>
    public static FrameXmlImportResult? Import(
        GameUiEntry entry,
        IWoWArchiveReader? archives = null,
        IReadOnlyList<GameUiEntry>? clientEntries = null)
    {
        var bytes = GameUiCatalog.Read(entry, archives);
        if (bytes is null)
            return null;

        var text = new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF');
        var options = clientEntries is null
            ? null
            : new FrameXmlImportOptions
            {
                TemplateResolver = name => GameUiTemplateIndex.For(clientEntries, archives).Resolve(name, entry.Addon),
            };
        var result = FrameXmlImporter.Import(text, entry.FileName, options);
        return result.Project is null ? result : result with { Project = ShowTopLevelPanels(result.Project) };
    }

    /// <summary>
    /// Game panels are declared <c>hidden="true"</c> and shown by script, so left as written the preview would be empty.
    /// The top-level frames (those with no parent, or a stand-in parent) are shown for design.
    /// </summary>
    private static Project ShowTopLevelPanels(Project project)
    {
        var placeholders = project.Frames.Where(f => f.Placeholder).Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        return project with
        {
            Frames = [.. project.Frames.Select(f =>
                !f.Visible && !f.Placeholder && (f.Parent is null || placeholders.Contains(f.Parent)) ? f with { Visible = true } : f)],
        };
    }
}
