namespace Runeforge.Sim;

/// <summary>Where a simulated addon's files come from: the client's files, a folder, or a test fixture.</summary>
public interface IFileSource
{
    /// <summary>The text of a file by client-style path (backslashes, any case), or null when there is none.</summary>
    string? ReadText(string path);
}

/// <summary>An in-memory file source, used by tests and for loading from a project.</summary>
public sealed class DictionaryFileSource : IFileSource
{
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);

    public DictionaryFileSource Add(string path, string text)
    {
        _files[Normalize(path)] = text;
        return this;
    }

    public string? ReadText(string path) => _files.GetValueOrDefault(Normalize(path));

    public static string Normalize(string path)
    {
        var parts = new List<string>();
        foreach (var part in path.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..")
{
                if (parts.Count > 0)
                    parts.RemoveAt(parts.Count - 1);
            }
            else if (part != ".")
            {
                parts.Add(part);
            }
        }

        return string.Join('\\', parts);
    }
}

/// <summary>A folder on disk as a file source.</summary>
public sealed class FolderFileSource(string root) : IFileSource
{
    public string? ReadText(string path)
    {
        var full = Path.GetFullPath(Path.Combine(root, path.Replace('\\', Path.DirectorySeparatorChar)));
        return full.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) && File.Exists(full)
            ? File.ReadAllText(full)
            : null;
    }
}
