using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>Which frames an inherited template created, so exporters can leave them to the client.</summary>
public class TemplateProvenanceTests
{
    private const string Ui = "<Ui xmlns=\"http://www.blizzard.com/wow/ui/\">";

    private static SimWorld Load(string xml)
    {
        var world = new SimWorld { Files = new DictionaryFileSource().Add("P.xml", Ui + xml + "</Ui>") };
        Assert.True(world.LoadFile("P.xml"), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void ChildrenFromAnInheritedTemplateAreMarkedAndTheInstancesOwnAreNot()
    {
        var world = Load("""
            <Button name="RowTemplate" virtual="true">
              <Layers><Layer><Texture parentKey="Icon"/></Layer></Layers>
              <Scripts><OnLoad>self.Made = self:CreateTexture()</OnLoad></Scripts>
            </Button>
            <Button name="Row" inherits="RowTemplate" parent="UIParent">
              <Layers><Layer><FontString parentKey="Extra"/></Layer></Layers>
            </Button>
            """);
        Assert.True(world.Run("ICON, MADE, EXTRA = Row.Icon, Row.Made, Row.Extra"), string.Join("; ", world.Errors));

        var row = world.Find("Row")!;
        Assert.Null(row.TemplateOwner);
        Assert.Same(row, world.ObjectOf(world.Global("ICON"))!.TemplateOwner);
        Assert.Same(row, world.ObjectOf(world.Global("MADE"))!.TemplateOwner);
        Assert.Null(world.ObjectOf(world.Global("EXTRA"))!.TemplateOwner);
    }

    [Fact]
    public void CreateFrameWithATemplateMarksWhatTheTemplateMade()
    {
        var world = Load("""<Frame name="CardTemplate" virtual="true"><Frames><Button parentKey="Go"/></Frames></Frame>""");

        Assert.True(world.Run("""
            CARD = CreateFrame("Frame", "Card", UIParent, "CardTemplate")
            GO = CARD.Go
            MINE = CARD:CreateTexture()
            """), string.Join("; ", world.Errors));

        var card = world.Find("Card")!;
        Assert.Same(card, world.ObjectOf(world.Global("GO"))!.TemplateOwner);
        Assert.Null(world.ObjectOf(world.Global("MINE"))!.TemplateOwner);
    }

    [Fact]
    public void ATemplateInsideATemplateBelongsToTheOuterInstance()
    {
        var world = Load("""
            <Frame name="InnerTemplate" virtual="true"><Layers><Layer><Texture parentKey="Dot"/></Layer></Layers></Frame>
            <Frame name="OuterTemplate" virtual="true"><Frames><Frame parentKey="Box" inherits="InnerTemplate"/></Frames></Frame>
            <Frame name="Outer" inherits="OuterTemplate" parent="UIParent"/>
            """);
        Assert.True(world.Run("BOX, DOT = Outer.Box, Outer.Box.Dot"), string.Join("; ", world.Errors));

        var outer = world.Find("Outer")!;
        Assert.Same(outer, world.ObjectOf(world.Global("BOX"))!.TemplateOwner);
        Assert.Same(outer, world.ObjectOf(world.Global("DOT"))!.TemplateOwner);
    }

    [Fact]
    public void TheSnapshotCarriesFromTemplate()
    {
        var world = Load("""
            <Frame name="T" virtual="true"><Layers><Layer><Texture parentKey="Bg"/></Layer></Layers></Frame>
            <Frame name="Inst" inherits="T" parent="UIParent"><Size x="10" y="10"/></Frame>
            """);

        var project = world.Snapshot(0);

        Assert.False(project.Find("Inst")!.FromTemplate);
        Assert.Contains(project.Frames, f => f.Parent == "Inst" && f.FromTemplate);
    }

    [Fact]
    public void AButtonsLabelAndStateTexturesFromATemplateAreMarkedButItsOwnAreNot()
    {
        var world = Load("""
            <Button name="TabTemplate" virtual="true">
              <ButtonText name="$parentText"/>
              <HighlightTexture name="$parentHighlightTexture" file="Interface\Highlight"/>
            </Button>
            <Button name="Tab" inherits="TabTemplate" parent="UIParent" text="Go">
              <NormalTexture file="Interface\Own"/>
            </Button>
            """);

        var project = world.Snapshot(0);

        Assert.True(project.Find("TabText")!.FromTemplate);
        Assert.True(project.Find("TabHighlightTexture")!.FromTemplate);
        var own = project.Frames.Single(f => f.Parent == "Tab" && f.Visual?.Texture?.File == @"Interface\Own");
        Assert.False(own.FromTemplate);
    }

    [Fact]
    public void AButtonsLabelRegionIsMarkedAsButtonTextAndStaysVisibleWithItsText()
    {
        var world = Load("""
            <Button name="TabTemplate" virtual="true"><ButtonText name="$parentText"/></Button>
            <Button name="Tab" inherits="TabTemplate" parent="UIParent" text="Go"/>
            <Button name="Own" parent="UIParent" text="Mine"><ButtonText name="$parentText"/></Button>
            """);

        var project = world.Snapshot(0);

        Assert.Equal("ButtonText", project.Find("TabText")!.WidgetType);
        Assert.True(project.Find("TabText")!.FromTemplate);
        Assert.True(project.Find("TabText")!.Visible);
        Assert.Equal("Go", project.Find("TabText")!.Visual!.Text!.Text);
        Assert.Equal("ButtonText", project.Find("OwnText")!.WidgetType);
        Assert.False(project.Find("OwnText")!.FromTemplate);
        Assert.Equal("Mine", project.Find("OwnText")!.Visual!.Text!.Text);
        Assert.Null(project.Find("Own")!.Visual?.Text);
    }
}
