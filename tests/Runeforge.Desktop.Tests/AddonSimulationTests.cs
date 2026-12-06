using Runeforge.Core.Models;
using Runeforge.Desktop.Assets;
using Runeforge.Sim;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>A local addon run once per tab and merged into one project with a design state per tab.</summary>
public sealed class AddonSimulationTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("runeforge-addon-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private void Write(string name, string text) => File.WriteAllText(Path.Combine(_folder, name), text);

    private void TabbedPanel()
    {
        Write("Demo.toc", "## Interface: 30300\nDemo.lua\n");
        Write("Demo.lua", """
            local f = CreateFrame("Frame", "DemoFrame", UIParent)
            f:SetSize(300, 200) f:SetPoint("CENTER")
            f.A = CreateFrame("Frame", "DemoFrameA", f) f.A:SetAllPoints()
            f.B = CreateFrame("Frame", "DemoFrameB", f) f.B:SetAllPoints()
            f.Count = f:CreateFontString("DemoFrameCount", "OVERLAY")
            f.Count:SetPoint("TOP")
            f:Hide()
            SLASH_DEMO1 = "/demo"
            SlashCmdList = SlashCmdList or {}
            SlashCmdList["DEMO"] = function(tab)
              f:Show() f.A:SetShown(tab ~= "b") f.B:SetShown(tab == "b")
            end
            f:RegisterEvent("CHAT_MSG_ADDON")
            f:SetScript("OnEvent", function(_, _, prefix, message) if prefix == "DEMO" then f.Count:SetText(message) end end)
            """);
    }

    private static readonly AddonTab[] Tabs = [new("a", "Tab A", ["/demo a"]), new("b", "Tab B", ["/demo b"])];

    [Fact]
    public void EachTabIsADesignStateShowingOnlyItsContent()
    {
        TabbedPanel();
        var data = MockData.FromJson("""{"player":{"name":"P"},"addonMessages":[{"prefix":"DEMO","message":"7 items"}]}""");

        var project = AddonSimulation.Run(_folder, "Demo.toc", data, Tabs, null, out var errors);

        Assert.Empty(errors);
        Assert.Equal(["a", "b"], project.Editor.DesignStates.Select(s => s.Id));
        Assert.Equal(["a"], project.Editor.DesignObjectFor("DemoFrameA")!.StateIds);
        Assert.Equal(["b"], project.Editor.DesignObjectFor("DemoFrameB")!.StateIds);
        Assert.True(project.Find("DemoFrame")!.Visible);
        Assert.Equal("7 items", project.Find("DemoFrameCount")!.Visual!.Text!.Text);
    }

    [Fact]
    public void FramesShownInEveryTabHaveNoStateRestriction()
    {
        TabbedPanel();

        var project = AddonSimulation.Run(_folder, "Demo.toc", MockData.FromJson("""{"player":{"name":"P"}}"""), Tabs, null, out _);

        Assert.True(project.Editor.DesignObjectFor("DemoFrame") is null or { StateIds.Count: 0 });
    }

    [Fact]
    public void EmptyAnonymousTopLevelFramesLikeEventListenersAreNotPartOfTheLayout()
    {
        TabbedPanel();
        File.AppendAllText(Path.Combine(_folder, "Demo.lua"), """

            local listener = CreateFrame("Frame")
            listener:RegisterEvent("PLAYER_LOGIN")
            """);

        var project = AddonSimulation.Run(_folder, "Demo.toc", MockData.FromJson("""{"player":{"name":"P"}}"""), Tabs, null, out _);

        Assert.DoesNotContain(project.Frames, f => f.Parent is null && f.Anonymous);
        Assert.NotNull(project.Find("DemoFrame"));
    }

    [Fact]
    public void AMissingTocIsAnErrorNotACrash()
    {
        var project = AddonSimulation.Run(_folder, "Nope.toc", new MockData(), Tabs, null, out var errors);

        Assert.Empty(project.Frames);
        Assert.Contains(errors, e => e.Contains("Nope.toc"));
    }

    [Fact]
    public void TabsComeFromTheMockDataOrOneMainTab()
    {
        var withTabs = MockData.FromJson("""{"tabs":[{"id":"w","name":"Workbench","startup":["/coaworkbench"]},{"id":"d","name":"Dissolve"}]}""");

        var tabs = AddonTabs.FromData(withTabs);
        var fallback = AddonTabs.FromData(new MockData());

        Assert.Equal([new AddonTab("w", "Workbench", ["/coaworkbench"]), new AddonTab("d", "Dissolve", [])], tabs, new TabComparer());
        Assert.Equal("main", Assert.Single(fallback).Id);
    }

    private sealed class TabComparer : IEqualityComparer<AddonTab>
    {
        public bool Equals(AddonTab? x, AddonTab? y) => x!.Id == y!.Id && x.Name == y.Name && x.Startup.SequenceEqual(y.Startup);

        public int GetHashCode(AddonTab obj) => obj.Id.GetHashCode();
    }
}
