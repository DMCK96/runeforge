using System.Text.RegularExpressions;

namespace Runeforge.Desktop.Assets;

/// <summary>
/// The names the client's own base UI (FrameXML, SharedXML and GlueXML) defines: frames, templates and font objects.
/// A layout that reuses one would replace or clash with the client's, so exports refuse it. Names relative to a parent
/// (<c>$parentInner</c>) are not global and are left out; addons are not scanned, because an addon's own files are what is
/// being exported.
/// </summary>
public static partial class ClientGlobals
{
    [GeneratedRegex(@"<\w+\s[^>]*?\bname\s*=\s*""([A-Za-z_][A-Za-z0-9_]*)""")]
    private static partial Regex DefinedName();

    public static HashSet<string> Scan(string clientRoot)
    {
        var entries = GameUiCatalog.Scan(clientRoot, null, [".xml"])
            .Where(e => e.Path.StartsWith(@"Interface\FrameXML\", StringComparison.OrdinalIgnoreCase)
                        || e.Path.StartsWith(@"Interface\SharedXML\", StringComparison.OrdinalIgnoreCase)
                        || e.Path.StartsWith(@"Interface\GlueXML\", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var names = new HashSet<string>(StringComparer.Ordinal);
        using var files = new ClientFileSource(entries, null, GameUiCatalog.DiscoverArchives(clientRoot));
        foreach (var entry in entries)
        {
            if (files.ReadText(entry.Path) is not { } text)
                continue;

            foreach (Match match in DefinedName().Matches(text))
                names.Add(match.Groups[1].Value);
        }

        return names;
    }
}
