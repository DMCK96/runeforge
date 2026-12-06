using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Runeforge.Core.Serialization;
using Xunit;

namespace Runeforge.Core.Tests.Lua;

/// <summary>
/// Acceptance: a panel imported from a game client's files exports to Lua that builds the same frame tree.
/// The project file is produced by <c>Runeforge --import-game-ui</c>; set <c>RUNEFORGE_ACCEPTANCE_PROJECT</c> to it.
/// Without it the test checks a small retail-style fixture instead.
/// </summary>
public class ImportedPanelAcceptanceTests
{
    private const string Fixture = """
        <Ui xmlns="http://www.blizzard.com/wow/ui/">
          <Frame name="WardrobeFrame" parent="UIParent" hidden="true" inherits="NoSuchTemplate">
            <Size x="1140" y="606"/>
            <Anchors><Anchor point="BOTTOM"/></Anchors>
            <Layers><Layer level="BACKGROUND">
              <Texture file="Interface\FrameGeneral\UI-Background-Rock2">
                <Anchors><Anchor point="TOPLEFT" x="2" y="-2"/><Anchor point="BOTTOMRIGHT" x="-2" y="2"/></Anchors>
              </Texture>
            </Layer></Layers>
            <Frames>
              <DressUpModel name="$parentPlayerModel" parentKey="PlayerModel">
                <Size x="380" y="538"/>
                <Anchors><Anchor point="TOPLEFT" x="4" y="-60"/></Anchors>
                <Frames>
                  <Button name="$parentApplyButton" parentKey="ApplyButton" text="APPLY">
                    <Size x="120" y="32"/>
                    <Anchors><Anchor point="TOP" x="-64" y="-14"/></Anchors>
                  </Button>
                </Frames>
              </DressUpModel>
              <Button name="$parentDisable" text="DISABLE">
                <Size x="130" y="26"/>
                <Anchors><Anchor point="BOTTOMRIGHT" relativeTo="$parentPlayerModel" relativePoint="TOP" x="-4" y="2"/></Anchors>
              </Button>
            </Frames>
          </Frame>
        </Ui>
        """;

    private static Project Load()
    {
        var path = Environment.GetEnvironmentVariable("RUNEFORGE_ACCEPTANCE_PROJECT");
        if (path is { Length: > 0 } && File.Exists(path))
        {
            var parsed = ProjectCodec.Parse(File.ReadAllText(path));
            Assert.True(parsed.Ok, parsed.ErrorText);
            return parsed.Project!;
        }

        var result = Runeforge.Core.Import.FrameXmlImporter.Import(Fixture, "WardrobeFrame.xml");
        Assert.NotNull(result.Project);
        return result.Project!;
    }

    [Fact]
    public void TheExportedLuaBuildsTheImportedFrameTree()
    {
        var project = Load();
        var package = LuaAddonExporter.Build(project);
        var mock = new WowMock();
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        mock.Load("Hooks.lua", package.Files["Hooks.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);

        var skipped = package.Diagnostics.Where(d => d.Code == "REGION_WITHOUT_OWNER").Select(d => d.FrameName).ToHashSet();
        var expected = project.Frames.Where(f => !f.Placeholder && !skipped.Contains(f.Name)).ToArray();
        Assert.Equal(expected.Length, mock.Lines.Length);

        foreach (var frame in expected.Where(f => !f.Anonymous))
        {
            var line = Assert.Single(mock.Lines, l => l.Split(' ')[1] == frame.Name);
            if (frame.Parent is { } parent && !project.Find(parent)!.Placeholder)
                Assert.Contains($"parent={parent}", line);
            var points = line.Split(' ').Count(part => part.StartsWith("pt=", StringComparison.Ordinal));
            if (!frame.SetAllPoints)
                Assert.Equal(frame.AllAnchors.Count, points);
        }
    }

    [Fact]
    public void FixtureKeepsOffsetsWidgetTypesAndLayers()
    {
        var project = Runeforge.Core.Import.FrameXmlImporter.Import(Fixture, "WardrobeFrame.xml").Project!;
        var package = LuaAddonExporter.Build(project);
        var mock = new WowMock();
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);

        Assert.Contains(mock.Lines, l => l.StartsWith("DressUpModel WardrobeFramePlayerModel ", StringComparison.Ordinal)
            && l.Contains("pt=TOPLEFT>WardrobeFrame:TOPLEFT:4:-60"));
        Assert.Contains(mock.Lines, l => l.StartsWith("Button WardrobeFramePlayerModelApplyButton ", StringComparison.Ordinal)
            && l.Contains("pt=TOP>WardrobeFramePlayerModel:TOP:-64:-14") && l.Contains("text=APPLY"));
        Assert.Contains(mock.Lines, l => l.StartsWith("Texture ", StringComparison.Ordinal) && l.Contains("layer=BACKGROUND"));
        Assert.Contains(mock.Lines, l => l.StartsWith("Frame WardrobeFrame ", StringComparison.Ordinal) && l.EndsWith("hidden", StringComparison.Ordinal));
    }
}
