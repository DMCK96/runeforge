using System.Globalization;
using System.Xml.Linq;
using Runeforge.Core.Models;

namespace Runeforge.Core.Export;

/// <summary>Where owner art is referenced from, and which names the client already uses as globals.</summary>
/// <param name="ArtFolder">Client path prefix for owner art, for example <c>Interface\AddOns\CoAItemProbe\Art</c>.</param>
/// <param name="IsClientGlobal">True for a name the client already defines (a frame, template or font object).</param>
public sealed record FrameXmlExportOptions(string ArtFolder, Func<string, bool>? IsClientGlobal = null);

/// <summary>The exported document (empty when an error stopped the export), its findings and the owner art it references.</summary>
public sealed record FrameXmlExport(string Xml, IReadOnlyList<ExportDiagnostic> Diagnostics, IReadOnlyList<string> ArtFiles);

/// <summary>
/// Writes a project as FrameXML: virtual templates first, then the window. Frames a template creates are left out, as
/// the client recreates them from the template; owner art is referenced from <see cref="FrameXmlExportOptions.ArtFolder"/>;
/// atlases are already plain files and coordinates in the model, which is what the 3.3.5a client reads in XML.
/// </summary>
public static class FrameXmlExporter
{
    private static readonly XNamespace Ui = "http://www.blizzard.com/wow/ui/";
    private static readonly string[] Layers = ["BACKGROUND", "BORDER", "ARTWORK", "OVERLAY", "HIGHLIGHT"];

    public static FrameXmlExport Build(Project project, FrameXmlExportOptions options)
    {
        var diagnostics = new List<ExportDiagnostic>(BindingValidator.Validate(project));
        foreach (var duplicate in project.Frames.Where(f => f.Virtual).GroupBy(f => f.Name).Where(g => g.Count() > 1))
            diagnostics.Add(new ExportDiagnostic(ExportSeverity.Error, "template-duplicate", $"Two templates are named {duplicate.Key}.", duplicate.Key));

        var context = new Context(project, options);
        var roots = project.Frames.Where(f => f.Virtual).Concat(project.Frames.Where(f => !f.Virtual && f.Parent is null)).ToList();
        var document = new XElement(Ui + "Ui");
        foreach (var root in roots)
            document.Add(context.Write(root, null));

        diagnostics.AddRange(context.Diagnostics);
        var failed = diagnostics.Any(d => d.Severity == ExportSeverity.Error);
        var xml = failed ? string.Empty : new XDocument(new XDeclaration("1.0", "utf-8", null), document).ToString();
        return new FrameXmlExport(xml, diagnostics, failed ? [] : context.ArtFiles);
    }

    private sealed class Context(Project project, FrameXmlExportOptions options)
    {
        private readonly Dictionary<string, FrameDef> _byName = project.Frames.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.First());
        private readonly ILookup<string, FrameDef> _children = project.Frames.Where(f => f.Parent is not null).ToLookup(f => f.Parent!);
        private readonly Dictionary<string, string?> _written = [];

        public List<ExportDiagnostic> Diagnostics { get; } = [];

        public List<string> ArtFiles { get; } = [];

        public XElement Write(FrameDef frame, string? parentWritten)
        {
            var element = new XElement(Ui + ElementName(frame));
            var written = WrittenName(frame, parentWritten);
            _written[frame.Name] = written;
            if (written is not null)
            {
                element.SetAttributeValue("name", written);
                if (options.IsClientGlobal?.Invoke(frame.Name) == true)
                    Diagnostics.Add(new ExportDiagnostic(ExportSeverity.Error, "name-taken", $"{frame.Name} is already a name in the client.", frame.Name));
            }

            if (frame.Virtual)
                element.SetAttributeValue("virtual", "true");
            else if (frame.Parent is null)
                element.SetAttributeValue("parent", "UIParent");
            if (frame.ParentKey is { Length: > 0 } key)
                element.SetAttributeValue("parentKey", key);
            if (frame.Inherits is { Length: > 0 } inherits)
                element.SetAttributeValue("inherits", inherits);
            if (!frame.Visible)
                element.SetAttributeValue("hidden", "true");
            if (frame.SetAllPoints)
                element.SetAttributeValue("setAllPoints", "true");

            WriteRegionAttributes(frame, element);
            if ((frame.Width != 0 || frame.Height != 0) && (frame.Virtual || !frame.SetAllPoints))
                element.Add(new XElement(Ui + "Size", new XAttribute("x", Num(frame.Width)), new XAttribute("y", Num(frame.Height))));
            if (!frame.SetAllPoints && !frame.Virtual)
                element.Add(Anchors(frame));

            WriteRegionChildren(frame, element);

            var children = _children[frame.Name].Where(c => !c.FromTemplate).ToList();
            var regions = children.Where(IsRegion).ToList();
            if (regions.Count > 0)
            {
                var layers = new XElement(Ui + "Layers");
                foreach (var layer in Layers)
                {
                    var members = regions.Where(r => LayerOf(r) == layer).ToList();
                    if (members.Count == 0)
                        continue;
                    var layerElement = new XElement(Ui + "Layer", new XAttribute("level", layer));
                    foreach (var region in members)
                        layerElement.Add(Write(region, written ?? parentWritten));
                    layers.Add(layerElement);
                }

                element.Add(layers);
            }

            var frames = children.Where(c => !IsRegion(c)).ToList();
            if (frames.Count > 0)
                element.Add(new XElement(Ui + "Frames", frames.Select(child => Write(child, written ?? parentWritten))));
            return element;
        }

