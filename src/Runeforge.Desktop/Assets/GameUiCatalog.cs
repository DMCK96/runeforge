using System.Text;

namespace Runeforge.Desktop.Assets;

/// <summary>Where a game UI file lives.</summary>
public enum GameFileSource
{
    /// <summary>A loose file under the client's Interface folder.</summary>
    Loose,

    /// <summary>An entry inside an MPQ archive.</summary>
    Archive,
}

/// <summary>One UI XML file the game would load, with the file or archive that holds its effective copy.</summary>
/// <param name="Path">The client-relative path with backslashes, e.g. <c>Interface\AddOns\Foo\Foo.xml</c>.</param>
/// <param name="PhysicalPath">The loose file, or the archive that holds the winning copy.</param>
/// <param name="Priority">Higher overrides lower; loose files outrank every archive.</param>
public sealed record GameUiEntry(string Path, GameFileSource Source, string PhysicalPath, int Priority)
{
    /// <summary>The addon folder name, or <c>FrameXML</c> for the base UI.</summary>
    public string Addon
    {
        get
        {
            var parts = Path.Split('\\');
            return parts.Length >= 4 && parts[1].Equals("AddOns", StringComparison.OrdinalIgnoreCase)
                ? parts[2]
                : parts.Length >= 3 ? parts[1] : string.Empty;
        }
    }

    public string FileName => System.IO.Path.GetFileName(Path.Replace('\\', '/'));
}

/// <summary>
/// Lists and reads the UI XML files of a game client, from loose <c>Interface</c> files and from the listfiles of its
/// MPQ archives. It never needs <c>Wow.exe</c>, so custom clients such as Ascension's work.
/// </summary>
public static class GameUiCatalog
{
    private const string ListFile = "(listfile)";

    /// <summary>Scans a client. An archive whose listfile cannot be read is skipped.</summary>
    public static IReadOnlyList<GameUiEntry> Scan(string clientRoot, IWoWArchiveReader? archives = null)
    {
        var reader = archives ?? new ManagedMpqArchiveReader();
        var winners = new Dictionary<string, GameUiEntry>(StringComparer.OrdinalIgnoreCase);

        var archivePaths = DiscoverArchives(clientRoot);
        for (var priority = 0; priority < archivePaths.Count; priority++)
        {
            if (!TryReadListFile(reader, archivePaths[priority], out var names))
                continue;
            foreach (var name in names)
            {
                var normalized = name.Replace('/', '\\').Trim();
                if (IsUiXml(normalized))
                    winners[normalized] = new GameUiEntry(normalized, GameFileSource.Archive, archivePaths[priority], priority);
            }
        }

        var interfaceRoot = System.IO.Path.Combine(clientRoot, "Interface");
        if (Directory.Exists(interfaceRoot))
        {
            var loosePriority = archivePaths.Count;
            foreach (var file in Directory.EnumerateFiles(interfaceRoot, "*.xml", SearchOption.AllDirectories))
            {
                var relative = System.IO.Path.GetRelativePath(clientRoot, file).Replace('/', '\\');
                winners[relative] = new GameUiEntry(relative, GameFileSource.Loose, file, loosePriority);
            }
        }

        return [.. winners.Values.OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Reads an entry's bytes, or null when it cannot be read.</summary>
    public static byte[]? Read(GameUiEntry entry, IWoWArchiveReader? archives = null)
    {
        if (entry.Source == GameFileSource.Loose)
            return File.Exists(entry.PhysicalPath) ? File.ReadAllBytes(entry.PhysicalPath) : null;

        var reader = archives ?? new ManagedMpqArchiveReader();
        return reader.TryRead(entry.PhysicalPath, entry.Path, out var bytes) ? bytes : null;
    }

    /// <summary>Archives in load order: lowest priority first, later ones override earlier ones.</summary>
    public static IReadOnlyList<string> DiscoverArchives(string clientRoot)
    {
        var data = System.IO.Path.Combine(clientRoot, "Data");
        if (!Directory.Exists(data))
            return [];

        string Key(string path)
        {
            var relative = System.IO.Path.GetRelativePath(data, path).Replace('\\', '/');
            var depth = relative.Count(c => c == '/');
            return $"{depth}|{relative.ToLowerInvariant()}";
        }

        return [.. Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".mpq", StringComparison.OrdinalIgnoreCase))
            .OrderBy(Key, StringComparer.Ordinal)];
    }

    private static bool IsUiXml(string path) =>
        path.StartsWith("Interface\\", StringComparison.OrdinalIgnoreCase)
        && path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);

    private static bool TryReadListFile(IWoWArchiveReader reader, string archive, out string[] names)
    {
        names = [];
        try
        {
            if (!reader.TryRead(archive, ListFile, out var bytes) || bytes is null)
                return false;
            names = Encoding.UTF8.GetString(bytes).Split(['\r', '\n', ';'], StringSplitOptions.RemoveEmptyEntries);
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or Nmpq.MpqParsingException)
        {
            return false;
        }
    }
}
