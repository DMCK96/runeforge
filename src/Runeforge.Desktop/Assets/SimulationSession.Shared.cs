using System.Text.RegularExpressions;
using Runeforge.Sim;

namespace Runeforge.Desktop.Assets;

public sealed partial class SimulationSession
{
    private static readonly Regex ScriptReference = new("<(?:Script|Include)\\s+file=\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The client loads its shared UI library (utilities, mixins, atlas data, templates) before GlueXML or FrameXML, but no
    /// toc says in what order. It is approximated: standalone Lua first (the <c>Util</c> folder before the rest), then the XML
    /// files that no other file includes (they pull in their own Lua) in name order. Anything that depends on a later file
    /// reports an error and the rest still loads.
    /// </summary>
    internal static void LoadSharedXml(SimWorld world, IReadOnlyList<GameUiEntry> entries, IFileSource files)
    {
        var shared = entries.Where(e => e.Path.StartsWith("Interface\\SharedXML\\", StringComparison.OrdinalIgnoreCase)).ToArray();
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var xml in shared.Where(e => e.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            var text = files.ReadText(xml.Path) ?? string.Empty;
            var directory = xml.Path[..(xml.Path.LastIndexOf('\\') + 1)];
            foreach (Match match in ScriptReference.Matches(text))
                referenced.Add(DictionaryFileSource.Normalize(directory + match.Groups[1].Value));
        }

        bool InUtil(GameUiEntry e) => e.Path.Contains("\\Util\\", StringComparison.OrdinalIgnoreCase);
        var scripts = shared.Where(e => e.Path.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).ToArray();
        world.DeferFailingScripts = true;
        foreach (var entry in scripts.OrderBy(e => InUtil(e) ? 0 : 1).ThenBy(e => e.Path, StringComparer.OrdinalIgnoreCase))
            world.LoadFile(entry.Path);

        world.RetryDeferredScripts();

        foreach (var entry in shared.Where(e => e.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                                                && !referenced.Contains(DictionaryFileSource.Normalize(e.Path))))
        {
            world.LoadFile(entry.Path);
        }

        world.RetryDeferredScripts();
        world.DeferFailingScripts = false;
    }
}