        private static bool IsRegion(FrameDef frame) => frame.Kind is FrameKind.TEXTURE or FrameKind.FONTSTRING;

        private static string LayerOf(FrameDef region) =>
            region.Visual?.DrawLayer?.ToUpperInvariant() is { } layer && Layers.Contains(layer) ? layer : "ARTWORK";

        private static string ElementName(FrameDef frame) => frame.WidgetType is { Length: > 0 } widget ? widget : frame.Kind switch
        {
            FrameKind.BUTTON => "Button",
            FrameKind.TEXTURE => "Texture",
            FrameKind.FONTSTRING => "FontString",
            FrameKind.STATUSBAR => "StatusBar",
            _ => "Frame",
        };

        private static string? WrittenName(FrameDef frame, string? parentWritten)
        {
            if (frame.Virtual || frame.Parent is null)
                return frame.Name;
            if (frame.Anonymous || frame.Name.Contains('.') || frame.Name.Contains('#'))
                return null;
            return parentWritten is not null && frame.Name.Length > parentWritten.Length && frame.Name.StartsWith(parentWritten, StringComparison.Ordinal)
                ? "$parent" + frame.Name[parentWritten.Length..]
                : frame.Name;
        }

        private XElement Anchors(FrameDef frame)
        {
            var anchors = new XElement(Ui + "Anchors");
            foreach (var anchor in frame.AllAnchors)
            {
                var element = new XElement(Ui + "Anchor", new XAttribute("point", anchor.Point.ToString()));
                if (anchor.RelativeTo is { } target && target != frame.Parent)
                {
                    if (_byName.TryGetValue(target, out var other) && other.Parent == frame.Parent && other.ParentKey is { Length: > 0 } siblingKey)
                        element.SetAttributeValue("relativeKey", "$parent." + siblingKey);
                    else
                        element.SetAttributeValue("relativeTo", target);
                }

                if (anchor.RelativePoint != anchor.Point)
                    element.SetAttributeValue("relativePoint", anchor.RelativePoint.ToString());
                if (anchor.OffsetX != 0 || anchor.OffsetY != 0)
                {
                    element.Add(new XElement(Ui + "Offset", new XElement(Ui + "AbsDimension",
                        new XAttribute("x", Num(anchor.OffsetX)), new XAttribute("y", Num(anchor.OffsetY)))));
                }

                anchors.Add(element);
            }

            return anchors;
        }

        private void WriteRegionAttributes(FrameDef frame, XElement element)
        {
            if (frame.Kind == FrameKind.TEXTURE)
            {
                if (project.Editor.DesignObjectFor(frame.Name)?.DesignAsset is { Length: > 0 } asset)
                {
                    element.SetAttributeValue("file", $@"{options.ArtFolder}\{Path.GetFileNameWithoutExtension(asset)}");
                    if (!ArtFiles.Contains(asset))
                        ArtFiles.Add(asset);
                }
                else if (frame.Visual?.Texture?.File is { Length: > 0 } file)
                {
                    element.SetAttributeValue("file", file);
                }

                if (frame.Visual?.Texture?.BlendMode is { Length: > 0 } blend)
                    element.SetAttributeValue("alphaMode", blend);
            }
            else if (frame.Kind == FrameKind.FONTSTRING && frame.Visual?.Text is { } text)
            {
                if (text.FontTemplate is { Length: > 0 } font)
                    element.SetAttributeValue("inherits", font);
                if (text.Text is { Length: > 0 } literal)
                    element.SetAttributeValue("text", literal);
                if (text.JustifyH is { Length: > 0 } justifyH)
                    element.SetAttributeValue("justifyH", justifyH);
                if (text.JustifyV is { Length: > 0 } justifyV)
                    element.SetAttributeValue("justifyV", justifyV);
            }
        }

        private static void WriteRegionChildren(FrameDef frame, XElement element)
        {
            if (frame.Kind != FrameKind.TEXTURE || frame.Visual?.Texture is not { } texture)
                return;

            var coords = texture.TexCoords;
            var full = coords == default || coords == TexCoords.Full;
            if (!full)
            {
                element.Add(new XElement(Ui + "TexCoords", new XAttribute("left", Num(coords.Left)), new XAttribute("right", Num(coords.Right)),
                    new XAttribute("top", Num(coords.Top)), new XAttribute("bottom", Num(coords.Bottom))));
            }

            if (texture.Color is { } color)
            {
                element.Add(new XElement(Ui + "Color", new XAttribute("r", Num(color.R)), new XAttribute("g", Num(color.G)),
                    new XAttribute("b", Num(color.B)), new XAttribute("a", Num(color.A))));
            }
        }

        private static string Num(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
