using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Name rules, anchor dependency checks and anchor repair.</summary>
public class NamesAndAnchorsTests
{
    [Theory]
    [InlineData("A", true)]
    [InlineData("_x1", true)]
    [InlineData("Main_Panel2", true)]
    [InlineData("", false)]
    [InlineData("1A", false)]
    [InlineData("A B", false)]
    [InlineData("A-B", false)]
    [InlineData("A$parent", false)]
    public void ValidatesIdentifiers(string name, bool expected)
    {
        Assert.Equal(expected, FrameNames.IsValid(name));
    }

    [Fact]
    public void NullIsNotAValidName()
    {
        Assert.False(FrameNames.IsValid(null));
    }

    [Fact]
    public void UniqueReturnsTheBaseNameWhenItIsFree()
    {
        Assert.Equal("Panel", FrameNames.Unique(Fx.Proj(Fx.Frame("Other")), "Panel"));
    }

    [Fact]
    public void UniqueAppendsACounterStartingAtTwo()
    {
        var project = Fx.Proj(Fx.Frame("Panel"));
        Assert.Equal("Panel2", FrameNames.Unique(project, "Panel"));

        var crowded = Fx.Proj(Fx.Frame("Panel"), Fx.Frame("Panel2"));
        Assert.Equal("Panel3", FrameNames.Unique(crowded, "Panel"));
    }

    [Fact]
    public void TheAnchorTargetIsRelativeToOtherwiseTheParent()
    {
        Assert.Equal("R", AnchorGraph.Target(Fx.Frame("A", parent: "P", relativeTo: "R")));
        Assert.Equal("P", AnchorGraph.Target(Fx.Frame("A", parent: "P")));
        Assert.Null(AnchorGraph.Target(Fx.Frame("A")));
    }

    [Fact]
    public void WouldCycleFollowsTheTargetChain()
    {
        var project = Fx.Proj(
            Fx.Frame("A"),
            Fx.Frame("B", relativeTo: "A"),
            Fx.Frame("C", relativeTo: "B"));

        Assert.True(AnchorGraph.WouldCycle(project, "A", "C"));
        Assert.True(AnchorGraph.WouldCycle(project, "A", "B"));
        Assert.True(AnchorGraph.WouldCycle(project, "A", "A"));
        Assert.False(AnchorGraph.WouldCycle(project, "C", "A"));
        Assert.False(AnchorGraph.WouldCycle(project, "A", null));
        Assert.False(AnchorGraph.WouldCycle(project, "A", "Missing"));
    }

    [Fact]
    public void AFrameDependsOnItsParentWhenItHasNoExplicitTarget()
    {
        var project = Fx.Proj(Fx.Frame("P"), Fx.Frame("K", parent: "P"));

        Assert.True(AnchorGraph.WouldCycle(project, "P", "K"));
    }

    [Fact]
    public void RepairPointsADanglingAnchorAtTheParent()
    {
        var project = Fx.Proj(Fx.Frame("A"), Fx.Frame("B", parent: "A", relativeTo: "Gone"));

        var fixedProject = AnchorRepair.Fix(project);

        Assert.Equal("A", fixedProject.Find("B")!.RelativeTo);
        Assert.True(Fx.Resolves(fixedProject));
    }

    [Fact]
    public void RepairClearsADanglingAnchorOnARootFrame()
    {
        var fixedProject = AnchorRepair.Fix(Fx.Proj(Fx.Frame("A", relativeTo: "Gone")));

        Assert.Null(fixedProject.Find("A")!.RelativeTo);
    }

    [Fact]
    public void RepairBreaksAnAnchorCycle()
    {
        var project = Fx.Proj(Fx.Frame("A", relativeTo: "B"), Fx.Frame("B", relativeTo: "A"));

        Assert.True(Fx.Resolves(AnchorRepair.Fix(project)));
    }

    [Fact]
    public void RepairFixesExtraAnchorsThatPointAtMissingFrames()
    {
        var frame = Fx.Frame("A") with
        {
            ExtraAnchors = [FrameAnchor.Create(AnchorPoint.RIGHT, "Gone", AnchorPoint.LEFT)],
        };

        var fixedProject = AnchorRepair.Fix(Fx.Proj(frame));

        Assert.Null(fixedProject.Find("A")!.ExtraAnchors[0].RelativeTo);
    }

    [Fact]
    public void RepairReturnsTheSameInstanceWhenNothingIsWrong()
    {
        var project = Fx.Proj(Fx.Frame("A"), Fx.Frame("B", parent: "A"));

        Assert.Same(project, AnchorRepair.Fix(project));
    }
}
