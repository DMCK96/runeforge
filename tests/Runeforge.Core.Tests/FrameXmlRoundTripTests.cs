using Runeforge.Core.Export;
using Runeforge.Core.Import;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>An exported layout reads back into the same project when its templates are kept.</summary>
public class FrameXmlRoundTripTests
{
    [Fact]
    public void ExportThenImportKeepsNamesTemplatesAnchorsAndVisuals()
    {
        var project = new Project
        {
            Name = "Win",
            Frames =
            [
                new FrameDef { Name = "RowTemplate", Kind = FrameKind.BUTTON, Virtual = true, Width = 200, Height = 30 },
                new FrameDef { Name = "RowTemplate.Icon", Parent = "RowTemplate", ParentKey = "Icon", Kind = FrameKind.TEXTURE, Width = 24, Height = 24,
                    Point = AnchorPoint.LEFT, RelativePoint = AnchorPoint.LEFT, OffsetX = 4,
                    Visual = new FrameVisual { DrawLayer = "ARTWORK", Texture = new TextureVisual(@"Interface\Icons\Sword", TexCoords.Full, null, null, null, null) } },
                new FrameDef { Name = "Win", Width = 600, Height = 450, Point = AnchorPoint.CENTER, RelativePoint = AnchorPoint.CENTER },
                new FrameDef { Name = "WinRow1", Parent = "Win", Kind = FrameKind.BUTTON, Inherits = "RowTemplate", Width = 200, Height = 30, OffsetX = 10, OffsetY = -40 },
            ],
        };

        var xml = FrameXmlExporter.Build(project, new FrameXmlExportOptions(@"Interface\AddOns\X\Art")).Xml;
        var imported = FrameXmlImporter.Import(xml, "Win.xml", new FrameXmlImportOptions { KeepTemplates = true }).Project!;

        Assert.True(imported.Find("RowTemplate")!.Virtual);
        var icon = Assert.Single(imported.Frames, f => f.Parent == "RowTemplate");
        Assert.Equal(("Icon", 24.0, 4.0, AnchorPoint.LEFT), (icon.ParentKey, icon.Width, icon.OffsetX, icon.Point));
        Assert.Equal("RowTemplate.Icon", icon.Name);
        Assert.Equal(@"Interface\Icons\Sword", icon.Visual!.Texture!.File);
        var row = imported.Find("WinRow1")!;
        Assert.Equal(("Win", "RowTemplate", 10.0, -40.0), (row.Parent, row.Inherits, row.OffsetX, row.OffsetY));
        Assert.DoesNotContain(imported.Frames, f => f.Parent == "WinRow1");
    }

    [Fact]
    public void ARelativeKeyAnchorResolvesToTheSiblingWithThatKey()
    {
        const string xml = """
            <Ui xmlns="http://www.blizzard.com/wow/ui/">
              <Frame name="Win" parent="UIParent"><Size x="100" y="100"/>
                <Frames>
                  <Button name="$parentGo"><Size x="20" y="20"/>
                    <Anchors><Anchor point="TOP" relativeKey="$parent.Title" relativePoint="BOTTOM"/></Anchors>
                  </Button>
                  <Frame parentKey="Title"><Size x="50" y="10"/></Frame>
                </Frames>
              </Frame>
            </Ui>
            """;

        var imported = FrameXmlImporter.Import(xml, "Win.xml", new FrameXmlImportOptions { KeepTemplates = true }).Project!;

        var title = imported.Frames.Single(f => f.ParentKey == "Title");
        Assert.Equal(title.Name, imported.Find("WinGo")!.RelativeTo);
    }
}
