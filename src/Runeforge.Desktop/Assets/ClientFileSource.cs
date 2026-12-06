using System.Text;
using Runeforge.Sim;

namespace Runeforge.Desktop.Assets;

/// <summary>A game client's UI files (loose and inside its archives) as a file source for the Lua simulator.</summary>
public sealed class ClientFileSource : IFileSource, IDisposable
{
    private readonly Dictionary<string, GameUiEntry> _entries;
    private readonly IWoWArchiveReader? _archives;
    private readonly IReadOnlyList<string> _archivePaths;
    private readonly Dictionary<string, byte[]?> _unlisted = new(StringComparer.OrdinalIgnoreCase);
    private readonly IWoWArchiveReader _lookups;

    /// <param name="archivePaths">
    /// The client's archives in load order (lowest priority first). A file the listfiles do not name is looked up in them
    /// by path, highest priority first, the way the client finds it: archives can hold files their listfile leaves out.
    /// </param>
    public ClientFileSource(IReadOnlyList<GameUiEntry> entries, IWoWArchiveReader? archives = null, IReadOnlyList<string>? archivePaths = null)
    {
        _archives = archives;
        _archivePaths = archivePaths ?? [];
        _lookups = archives ?? new CachedMpqArchiveReader();
        _entries = entries.ToDictionary(e => e.Path, StringComparer.OrdinalIgnoreCase);
    }

    public IEnumerable<string> Paths => _entries.Keys;

    public string? ReadText(string path)
    {
        var normalized = DictionaryFileSource.Normalize(path);
        var bytes = _entries.TryGetValue(normalized, out var entry) ? GameUiCatalog.Read(entry, _lookups) : ReadUnlisted(normalized);
        return bytes is null ? null : new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF');
    }

    /// <summary>
    /// Whether the client has a texture at <paramref name="path"/> (with or without its extension): a loose file under the
    /// client folder or an entry in one of its archives.
    /// </summary>
    public bool TextureExists(string path, string? clientRoot)
    {
        var normalized = DictionaryFileSource.Normalize(path);
        var dot = normalized.LastIndexOf('.');
        var stem = dot > normalized.LastIndexOf((char)92) ? normalized[..dot] : normalized;
        foreach (var candidate in new[] { stem + ".blp", stem + ".tga" })
        {
            if (clientRoot is not null && File.Exists(Path.Combine(clientRoot, candidate.Replace((char)92, Path.DirectorySeparatorChar))))
                return true;
            if (ReadUnlisted(candidate) is not null)
                return true;
        }

        return false;
    }

    public void Dispose() => (_lookups as IDisposable)?.Dispose();

    private byte[]? ReadUnlisted(string path)
    {
        if (_unlisted.TryGetValue(path, out var cached))
            return cached;

        byte[]? found = null;
        var reader = _lookups;
        foreach (var archive in _archivePaths.Reverse())
        {
            try
            {
                if (reader.TryRead(archive, path, out var bytes) && bytes is not null)
                {
                    found = bytes;
                    break;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
            }
        }

        _unlisted[path] = found;
        return found;
    }
}
