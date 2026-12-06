using System.Text;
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
        return entry is null ? null : Import(entry, archives);
    }

    public static FrameXmlImportResult? Import(GameUiEntry entry, IWoWArchiveReader? archives = null)
    {
        var bytes = GameUiCatalog.Read(entry, archives);
        if (bytes is null)
            return null;

        var text = new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF');
        return FrameXmlImporter.Import(text, entry.FileName);
    }
}
