using Runeforge.Core.Models;
using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>Loading an addon: toc order, FrameXML instantiation, templates, mixins and script handlers.</summary>
public class LoaderTests
{
    private const string Ui = "<Ui xmlns=\"http://www.blizzard.com/wow/ui/\">";

    private static SimWorld WorldWith(DictionaryFileSource files)
    {
        var world = new SimWorld { Files = files };
        return world;
    }

    private static void AssertLoaded(SimWorld world, bool ok) => Assert.True(ok, string.Join("; ", world.Errors));

    [Fact]
    public void ATocLoadsItsFilesInOrderRunningLuaAndInstantiatingXml()
    {
        var files = new DictionaryFileSource()
            .Add(@"Interface\AddOns\Demo\Demo.toc", "## Title: Demo\n## Interface: 30300\n\nFirst.lua\nPanel.xml\nLast.lua\n")
            .Add(@"Interface\AddOns\Demo\First.lua", "ORDER = 'first,'")
            .Add(@"Interface\AddOns\Demo\Last.lua", "ORDER = ORDER .. 'last' SEEN = tostring(DemoPanel ~= nil)")
            .Add(@"Interface\AddOns\Demo\Panel.xml", Ui + """
                <Frame name="DemoPanel" parent="UIParent"><Size x="100" y="50"/>
                  <Scripts><OnLoad>ORDER = ORDER .. 'xml,'</OnLoad></Scripts>
                </Frame></Ui>
                """);
        var world = WorldWith(files);

        AssertLoaded(world, world.LoadToc(@"Interface\AddOns\Demo\Demo.toc"));

        Assert.Equal("first,xml,last", world.GlobalString("ORDER"));
        Assert.Equal("true", world.GlobalString("SEEN"));
    }

    [Fact]
    public void AMissingFileIsReportedAndLoadingContinues()
    {
        var files = new DictionaryFileSource()
            .Add("Demo.toc", "Missing.lua\nThere.lua\n")
            .Add("There.lua", "OK = 'yes'");
        var world = WorldWith(files);

        var ok = world.LoadToc("Demo.toc");

        Assert.False(ok);
        Assert.Contains(world.Errors, e => e.Contains("Missing.lua"));
        Assert.Equal("yes", world.GlobalString("OK"));
    }

    [Fact]
    public void XmlFramesGetSizeAnchorsHiddenAndParentNames()
    {
        var world = new SimWorld();
        AssertLoaded(world, world.LoadXml(Ui + """
            <Frame name="Main" parent="UIParent" hidden="true" frameStrata="DIALOG">
              <Size><AbsDimension x="300" y="200"/></Size>
              <Anchors><Anchor point="CENTER" x="5" y="-6"/></Anchors>
              <Frames>
                <Button name="$parentClose"><Size x="24" y="24"/>
                  <Anchors><Anchor point="TOPRIGHT" relativeTo="$parent" x="-4" y="-4"/></Anchors>
                </Button>
              </Frames>
            </Frame></Ui>
            """));

        var project = world.Snapshot();
        var main = project.Find("Main")!;
        Assert.Equal(300, main.Width);
        Assert.Equal(5, main.OffsetX);
        Assert.False(main.Visible);
        Assert.Equal(Stratum.DIALOG, main.Stratum);
        var close = project.Find("MainClose")!;
        Assert.Equal("Main", close.Parent);
        Assert.Equal(FrameKind.BUTTON, close.Kind);
        Assert.Equal(AnchorPoint.TOPRIGHT, close.Point);
        Assert.Equal("Main", close.RelativeTo);
        Assert.Equal(-4, close.OffsetX);
    }

    [Fact]
    public void LayersCreateTexturesAndFontStringsWithTheirPaint()
    {
        var world = new SimWorld();
        world.Run("CANCEL = 'Cancel'");
        AssertLoaded(world, world.LoadXml(Ui + """
            <Frame name="Main"><Size x="100" y="100"/>
              <Layers><Layer level="BACKGROUND">
                <Texture name="$parentBg" file="Interface\Bg" setAllPoints="true"><TexCoords left="0" right="0.5" top="0" bottom="1"/></Texture>
              </Layer><Layer level="OVERLAY">
                <FontString name="$parentTitle" inherits="GameFontNormal" text="CANCEL" justifyH="LEFT"><Anchors><Anchor point="TOP"/></Anchors></FontString>
                <Texture name="$parentSolid"><Color r="1" g="0" b="0" a="0.5"/></Texture>
              </Layer></Layers>
            </Frame></Ui>
            """));

        var project = world.Snapshot();
        var bg = project.Find("MainBg")!;
        Assert.Equal("Interface\\Bg", bg.Visual!.Texture!.File);
        Assert.Equal("BACKGROUND", bg.Visual.DrawLayer);
        Assert.True(bg.SetAllPoints);
        Assert.Equal(0.5, bg.Visual.Texture.TexCoords.Right);
        var title = project.Find("MainTitle")!;
        Assert.Equal("Cancel", title.Visual!.Text!.Text);
        Assert.Equal("LEFT", title.Visual.Text.JustifyH);
        Assert.Equal("GameFontNormal", title.Visual.Text.FontTemplate);
        Assert.Equal(new ColorRgba(1, 0, 0, 0.5), project.Find("MainSolid")!.Visual!.Texture!.Color);
    }

