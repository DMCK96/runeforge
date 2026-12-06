using System.Text;
using Runeforge.Sim;

namespace Runeforge.Desktop.Assets;

/// <summary>A game client's UI files (loose and inside its archives) as a file source for the Lua simulator.</summary>
public sealed class ClientFileSource : IFileSource
{
    private readonly Dictionary<string, GameUiEntry> _entries;
    private readonly IWoWArchiveReader? _archives;

    public ClientFileSource(IReadOnlyList<GameUiEntry> entries, IWoWArchiveReader? archives = null)
    {
        _archives = archives;
        _entries = entries.ToDictionary(e => e.Path, StringComparer.OrdinalIgnoreCase);
    }

    public IEnumerable<string> Paths => _entries.Keys;

    public string? ReadText(string path)
    {
        if (!_entries.TryGetValue(DictionaryFileSource.Normalize(path), out var entry))
            return null;
        return GameUiCatalog.Read(entry, _archives) is { } bytes ? new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF') : null;
    }
}
