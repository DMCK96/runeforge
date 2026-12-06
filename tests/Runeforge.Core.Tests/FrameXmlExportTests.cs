using System.Xml.Linq;
using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>FrameXML export: virtual templates first, then the window, leaving template-made frames to the client.</summary>
public class FrameXmlExportTests
{
    private static readonly XNamespace Ui = "http://www.blizzard.com/wow/ui/";
    private static readonly FrameXmlExportOptions Options = new(@"Interface\AddOns\CoAItemProbe\Art");

    private static Project Window() => new()
    {
        Name = "Win",
        Frames =
        [
            new FrameDef { Name = "RowTemplate", Kind = FrameKind.BUTTON, Virtual = true, Width = 200, Height = 30 },
            new FrameDef { Name = "RowTemplate.Icon", Parent = "RowTemplate", ParentKey = "Icon", Kind = FrameKind.TEXTURE, Width = 24, Height = 24,
                Point = AnchorPoint.LEFT, RelativePoint = AnchorPoint.LEFT, OffsetX = 4,
                Visual = new FrameVisual { DrawLayer = "ARTWORK", Texture = new TextureVisual(@"Interface\Icons\Sword", new TexCoords(0.1, 0.9, 0.1, 0.9), null, null, null, null) } },
            new FrameDef { Name = "CoAEnchantingFrame", Width = 600, Height = 450, Point = AnchorPoint.CENTER, RelativePoint = AnchorPoint.CENTER,
                Inherits = "NineSlicePanelTemplate2" },
            new FrameDef { Name = "CoAEnchantingFrame.Title", Parent = "CoAEnchantingFrame", ParentKey = "Title", Kind = FrameKind.FONTSTRING,
                Point = AnchorPoint.TOP, RelativePoint = AnchorPoint.TOP, OffsetY = -8,
                Visual = new FrameVisual { DrawLayer = "OVERLAY", Text = new TextVisual("Enchanting", null, null, "GameFontNormal") } },
            new FrameDef { Name = "CoAEnchantingFrame.NineSlice", Parent = "CoAEnchantingFrame", ParentKey = "NineSlice", FromTemplate = true },
            new FrameDef { Name = "CoAEnchantingFrameRow1", Parent = "CoAEnchantingFrame", Kind = FrameKind.BUTTON, Inherits = "RowTemplate",
                RelativeTo = "CoAEnchantingFrame.Title", Point = AnchorPoint.TOP, RelativePoint = AnchorPoint.BOTTOM, OffsetY = -10 },
        ],
    };

    private static XElement Root(FrameXmlExport export)
    {
        Assert.DoesNotContain(export.Diagnostics, d => d.Severity == ExportSeverity.Error);
        return XDocument.Parse(export.Xml).Root!;
    }

    [Fact]
    public void TemplatesComeFirstAndAreVirtual()
    {
        var root = Root(FrameXmlExporter.Build(Window(), Options));

        var first = root.Elements().First();
        Assert.Equal(Ui + "Button", first.Name);
        Assert.Equal("RowTemplate", (string?)first.Attribute("name"));
        Assert.Equal("true", (string?)first.Attribute("virtual"));
        var icon = first.Descendants(Ui + "Texture").Single();
        Assert.Equal("Icon", (string?)icon.Attribute("parentKey"));
        Assert.Null(icon.Attribute("name"));
        Assert.Equal(@"Interface\Icons\Sword", (string?)icon.Attribute("file"));
        Assert.Equal("0.1", (string?)icon.Element(Ui + "TexCoords")!.Attribute("left"));
    }

    [Fact]
    public void TheWindowKeepsInheritsParentKeysAnchorsAndFontsButNotTemplateChildren()
    {
        var root = Root(FrameXmlExporter.Build(Window(), Options));

        var window = root.Elements(Ui + "Frame").Single(e => (string?)e.Attribute("name") == "CoAEnchantingFrame");
        Assert.Equal("NineSlicePanelTemplate2", (string?)window.Attribute("inherits"));
        Assert.Equal("UIParent", (string?)window.Attribute("parent"));
        Assert.DoesNotContain(window.Descendants(), e => (string?)e.Attribute("parentKey") == "NineSlice");

        var title = window.Descendants(Ui + "FontString").Single();
        Assert.Equal("Title", (string?)title.Attribute("parentKey"));
        Assert.Equal("GameFontNormal", (string?)title.Attribute("inherits"));
        Assert.Equal("Enchanting", (string?)title.Attribute("text"));
        Assert.Equal("OVERLAY", (string?)title.Parent!.Attribute("level"));

        var row = window.Descendants(Ui + "Button").Single(e => (string?)e.Attribute("name") == "$parentRow1");
        Assert.Equal("RowTemplate", (string?)row.Attribute("inherits"));
        var anchor = row.Element(Ui + "Anchors")!.Element(Ui + "Anchor")!;
        Assert.Equal("$parent.Title", (string?)anchor.Attribute("relativeKey") ?? (string?)anchor.Attribute("relativeTo"));
    }

    [Fact]
    public void ATemplateNameUsedTwiceOrTakenByTheClientIsRefused()
    {
        var duplicate = Window() with { Frames = [.. Window().Frames, new FrameDef { Name = "RowTemplate2", Virtual = true }] };
        duplicate = duplicate with { Frames = [.. duplicate.Frames.Select(f => f.Name == "RowTemplate2" ? f with { Name = "RowTemplate" } : f)] };
        var taken = Window() with { Frames = [.. Window().Frames, new FrameDef { Name = "GameFontNormal", Virtual = true }] };

        var first = FrameXmlExporter.Build(duplicate, Options);
        var second = FrameXmlExporter.Build(taken, Options with { IsClientGlobal = name => name == "GameFontNormal" });

        Assert.Contains(first.Diagnostics, d => d.Severity == ExportSeverity.Error && d.Code == "template-duplicate");
        Assert.Contains(second.Diagnostics, d => d.Severity == ExportSeverity.Error && d.Code == "name-taken");
        Assert.Equal(string.Empty, first.Xml);
    }

    [Fact]
    public void AMissingBindingStopsTheExport()
    {
        var project = Window() with { Editor = new EditorMetadata { Bindings = ["CoAEnchantingFrame.Ledger"] } };

        var export = FrameXmlExporter.Build(project, Options);

        Assert.Contains(export.Diagnostics, d => d.Code == "binding-missing");
        Assert.Equal(string.Empty, export.Xml);
    }

    [Fact]
    public void OwnerArtIsReferencedFromTheArtFolder()
    {
        var project = Window() with
        {
            Frames = [.. Window().Frames, new FrameDef { Name = "CoAEnchantingFrame.Crest", Parent = "CoAEnchantingFrame", ParentKey = "Crest", Kind = FrameKind.TEXTURE }],
            Editor = new EditorMetadata { DesignObjects = [new DesignObjectMetadata { FrameName = "CoAEnchantingFrame.Crest", DesignAsset = "art/crest.png" }] },
        };

        var export = FrameXmlExporter.Build(project, Options);

        var crest = Root(export).Descendants(Ui + "Texture").Single(e => (string?)e.Attribute("parentKey") == "Crest");
        Assert.Equal(@"Interface\AddOns\CoAItemProbe\Art\crest", (string?)crest.Attribute("file"));
        Assert.Equal(["art/crest.png"], export.ArtFiles);
    }
}