    [Fact]
    public void TemplatesAreAppliedToXmlInstancesAndToCreateFrame()
    {
        var world = new SimWorld();
        AssertLoaded(world, world.LoadXml(Ui + """
            <Button name="CloseTemplate" virtual="true"><Size x="24" y="24"/>
              <Layers><Layer level="ARTWORK"><Texture name="$parentIcon" file="Interface\X"/></Layer></Layers>
            </Button>
            <Frame name="Main"><Size x="100" y="100"/>
              <Frames><Button name="$parentA" inherits="CloseTemplate"/></Frames>
            </Frame></Ui>
            """));
        AssertLoaded(world, world.Run("b = CreateFrame('Button', 'Dynamic', Main, 'CloseTemplate')"));

        var project = world.Snapshot();
        Assert.Null(project.Find("CloseTemplate"));
        Assert.Equal(24, project.Find("MainA")!.Width);
        Assert.Equal("Interface\\X", project.Find("MainAIcon")!.Visual!.Texture!.File);
        Assert.Equal(24, project.Find("Dynamic")!.Width);
        Assert.Equal("Dynamic", project.Find("DynamicIcon")!.Parent);
    }

    [Fact]
    public void AnUnknownTemplateInCreateFrameIsRecordedNotFatal()
    {
        var world = new SimWorld();

        AssertLoaded(world, world.Run("f = CreateFrame('Frame', 'F', nil, 'NoSuchTemplate')"));

        Assert.Contains("NoSuchTemplate", world.MissingTemplates);
        Assert.NotNull(world.Snapshot().Find("F"));
    }

    [Fact]
    public void ParentKeyStoresTheChildOnItsParent()
    {
        var world = new SimWorld();
        AssertLoaded(world, world.LoadXml(Ui + """
            <Frame name="Main"><Size x="10" y="10"/>
              <Layers><Layer level="BACKGROUND"><Texture parentKey="Bg"/></Layer></Layers>
              <Frames><Button parentKey="Go" name="$parentGo"/></Frames>
            </Frame></Ui>
            """));

        AssertLoaded(world, world.Run("A = Main.Go:GetObjectType() B = Main.Bg:GetObjectType() C = Main.Go:GetName()"));
        Assert.Equal("Button", world.GlobalString("A"));
        Assert.Equal("Texture", world.GlobalString("B"));
        Assert.Equal("MainGo", world.GlobalString("C"));
    }

    [Fact]
    public void MixinsAreAppliedBeforeOnLoadAndOnLoadRunsAfterTheChildrenExist()
    {
        var world = new SimWorld();
        world.Run("""
            DemoMixin = {}
            function DemoMixin:OnLoad() LOG = (LOG or '') .. 'load:' .. self:GetName() .. ':' .. tostring(self.Child ~= nil) .. ',' end
            function DemoMixin:Hello() return 'hi' end
            """);
        AssertLoaded(world, world.LoadXml(Ui + """
            <Frame name="Main" mixin="DemoMixin"><Size x="10" y="10"/>
              <Frames><Frame name="$parentChild" parentKey="Child"/></Frames>
              <Scripts><OnLoad>self:OnLoad()</OnLoad></Scripts>
            </Frame></Ui>
            """));

        Assert.Equal("load:Main:true,", world.GlobalString("LOG"));
        AssertLoaded(world, world.Run("H = Main:Hello()"));
        Assert.Equal("hi", world.GlobalString("H"));
    }

