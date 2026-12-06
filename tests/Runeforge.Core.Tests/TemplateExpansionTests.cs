using System.Xml.Linq;
using Runeforge.Core.Import;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>Elements that inherit a virtual template get the template's size, anchors, layers and children.</summary>
public class TemplateExpansionTests
{
    private const string Header = "<Ui xmlns=\"http://www.blizzard.com/wow/ui/\">";

    private static FrameXmlImportResult Import(string body, FrameXmlImportOptions? options = null) =>
        FrameXmlImporter.Import(Header + body + "</Ui>", "t.xml", options);

    [Fact]
    public void AnInstanceTakesSizeAnchorsAttributesAndChildrenFromItsTemplate()
    {
        var project = Import("""
            <Frame name="PanelTemplate" virtual="true" hidden="true">
              <Size x="300" y="200"/>
              <Anchors><Anchor point="CENTER" x="5" y="6"/></Anchors>
              <Layers><Layer level="BACKGROUND"><Texture name="$parentBg" file="Interface\Bg"><Size x="10" y="10"/></Texture></Layer></Layers>
              <Frames><Button name="$parentClose"><Size x="24" y="24"/></Button></Frames>
            </Frame>
            <Frame name="Main" parent="UIParent" inherits="PanelTemplate"/>
            """).Project!;

        var main = project.Find("Main")!;
        Assert.Equal(300, main.Width);
        Assert.Equal(200, main.Height);
        Assert.Equal(5, main.OffsetX);
        Assert.False(main.Visible);
        Assert.Equal("PanelTemplate", main.Inherits);
        Assert.Equal("Main", project.Find("MainBg")!.Parent);
        Assert.Equal("Interface\\Bg", project.Find("MainBg")!.Visual!.Texture!.File);
        Assert.Equal("Main", project.Find("MainClose")!.Parent);
    }

    [Fact]
    public void TheTemplateDefinitionItselfIsNotImportedAsAFrame()
    {
        var project = Import("""
            <Button name="Tpl" virtual="true"><Size x="10" y="10"/></Button>
            <Frame name="Main" parent="UIParent"><Size x="5" y="5"/></Frame>
            """).Project!;

        Assert.Null(project.Find("Tpl"));
        Assert.NotNull(project.Find("Main"));
    }

    [Fact]
    public void TheInstancesOwnSizeAndAnchorsWin()
    {
        var project = Import("""
            <Frame name="Tpl" virtual="true"><Size x="300" y="200"/><Anchors><Anchor point="CENTER" x="5" y="6"/></Anchors></Frame>
            <Frame name="Main" parent="UIParent" inherits="Tpl"><Size x="40" y="30"/><Anchors><Anchor point="TOP" x="1" y="2"/></Anchors></Frame>
            """).Project!;

        var main = project.Find("Main")!;
        Assert.Equal(40, main.Width);
        Assert.Equal(AnchorPoint.TOP, main.Point);
        Assert.Equal(1, main.OffsetX);
    }

    [Fact]
    public void TemplatesMayInheritTemplatesAndLaterNamesWinOverEarlierOnes()
    {
        var project = Import("""
            <Frame name="Base" virtual="true"><Size x="100" y="100"/><Frames><Frame name="$parentBase"><Size x="1" y="1"/></Frame></Frames></Frame>
            <Frame name="Mid" virtual="true" inherits="Base"><Size x="200" y="200"/></Frame>
            <Frame name="Other" virtual="true"><Size x="300" y="300"/></Frame>
            <Frame name="A" parent="UIParent" inherits="Mid"/>
            <Frame name="B" parent="UIParent" inherits="Mid, Other"/>
            """).Project!;

        Assert.Equal(200, project.Find("A")!.Width);
        Assert.Equal("A", project.Find("ABase")!.Parent);
        Assert.Equal(300, project.Find("B")!.Width);
    }

