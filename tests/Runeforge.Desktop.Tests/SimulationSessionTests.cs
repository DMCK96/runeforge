using Runeforge.Core.Models;
using Runeforge.Desktop.Assets;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>Running a panel and carrying the user's edits across a re-run.</summary>
public sealed class SimulationSessionTests : IDisposable
{
    private readonly string _client = Path.Combine(Path.GetTempPath(), $"runeforge-sim-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_client))
            Directory.Delete(_client, recursive: true);
    }

    private static FrameDef Frame(string name, double x = 0, double width = 100, bool visible = true) =>
        new() { Name = name, Width = width, Height = 50, OffsetX = x, Visible = visible };

    private static Project Proj(params FrameDef[] frames) => new() { Name = "p", Frames = frames };

    [Fact]
    public void EditsMadeSinceTheLastRunSurviveAReRunAndOtherFramesFollowTheNewRun()
    {
        var baseline = Proj(Frame("A", 0), Frame("B", 0));
        var edited = Proj(Frame("A", 40), Frame("B", 0));
        var fresh = Proj(Frame("A", 5, width: 120), Frame("B", 9));

        var result = SimulationSession.ReapplyEdits(baseline, edited, fresh);

        Assert.Equal(40, result.Find("A")!.OffsetX);
        Assert.Equal(120, result.Find("A")!.Width);
        Assert.Equal(9, result.Find("B")!.OffsetX);
    }

    [Fact]
    public void FramesTheUserAddedAreKeptAndFramesTheUserDeletedStayDeleted()
    {
        var baseline = Proj(Frame("A"), Frame("B"));
        var edited = Proj(Frame("A"), Frame("Mine"));
        var fresh = Proj(Frame("A"), Frame("B"), Frame("New"));

        var result = SimulationSession.ReapplyEdits(baseline, edited, fresh);

        Assert.Equal(["A", "New", "Mine"], result.Frames.Select(f => f.Name));
    }

    [Fact]
    public void AVisibilityChangeIsAnEditToo()
    {
        var baseline = Proj(Frame("A"));
        var edited = Proj(Frame("A", visible: false));

        var result = SimulationSession.ReapplyEdits(baseline, edited, Proj(Frame("A")));

        Assert.False(result.Find("A")!.Visible);
    }

    [Fact]
    public void RunningAPanelBuildsItsFramesFromTheClientsFiles()
    {
        var folder = Path.Combine(_client, "Interface", "AddOns", "Demo");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Path.Combine(_client, "Interface", "FrameXML"));
        File.WriteAllText(Path.Combine(folder, "Panel.xml"), """
            <Ui xmlns="http://www.blizzard.com/wow/ui/">
              <Script file="Panel.lua"/>
              <Frame name="DemoPanel" parent="UIParent"><Size x="200" y="100"/>
                <Scripts><OnLoad>self:SetSize(300, 150)</OnLoad></Scripts>
                <Layers><Layer level="OVERLAY"><FontString name="$parentTitle" inherits="GameFontNormal"/></Layer></Layers>
              </Frame>
            </Ui>
            """);
        File.WriteAllText(Path.Combine(folder, "Panel.lua"), "function FillTitle() DemoPanelTitle:SetText(UnitName('player')) end");
        var entries = GameUiCatalog.Scan(_client, null, [".xml", ".lua", ".toc"]);
        var target = entries.Single(e => e.Path.EndsWith("Panel.xml", StringComparison.OrdinalIgnoreCase));
        var session = new SimulationSession(entries, target) { Events = [] };
        session.Data.Root["player"]!["name"] = "Zed";

        var ok = session.Run();

        Assert.True(ok, string.Join("; ", session.Errors));
        var panel = session.Panel!;
        Assert.Equal(300, panel.Find("DemoPanel")!.Width);
        Assert.NotNull(panel.Find("DemoPanelTitle"));
        Assert.True(panel.Find("DemoPanel")!.Visible);
    }
}