    [Fact]
    public void ScriptHandlersGetTheClientsParametersAndSupportFunctionAndMethodForms()
    {
        var world = new SimWorld();
        world.Run("""
            function GlobalHandler(self, button) LOG = (LOG or '') .. 'global:' .. tostring(button) .. ',' end
            """);
        AssertLoaded(world, world.LoadXml(Ui + """
            <Frame name="Main"><Size x="10" y="10"/>
              <Frames>
                <Button name="Inline"><Scripts><OnClick>LOG = (LOG or '') .. 'inline:' .. button .. ',' </OnClick></Scripts></Button>
                <Button name="ByFunction"><Scripts><OnClick function="GlobalHandler"/></Scripts></Button>
                <Button name="ByMethod"><Scripts><OnClick method="Clicked"/></Scripts></Button>
              </Frames>
              <Scripts><OnEvent>EVENT = event .. ':' .. arg1</OnEvent></Scripts>
            </Frame></Ui>
            """));
        world.Run("function ByMethod:Clicked(button) LOG = (LOG or '') .. 'method:' .. button .. ',' end Main:RegisterEvent('E')");

        world.Run("Inline:Click() ByFunction:Click() ByMethod:Click()");
        world.FireEvent("E", "one");

        Assert.Equal("inline:LeftButton,global:LeftButton,method:LeftButton,", world.GlobalString("LOG"));
        Assert.Equal("E:one", world.GlobalString("EVENT"));
    }

    [Fact]
    public void ScriptFilesInlineScriptsAndIncludesRunRelativeToTheXmlFile()
    {
        var files = new DictionaryFileSource()
            .Add(@"A\Main.xml", Ui + "<Script file=\"Code.lua\"/><Script>INLINE = 'yes'</Script><Include file=\"Other.xml\"/></Ui>")
            .Add(@"A\Code.lua", "FROMFILE = 'yes'")
            .Add(@"A\Other.xml", Ui + "<Frame name=\"Included\"><Size x=\"1\" y=\"1\"/></Frame></Ui>");
        var world = WorldWith(files);

        AssertLoaded(world, world.LoadFile(@"A\Main.xml"));

        Assert.Equal("yes", world.GlobalString("FROMFILE"));
        Assert.Equal("yes", world.GlobalString("INLINE"));
        Assert.NotNull(world.Find("Included"));
    }

    [Fact]
    public void AnchorsToFramesDefinedLaterResolveAfterTheFileLoads()
    {
        var world = new SimWorld();
        AssertLoaded(world, world.LoadXml(Ui + """
            <Frame name="First"><Size x="10" y="10"/><Anchors><Anchor point="LEFT" relativeTo="Second" relativePoint="RIGHT"/></Anchors></Frame>
            <Frame name="Second"><Size x="10" y="10"/><Anchors><Anchor point="CENTER"/></Anchors></Frame></Ui>
            """));

        Assert.Equal("Second", world.Snapshot().Find("First")!.RelativeTo);
    }

    [Fact]
    public void ABadAnchorTargetIsAnError()
    {
        var world = new SimWorld();

        var ok = world.LoadXml(Ui + "<Frame name=\"A\"><Anchors><Anchor point=\"CENTER\" relativeTo=\"Nope\"/></Anchors></Frame></Ui>");

        Assert.False(ok);
        Assert.Contains(world.Errors, e => e.Contains("Nope"));
    }

    [Fact]
    public void StatusBarsScrollChildrenAndStateTexturesLoad()
    {
        var world = new SimWorld();
        AssertLoaded(world, world.LoadXml(Ui + """
            <StatusBar name="Bar" minValue="0" maxValue="50" defaultValue="10"><Size x="100" y="10"/><BarTexture file="Interface\Bar"/><BarColor r="0" g="1" b="0"/></StatusBar>
            <ScrollFrame name="Scroll"><Size x="100" y="100"/><ScrollChild><Frame name="Content"><Size x="100" y="300"/></Frame></ScrollChild></ScrollFrame>
            <Button name="B"><Size x="10" y="10"/><NormalTexture file="Interface\Up"/></Button></Ui>
            """));

        var project = world.Snapshot();
        var bar = project.Find("Bar")!.Visual!.StatusBar!;
        Assert.Equal(50, bar.MaxValue);
        Assert.Equal(10, bar.DefaultValue);
        Assert.Equal("Interface\\Bar", bar.BarTexture);
        AssertLoaded(world, world.Run("SC = Scroll:GetScrollChild():GetName() N = B:GetNormalTexture():GetTexture()"));
        Assert.Equal("Content", world.GlobalString("SC"));
        Assert.Equal("Interface\\Up", world.GlobalString("N"));
    }

