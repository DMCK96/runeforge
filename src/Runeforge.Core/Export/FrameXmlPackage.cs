using Runeforge.Core.Models;

namespace Runeforge.Core.Export;

/// <summary>
/// Writes a FrameXML layout for an addon: the XML file, each piece of owner art converted to BLP2/DXT5 under <c>Art\</c>,
/// and <c>toc-lines.txt</c> with the line to add to the addon's toc (before its Lua files, so the frames exist when the
/// Lua binds to them). Nothing is written when an error is found.
/// </summary>
public static class FrameXmlPackage
{
    private const double TexelsPerUiPixel = 2;

    /// <param name="isClientGlobal">True for a name the client already defines; export refuses to reuse one. Null skips the check.</param>
    public static IReadOnlyList<ExportDiagnostic> Write(Project project, string projectFolder, string outputFolder, string addonName, string xmlFileName,
        Func<string, bool>? isClientGlobal = null)
    {
        var export = FrameXmlExporter.Build(project, new FrameXmlExportOptions($@"Interface\AddOns\{addonName}\Art", isClientGlobal));
        var diagnostics = new List<ExportDiagnostic>(export.Diagnostics);
        var art = ArtReferences(project);
        foreach (var asset in art.Keys)
        {
            if (!File.Exists(Path.Combine(projectFolder, asset)))
                diagnostics.Add(new ExportDiagnostic(ExportSeverity.Error, "art-missing", $"The art file {asset} is not in the project folder."));
        }

        if (diagnostics.Any(d => d.Severity == ExportSeverity.Error))
            return diagnostics;

        Directory.CreateDirectory(outputFolder);
        File.WriteAllText(Path.Combine(outputFolder, xmlFileName), export.Xml);
        foreach (var (asset, size) in art)
        {
            var artFolder = Path.Combine(outputFolder, "Art");
            Directory.CreateDirectory(artFolder);
            var source = Path.Combine(projectFolder, asset);
            var target = Path.Combine(artFolder, Path.GetFileNameWithoutExtension(asset) + ".blp");
            using var dimensionsStream = File.OpenRead(source);
            var dimensions = Blp2Dxt5Converter.ReadPngDimensions(dimensionsStream);
            var layout = Blp2Dxt5Converter.CreateLayout(dimensions.Width, dimensions.Height,
                Math.Max(1, size.Width * TexelsPerUiPixel), Math.Max(1, size.Height * TexelsPerUiPixel), preserveSource: false);
            using var input = File.OpenRead(source);
            using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
            Blp2Dxt5Converter.Convert(input, output, layout);
        }

        File.WriteAllText(Path.Combine(outputFolder, "toc-lines.txt"), xmlFileName + Environment.NewLine);
        return diagnostics;
    }

    /// <summary>Each owner art file with the largest size a texture shows it at, which sets the BLP's resolution.</summary>
    private static Dictionary<string, (double Width, double Height)> ArtReferences(Project project)
    {
        var art = new Dictionary<string, (double Width, double Height)>(StringComparer.OrdinalIgnoreCase);
        foreach (var design in project.Editor.DesignObjects)
        {
            if (design.DesignAsset is not { Length: > 0 } asset || project.Find(design.FrameName) is not { Kind: FrameKind.TEXTURE } frame)
                continue;

            var known = art.GetValueOrDefault(asset);
            art[asset] = (Math.Max(known.Width, frame.Width), Math.Max(known.Height, frame.Height));
        }

        return art;
    }
}
