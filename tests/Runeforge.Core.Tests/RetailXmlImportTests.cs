using Runeforge.Core.Import;
using Runeforge.Core.Models;
using Runeforge.Core.Serialization;
using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>FrameXML written in the retail style that Ascension's own UI uses: attribute offsets, parentKey, more widgets.</summary>
public class RetailXmlImportTests
{
    private const string Header = "<Ui xmlns=\"http://www.blizzard.com/wow/ui/\">";

    private static Project Import(string body)
    {
        var result = FrameXmlImporter.Import(Header + body + "</Ui>", "t.xml");
        Assert.NotNull(result.Project);
        return result.Project!;
    }

    [Fact]
    public void AnchorOffsetsMayBeAttributes()
    {
        var project = Import("""
            <Frame name="Panel" parent="UIParent">
              <Size x="200" y="100"/>
              <Anchors><Anchor point="TOP" x="-64" y="-14"/></Anchors>
            </Frame>
            """);

        var panel = project.Find("Panel")!;
        Assert.Equal(-64, panel.OffsetX);
        Assert.Equal(-14, panel.OffsetY);
    }

    [Fact]
    public void AnOffsetChildStillWinsOverAbsentAttributes()
    {
        var project = Import("""
            <Frame name="Panel" parent="UIParent">
              <Size><AbsDimension x="200" y="100"/></Size>
              <Anchors><Anchor point="TOP"><Offset><AbsDimension x="5" y="6"/></Offset></Anchor></Anchors>
            </Frame>
            """);

        Assert.Equal(5, project.Find("Panel")!.OffsetX);
        Assert.Equal(6, project.Find("Panel")!.OffsetY);
    }

    [Theory]
    [InlineData("BACKGROUND")]
    [InlineData("BORDER")]
    [InlineData("ARTWORK")]
    [InlineData("OVERLAY")]
    [InlineData("HIGHLIGHT")]
    public void RegionsRememberTheirLayer(string level)
    {
        var project = Import($"""
            <Frame name="Panel" parent="UIParent">
              <Size x="10" y="10"/>
              <Layers><Layer level="{level}"><Texture name="Art" file="Interface\Foo"/><FontString name="Label"/></Layer></Layers>
            </Frame>
            """);

        Assert.Equal(level, project.Find("Art")!.Visual!.DrawLayer);
        Assert.Equal(level, project.Find("Label")!.Visual?.DrawLayer);
    }

    [Fact]
    public void ParentKeyIsKept()
    {
        var project = Import("""
            <Frame name="Panel" parent="UIParent">
              <Size x="10" y="10"/>
              <Frames><Button name="Go" parentKey="GoButton"><Size x="5" y="5"/></Button></Frames>
            </Frame>
            """);

        Assert.Equal("GoButton", project.Find("Go")!.ParentKey);
        Assert.Null(project.Find("Panel")!.ParentKey);
    }

    [Theory]
    [InlineData("EditBox")]
    [InlineData("ScrollFrame")]
    [InlineData("Slider")]
    [InlineData("DressUpModel")]
    [InlineData("MessageFrame")]
    [InlineData("Cooldown")]
    public void OtherFrameWidgetsAreKeptWithTheirType(string tag)
    {
        var project = Import($"""
            <Frame name="Panel" parent="UIParent">
              <Size x="10" y="10"/>
              <Frames><{tag} name="Widget"><Size x="5" y="5"/><Anchors><Anchor point="TOP" x="1" y="2"/></Anchors></{tag}></Frames>
            </Frame>
            """);

        var widget = project.Find("Widget")!;
        Assert.Equal(FrameKind.OTHER, widget.Kind);
        Assert.Equal(tag, widget.WidgetType);
        Assert.Equal("Panel", widget.Parent);
        Assert.Equal(1, widget.OffsetX);
    }

    [Fact]
    public void ChildrenOfAKeptWidgetStayUnderIt()
    {
        var project = Import("""
            <Frame name="Panel" parent="UIParent">
              <Size x="10" y="10"/>
              <Frames>
                <DressUpModel name="Model"><Size x="5" y="5"/>
                  <Frames><Button name="Apply"><Size x="2" y="2"/></Button></Frames>
                </DressUpModel>
              </Frames>
            </Frame>
            """);

        Assert.Equal("Model", project.Find("Apply")!.Parent);
    }

    [Fact]
    public void ACheckButtonIsAButtonThatRemembersItsType()
    {
        var project = Import("""
            <Frame name="Panel" parent="UIParent"><Size x="10" y="10"/>
              <Frames><CheckButton name="Box"><Size x="5" y="5"/></CheckButton></Frames>
            </Frame>
            """);

        var box = project.Find("Box")!;
        Assert.Equal(FrameKind.BUTTON, box.Kind);
        Assert.Equal("CheckButton", box.WidgetType);
    }

    [Fact]
    public void WidgetTypeAndParentKeyRoundTripThroughTheProjectFile()
    {
        var project = new Project
        {
            Name = "t",
            Frames = [new FrameDef { Name = "A", Kind = FrameKind.OTHER, WidgetType = "EditBox", ParentKey = "Input" }],
        };

        var text = ProjectCodec.Serialize(project);
        var back = ProjectCodec.Parse(text);

        Assert.Contains("\"widgetType\": \"EditBox\"", text);
        Assert.Contains("\"parentKey\": \"Input\"", text);
        Assert.Equal(project, back.Project);
        Assert.DoesNotContain("widgetType", ProjectCodec.Serialize(new Project { Name = "t", Frames = [new FrameDef { Name = "A" }] }));
    }
}