    [Fact]
    public void OtherWidgetTypesKeepTheirTagAsTheirObjectType()
    {
        var world = new SimWorld();
        AssertLoaded(world, world.LoadXml(Ui + "<DressUpModel name=\"M\"><Size x=\"1\" y=\"1\"/></DressUpModel><CheckButton name=\"C\"/></Ui>"));

        AssertLoaded(world, world.Run("A = M:GetObjectType() B = C:GetObjectType()"));
        Assert.Equal("DressUpModel", world.GlobalString("A"));
        Assert.Equal("CheckButton", world.GlobalString("B"));
    }

    [Fact]
    public void AttributesAreSetBeforeTheChildrenLoadSoAChildCanReadItsParents()
    {
        var files = new DictionaryFileSource().Add(@"Interface\AddOns\Demo\Panel.xml", Ui + """
            <Button name="Holder" parent="UIParent">
              <Attributes><Attribute name="atlasName" value="art" type="string"/><Attribute name="n" value="3" type="number"/></Attributes>
              <Frames><Frame parentKey="Child"><Scripts><OnLoad>SEEN = self:GetParent():GetAttribute('atlasName') .. self:GetParent():GetAttribute('n')</OnLoad></Scripts></Frame></Frames>
            </Button></Ui>
            """);
        var world = WorldWith(files);

        AssertLoaded(world, world.LoadFile(@"Interface\AddOns\Demo\Panel.xml"));

        Assert.Equal("art3", world.GlobalString("SEEN"));
    }

    [Fact]
    public void AButtonTextRegionIsAFontStringThatSetTextKeepsInStep()
    {
        var files = new DictionaryFileSource().Add(@"Interface\AddOns\Demo\Panel.xml", Ui + """
            <Button name="Tab" parent="UIParent" text="Hello"><ButtonText name="$parentText"/></Button></Ui>
            """);
        var world = WorldWith(files);

        AssertLoaded(world, world.LoadFile(@"Interface\AddOns\Demo\Panel.xml"));
        Assert.True(world.Run("TabLabel = TabText:GetText() Tab:SetText('Bye') AFTER = TabText:GetText() SAME = tostring(Tab:GetFontString() == TabText)"), string.Join("; ", world.Errors));

        Assert.Equal("Hello", world.GlobalString("TabLabel"));
        Assert.Equal("Bye", world.GlobalString("AFTER"));
        Assert.Equal("true", world.GlobalString("SAME"));
    }

    [Fact]
    public void AScriptThatFailsWhileDeferredIsRetriedAfterTheRestHasLoaded()
    {
        var files = new DictionaryFileSource()
            .Add(@"A.lua", "Early = Late.value")
            .Add(@"B.lua", "Late = { value = 1 }");
        var world = WorldWith(files);

        world.DeferFailingScripts = true;
        world.LoadFile("A.lua");
        world.LoadFile("B.lua");
        world.RetryDeferredScripts();
        world.DeferFailingScripts = false;

        Assert.Empty(world.Errors);
        Assert.Equal("1", world.GlobalString("Early"));
    }

    [Fact]
    public void ADeferredScriptThatStillFailsIsReported()
    {
        var files = new DictionaryFileSource().Add("A.lua", "error('boom')");
        var world = WorldWith(files);

        world.DeferFailingScripts = true;
        world.LoadFile("A.lua");
        Assert.Empty(world.Errors);
        world.RetryDeferredScripts();

        Assert.Contains(world.Errors, e => e.Contains("boom"));
    }

    [Fact]
    public void ANamedStateTextureIsAGlobalAndTheButtonKnowsItsTextWidth()
    {
        var files = new DictionaryFileSource().Add("P.xml", Ui + """
            <Button name="Tab" parent="UIParent" text="Hello">
              <ButtonText name="$parentText"/>
              <HighlightTexture name="$parentHighlightTexture" file="Interface\Tab-Highlight"/>
            </Button></Ui>
            """);
        var world = WorldWith(files);

        AssertLoaded(world, world.LoadFile("P.xml"));
        Assert.True(world.Run("""
            TabHighlightTexture:SetWidth(Tab:GetTextWidth() + 30)
            W = TabHighlightTexture:GetWidth()
            SAME = tostring(Tab:GetHighlightTexture() == TabHighlightTexture)
            """), string.Join("; ", world.Errors));

        Assert.Equal("true", world.GlobalString("SAME"));
        Assert.True(double.Parse(world.GlobalString("W")!, System.Globalization.CultureInfo.InvariantCulture) > 30);
    }
}
