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
    public static IReadOnlyList<GameUiEntry> Scan(string clientRoot, IWoWArchiveReader? archives = null) =>
        Scan(clientRoot, archives, [".xml"]);

    /// <summary>Scans a client for files under <c>Interface</c> with any of the given extensions (for example xml, lua, toc).</summary>
    public static IReadOnlyList<GameUiEntry> Scan(string clientRoot, IWoWArchiveReader? archives, string[] extensions)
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
                if (IsWanted(normalized, extensions))
                    winners[normalized] = new GameUiEntry(normalized, GameFileSource.Archive, archivePaths[priority], priority);
            }
        }

        var interfaceRoot = System.IO.Path.Combine(clientRoot, "Interface");
        if (Directory.Exists(interfaceRoot))
        {
            var loosePriority = archivePaths.Count;
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            foreach (var file in Directory.EnumerateFiles(interfaceRoot, "*", options).Where(f => HasExtension(f, extensions)))
            {
                var relative = System.IO.Path.GetRelativePath(clientRoot, file).Replace('/', '\\');
                winners[relative] = new GameUiEntry(relative, GameFileSource.Loose, file, loosePriority);
            }
        }

        return [.. winners.Values.OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// How many static texture files (<c>file="..."</c>) each entry declares. Panels that set their art from Lua count
    /// zero, and import as outlines, so this tells you which ones are worth importing.
    /// </summary>
    public static IReadOnlyDictionary<string, int> CountTextures(IReadOnlyList<GameUiEntry> entries, IWoWArchiveReader? archives = null)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (Read(entry, archives) is not { } bytes)
                continue;
            var text = Encoding.UTF8.GetString(bytes);
            var count = 0;
            for (var i = text.IndexOf(" file=\"", StringComparison.OrdinalIgnoreCase); i >= 0;
                 i = text.IndexOf(" file=\"", i + 7, StringComparison.OrdinalIgnoreCase))
                count++;
            counts[entry.Path] = count;
        }

        return counts;
    }

    /// <summary>Reads an entry's bytes, or null when it cannot be read.</summary>
    public static byte[]? Read(GameUiEntry entry, IWoWArchiveReader? archives = null)
    {
        if (entry.Source == GameFileSource.Loose)
            return File.Exists(entry.PhysicalPath) ? File.ReadAllBytes(entry.PhysicalPath) : null;

        var reader = archives ?? new ManagedMpqArchiveReader();
        try
        {
            return reader.TryRead(entry.PhysicalPath, entry.Path, out var bytes) ? bytes : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>
    /// Archives in load order, lowest priority first, so later ones override earlier ones: the archives in <c>Data</c>
    /// (patches after the base archives), then those in the locale folder, then those in any other subfolder. Patches
    /// order as the client does: <c>patch</c>, <c>patch-2</c> .. <c>patch-9</c>, <c>patch-A</c> .. <c>patch-Z</c>.
    /// </summary>
    public static IReadOnlyList<string> DiscoverArchives(string clientRoot)
    {
        var data = System.IO.Path.Combine(clientRoot, "Data");
        if (!Directory.Exists(data))
            return [];

        string Stem(string file) => System.IO.Path.GetFileNameWithoutExtension(file);

        bool IsPatch(string file) => Stem(file).StartsWith("patch", StringComparison.OrdinalIgnoreCase);

        string Folder(string file)
        {
            var relative = System.IO.Path.GetRelativePath(data, file).Replace('\\', '/');
            var slash = relative.IndexOf('/');
            return slash < 0 ? string.Empty : relative[..slash].ToLowerInvariant();
        }

        bool IsLocale(string folder) => System.Text.RegularExpressions.Regex.IsMatch(folder, "^[a-z]{2}[a-z]{2}$");

        // The client's own order: base archives, locale base archives, global patches, locale patches, then anything
        // a custom client adds in other folders (Ascension's area-52).
        int Group(string file)
        {
            var folder = Folder(file);
            if (folder.Length == 0)
                return IsPatch(file) ? 2 : 0;
            if (IsLocale(folder))
                return IsPatch(file) ? 3 : 1;
            return 4;
        }

        return [.. Directory.EnumerateFiles(data, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            .Where(file => file.EndsWith(".mpq", StringComparison.OrdinalIgnoreCase))
            .OrderBy(Group)
            .ThenBy(Folder, StringComparer.Ordinal)
            .ThenBy(Stem, new PatchOrder())];
    }

    private sealed class PatchOrder : IComparer<string>
    {
        public int Compare(string? x, string? y)
        {
            var left = (x ?? string.Empty).Split('-');
            var right = (y ?? string.Empty).Split('-');
            for (var i = 0; i < Math.Min(left.Length, right.Length); i++)
            {
                var leftNumber = int.TryParse(left[i], out var a);
                var rightNumber = int.TryParse(right[i], out var b);
                var compared = leftNumber && rightNumber
                    ? a.CompareTo(b)
                    : leftNumber != rightNumber
                        ? (leftNumber ? -1 : 1)
                        : string.Compare(left[i], right[i], StringComparison.OrdinalIgnoreCase);
                if (compared != 0)
                    return compared;
            }

            return left.Length.CompareTo(right.Length);
        }
    }

    private static bool HasExtension(string path, string[] extensions) =>
        extensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    private static bool IsWanted(string path, string[] extensions) =>
        path.StartsWith("Interface\\", StringComparison.OrdinalIgnoreCase) && HasExtension(path, extensions);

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
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }
}