    [Fact]
    public void ATemplateFromTheResolverIsUsedWhenTheDocumentDoesNotDefineIt()
    {
        var external = XElement.Parse("<Frame xmlns=\"http://www.blizzard.com/wow/ui/\" name=\"ExternalTpl\" virtual=\"true\"><Size x=\"77\" y=\"88\"/></Frame>");
        var options = new FrameXmlImportOptions { TemplateResolver = name => name == "ExternalTpl" ? external : null };

        var project = Import("<Frame name=\"Main\" parent=\"UIParent\" inherits=\"ExternalTpl\"/>", options).Project!;

        Assert.Equal(77, project.Find("Main")!.Width);
        Assert.Equal(88, project.Find("Main")!.Height);
    }

    [Fact]
    public void ACycleBetweenTemplatesTerminates()
    {
        var project = Import("""
            <Frame name="A" virtual="true" inherits="B"><Size x="1" y="1"/></Frame>
            <Frame name="B" virtual="true" inherits="A"><Size x="2" y="2"/></Frame>
            <Frame name="Main" parent="UIParent" inherits="A"/>
            """).Project!;

        Assert.NotNull(project.Find("Main"));
    }

    [Fact]
    public void AnUnknownTemplateLeavesTheElementAsWrittenAndKeepsItsInheritsName()
    {
        var project = Import("<Frame name=\"Main\" parent=\"UIParent\" inherits=\"NoSuchTemplate\"><Size x=\"5\" y=\"5\"/></Frame>").Project!;

        Assert.Equal("NoSuchTemplate", project.Find("Main")!.Inherits);
        Assert.Equal(5, project.Find("Main")!.Width);
    }

    [Fact]
    public void ATemplateUsedTwiceGivesBothInstancesTheirOwnChildren()
    {
        var project = Import("""
            <Frame name="Tpl" virtual="true"><Size x="10" y="10"/><Frames><Button name="$parentGo"><Size x="2" y="2"/></Button></Frames></Frame>
            <Frame name="One" parent="UIParent" inherits="Tpl"/>
            <Frame name="Two" parent="UIParent" inherits="Tpl"/>
            """).Project!;

        Assert.Equal("One", project.Find("OneGo")!.Parent);
        Assert.Equal("Two", project.Find("TwoGo")!.Parent);
    }

    private static XElement Expanded(string body)
    {
        var root = XElement.Parse(Header + body + "</Ui>");
        TemplateExpander.Expand(root, null);
        return root;
    }

    [Fact]
    public void AttributesKeyValuesAndScriptsMergeByNameWithTheInstanceWinning()
    {
        var root = Expanded("""
            <Button name="Base" virtual="true">
              <Attributes><Attribute name="atlasName" value="128-redbutton"/><Attribute name="desaturate" value="false"/></Attributes>
              <KeyValues><KeyValue key="kind" value="base"/><KeyValue key="size" value="2"/></KeyValues>
              <Scripts><OnLoad>base()</OnLoad><OnShow>baseShow()</OnShow></Scripts>
            </Button>
            <Button name="Gray" inherits="Base">
              <Attributes><Attribute name="desaturate" value="true"/></Attributes>
              <KeyValues><KeyValue key="kind" value="gray"/></KeyValues>
              <Scripts><OnShow>grayShow()</OnShow></Scripts>
            </Button>
            """);

        XNamespace ui = "http://www.blizzard.com/wow/ui/";
        var gray = root.Elements().Single(e => (string?)e.Attribute("name") == "Gray");
        var attributes = gray.Element(ui + "Attributes")!.Elements().ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Attribute("value")!);
        var keyValues = gray.Element(ui + "KeyValues")!.Elements().ToDictionary(e => (string)e.Attribute("key")!, e => (string)e.Attribute("value")!);
        var scripts = gray.Element(ui + "Scripts")!.Elements().ToDictionary(e => e.Name.LocalName, e => e.Value);

        Assert.Equal(new Dictionary<string, string> { ["atlasName"] = "128-redbutton", ["desaturate"] = "true" }, attributes);
        Assert.Equal(new Dictionary<string, string> { ["kind"] = "gray", ["size"] = "2" }, keyValues);
        Assert.Equal(new Dictionary<string, string> { ["OnLoad"] = "base()", ["OnShow"] = "grayShow()" }, scripts);
    }
}
