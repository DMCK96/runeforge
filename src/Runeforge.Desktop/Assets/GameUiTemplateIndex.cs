using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;

namespace Runeforge.Desktop.Assets;

/// <summary>
/// Every <c>virtual="true"</c> template defined in a client's UI XML files, by name, so an imported panel can inherit
/// templates that live in other files (FrameXML, GlueXML, other addons). The first definition in path order wins,
/// except that the importing file's own addon is searched first.
/// </summary>
public sealed class GameUiTemplateIndex
{
    private static readonly ConditionalWeakTable<IReadOnlyList<GameUiEntry>, GameUiTemplateIndex> Cache = new();

    private readonly Dictionary<string, List<(string Addon, XElement Element)>> _byName = new(StringComparer.Ordinal);

    public int Count => _byName.Count;

    /// <summary>The index for a scanned client, built once per scan.</summary>
    public static GameUiTemplateIndex For(IReadOnlyList<GameUiEntry> entries, IWoWArchiveReader? archives = null) =>
        Cache.GetValue(entries, list => Build(list, archives));

    public static GameUiTemplateIndex Build(IReadOnlyList<GameUiEntry> entries, IWoWArchiveReader? archives = null)
    {
        var index = new GameUiTemplateIndex();
        foreach (var entry in entries)
        {
            var bytes = GameUiCatalog.Read(entry, archives);
            if (bytes is null)
                continue;

            XDocument document;
            try
            {
                document = XDocument.Parse(new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF'));
            }
            catch (System.Xml.XmlException)
            {
                continue;
            }

            foreach (var element in document.Descendants()
                         .Where(e => string.Equals((string?)e.Attribute("virtual"), "true", StringComparison.OrdinalIgnoreCase)))
            {
                if ((string?)element.Attribute("name") is not { Length: > 0 } name)
                    continue;
                if (!index._byName.TryGetValue(name, out var list))
                    index._byName[name] = list = [];
                list.Add((entry.Addon, element));
            }
        }

        return index;
    }

    /// <summary>The template with this name, preferring the one defined in <paramref name="preferredAddon"/>.</summary>
    public XElement? Resolve(string name, string? preferredAddon = null)
    {
        if (!_byName.TryGetValue(name, out var list) || list.Count == 0)
            return null;
        return (list.FirstOrDefault(item => preferredAddon is not null
                                            && item.Addon.Equals(preferredAddon, StringComparison.OrdinalIgnoreCase)) is { Element: not null } own
            ? own
            : list[0]).Element;
    }
}
