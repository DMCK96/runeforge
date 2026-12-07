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
        context.AssignNames(roots);
        var document = new XElement(Ui + "Ui");
        foreach (var root in roots)
            document.Add(context.Write(root));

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
        private readonly Dictionary<string, string?> _global = [];
        private HashSet<string> _anchorTargets = [];

        /// <summary>
        /// Decides every frame's <c>name</c> attribute and the global name other frames anchor to it by. A named frame keeps
        /// its name (written as <c>$parent...</c> when it starts with its parent's); an unnamed one that something anchors to
        /// is given <c>$parent</c> plus its identity without punctuation, because <c>Texture#22784</c> exists only in the
        /// editor; unnamed frames nothing anchors to stay unnamed.
        /// </summary>
        public void AssignNames(IEnumerable<FrameDef> roots)
        {
            _anchorTargets = project.Frames.Where(f => !f.FromTemplate)
                .SelectMany(f => f.AllAnchors.Select(a => (Frame: f, Target: a.RelativeTo)))
                .Where(t => t.Target is not null && t.Target != t.Frame.Parent && !IsKeyedSibling(t.Frame, t.Target))
                .Select(t => t.Target!)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var root in roots)
                Assign(root, null, root.Virtual);
        }

        private bool IsKeyedSibling(FrameDef frame, string target) =>
            _byName.TryGetValue(target, out var other) && other.Parent == frame.Parent && other.ParentKey is { Length: > 0 };

        private void Assign(FrameDef frame, FrameDef? parent, bool inTemplate)
        {
            string? written;
            string? global;
            var parentGlobal = parent is null ? null : _global.GetValueOrDefault(parent.Name);
            if (frame.Virtual || parent is null)
            {
                written = global = frame.Name;
            }
            else if (!frame.Anonymous && !frame.Name.Contains('.') && !frame.Name.Contains('#'))
            {
                written = parentGlobal is not null && frame.Name.Length > parentGlobal.Length && frame.Name.StartsWith(parentGlobal, StringComparison.Ordinal)
                    ? "$parent" + frame.Name[parentGlobal.Length..]
                    : frame.Name;
                global = inTemplate ? written : frame.Name;
            }
            else if (_anchorTargets.Contains(frame.Name))
            {
                var suffix = new string(frame.Name.Where(char.IsLetterOrDigit).ToArray());
                while (_byName.ContainsKey((parentGlobal ?? string.Empty) + suffix))
                    suffix += "_";
                written = "$parent" + suffix;
                global = inTemplate ? written : (parentGlobal ?? string.Empty) + suffix;
            }
            else
            {
                written = global = null;
            }

            _written[frame.Name] = written;
            _global[frame.Name] = global;
            foreach (var child in _children[frame.Name].Where(c => !c.FromTemplate))
                Assign(child, frame, inTemplate);
        }

        public List<ExportDiagnostic> Diagnostics { get; } = [];

        public List<string> ArtFiles { get; } = [];

        public XElement Write(FrameDef frame)
        {
            var element = new XElement(Ui + ElementName(frame));
            var written = _written.GetValueOrDefault(frame.Name);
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

            var label = frame.Kind == FrameKind.BUTTON ? _children[frame.Name].FirstOrDefault(IsButtonText) : null;
            if (label?.Visual?.Text?.Text is { Length: > 0 } labelText)
                element.SetAttributeValue("text", labelText);

            var children = _children[frame.Name].Where(c => !c.FromTemplate).ToList();
            var regions = children.Where(c => IsRegion(c) && !IsButtonText(c)).ToList();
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
                        layerElement.Add(Write(region));
                    layers.Add(layerElement);
                }

                element.Add(layers);
            }

            var frames = children.Where(c => !IsRegion(c)).ToList();
            if (frames.Count > 0)
                element.Add(new XElement(Ui + "Frames", frames.Select(Write)));
            if (label is { FromTemplate: false })
                element.Add(Write(label));
            return element;
        }

        /// <summary>A button's label region: written as the button's <c>text</c> and, when it is the button's own, as a <c>ButtonText</c> element.</summary>
        private static bool IsButtonText(FrameDef frame) => frame.Kind == FrameKind.FONTSTRING && frame.WidgetType == "ButtonText";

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
                    else if (_global.GetValueOrDefault(target) is { } named)
                        element.SetAttributeValue("relativeTo", named);
                    else
                        Diagnostics.Add(new ExportDiagnostic(ExportSeverity.Error, "anchor-target-missing",
                            $"{frame.Name} is anchored to {target}, which is not in the exported window or has no name the client could find it by.", frame.Name));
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
