using Runeforge.Core.Editing;
using Runeforge.Core.Geometry;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Moving frames in the hierarchy, changing draw order and copying subtrees.</summary>
public class ReparentReorderDuplicateTests
{
    private static Document Doc(Project project) => new(project);

    private static string[] Siblings(Project project, string? parent) =>
        FrameHierarchy.Children(project, parent).Select(f => f.Name).ToArray();

    [Fact]
    public void ReparentMovesTheFrameAndParksItAtTheNewParentsCorner()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main", relativeTo: "Main", offsetX: 40, offsetY: -20),
            Fx.Frame("B", parent: "Main")));

        var result = doc.Execute(new ReparentFrame("A", "B"));

        Assert.True(result.Ok);
        var a = doc.Project.Find("A")!;
        Assert.Equal("B", a.Parent);
        Assert.Equal("B", a.RelativeTo);
        Assert.Equal(AnchorPoint.TOPLEFT, a.Point);
        Assert.Equal(AnchorPoint.TOPLEFT, a.RelativePoint);
        Assert.Equal(0, a.OffsetX);
        Assert.Equal(0, a.OffsetY);
        Assert.Equal(["A"], Siblings(doc.Project, "B"));
    }

    [Fact]
    public void ReparentToTheRootClearsTheParentAndAnchorTarget()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main", relativeTo: "Main")));

        Assert.True(doc.Execute(new ReparentFrame("A", null)).Ok);

        Assert.Null(doc.Project.Find("A")!.Parent);
        Assert.Null(doc.Project.Find("A")!.RelativeTo);
    }

    [Fact]
    public void ReparentPutsTheFrameLastAmongItsNewSiblings()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "Main"),
            Fx.Frame("C", parent: "B")));

        Assert.True(doc.Execute(new ReparentFrame("A", "B")).Ok);

        Assert.Equal(["C", "A"], Siblings(doc.Project, "B"));
    }

    [Fact]
    public void ReparentKeepsTheFramesDescendantsAttachedToIt()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("A1", parent: "A"),
            Fx.Frame("B", parent: "Main")));

        Assert.True(doc.Execute(new ReparentFrame("A", "B")).Ok);

        Assert.Equal("A", doc.Project.Find("A1")!.Parent);
    }

    [Fact]
    public void ReparentRefusesCyclesAndSelf()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main")));

        Assert.False(doc.Execute(new ReparentFrame("Main", "A")).Ok);
        Assert.False(doc.Execute(new ReparentFrame("A", "A")).Ok);
        Assert.False(doc.CanUndo);
    }

    [Theory]
    [InlineData(FrameKind.TEXTURE)]
    [InlineData(FrameKind.FONTSTRING)]
    public void ReparentRefusesAParentThatCannotHoldFrames(FrameKind kind)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("Leaf", kind: kind)));

        var result = doc.Execute(new ReparentFrame("A", "Leaf"));

        Assert.False(result.Ok);
        Assert.Contains("cannot hold", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReparentRefusesLockedAndMissingFrames()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")), "A"));

        Assert.False(doc.Execute(new ReparentFrame("A", "B")).Ok);
        Assert.False(doc.Execute(new ReparentFrame("Nope", "B")).Ok);
        Assert.False(doc.Execute(new ReparentFrame("B", "Nope")).Ok);
    }

    [Fact]
    public void ReparentToTheCurrentParentIsANoOp()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main", offsetX: 9)));

        var result = doc.Execute(new ReparentFrame("A", "Main"));

        Assert.True(result.Ok);
        Assert.False(doc.CanUndo);
        Assert.Equal(9, doc.Project.Find("A")!.OffsetX);
    }

    [Fact]
    public void ReparentNeverLeavesAnAnchorCycleBehind()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "Main", relativeTo: "A")));

        Assert.True(doc.Execute(new ReparentFrame("A", "B")).Ok);

        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void ReorderMovesAFrameOnePlaceAmongItsSiblings()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", "Main"), Fx.Frame("B", "Main"), Fx.Frame("C", "Main")));

        Assert.True(doc.Execute(new ReorderFrame("A", ReorderMode.Forward)).Ok);
        Assert.Equal(["B", "A", "C"], Siblings(doc.Project, "Main"));

        Assert.True(doc.Execute(new ReorderFrame("C", ReorderMode.Backward)).Ok);
        Assert.Equal(["B", "C", "A"], Siblings(doc.Project, "Main"));
    }

    [Fact]
    public void ReorderCanSendToTheExtremes()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", "Main"), Fx.Frame("B", "Main"), Fx.Frame("C", "Main")));

        Assert.True(doc.Execute(new ReorderFrame("A", ReorderMode.ToFront)).Ok);
        Assert.Equal(["B", "C", "A"], Siblings(doc.Project, "Main"));

        Assert.True(doc.Execute(new ReorderFrame("C", ReorderMode.ToBack)).Ok);
        Assert.Equal(["C", "B", "A"], Siblings(doc.Project, "Main"));
    }

    [Fact]
    public void ReorderOnlyChangesTheOrderOfSiblingsNotTheirDescendants()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("X", parent: "A"), Fx.Frame("B")));

        Assert.True(doc.Execute(new ReorderFrame("A", ReorderMode.Forward)).Ok);

        Assert.Equal(["B", "A"], Siblings(doc.Project, null));
        Assert.Equal("A", doc.Project.Find("X")!.Parent);
    }

    [Fact]
    public void ReorderRefusesAtTheBoundaries()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

        var front = doc.Execute(new ReorderFrame("B", ReorderMode.Forward));
        var back = doc.Execute(new ReorderFrame("A", ReorderMode.Backward));

        Assert.False(front.Ok);
        Assert.Contains("front", front.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(back.Ok);
        Assert.Contains("back", back.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void ReorderRefusesLockedAndMissingFrames()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")), "A"));

        Assert.False(doc.Execute(new ReorderFrame("A", ReorderMode.Forward)).Ok);
        Assert.False(doc.Execute(new ReorderFrame("Nope", ReorderMode.Forward)).Ok);
    }

    [Fact]
    public void DuplicateCopiesTheSubtreeWithUniqueNames()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("A1", parent: "A", relativeTo: "A", offsetX: 5)));

        var result = doc.Execute(new DuplicateFrame("A"));

        Assert.True(result.Ok);
        Assert.Equal(["Main", "A", "A1", "A_copy", "A1_copy"], Fx.Names(doc.Project));
        var root = doc.Project.Find("A_copy")!;
        var child = doc.Project.Find("A1_copy")!;
        Assert.Equal("Main", root.Parent);
        Assert.Equal("A_copy", child.Parent);
        Assert.Equal("A_copy", child.RelativeTo);
        Assert.Equal(5, child.OffsetX);
    }

    [Fact]
    public void DuplicateUsesAnExplicitNameForTheRootOnly()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("A1", parent: "A")));

        Assert.True(doc.Execute(new DuplicateFrame("A", "Panel")).Ok);

        Assert.Equal(["A", "A1", "Panel", "A1_copy"], Fx.Names(doc.Project));
        Assert.Equal("Panel", doc.Project.Find("A1_copy")!.Parent);
    }

    [Fact]
    public void DuplicatingTwiceKeepsNamesUnique()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        doc.Execute(new DuplicateFrame("A"));
        doc.Execute(new DuplicateFrame("A"));

        Assert.Equal(["A", "A_copy", "A_copy2"], Fx.Names(doc.Project));
    }

    [Fact]
    public void DuplicateCopiesDesignObjectMetadataButNotLocksOrImportIdentity()
    {
        var project = Fx.Proj(Fx.Frame("A") with { SourceName = "Orig" }) with
        {
            Editor = new EditorMetadata
            {
                LockedElements = ["A"],
                DesignObjects = [new DesignObjectMetadata { FrameName = "A", DisplayName = "Pretty" }],
            },
        };
        var doc = Doc(project);

        Assert.True(doc.Execute(new DuplicateFrame("A")).Ok);

        Assert.Null(doc.Project.Find("A_copy")!.SourceName);
        Assert.False(doc.Project.Editor.IsLocked("A_copy"));
        Assert.Equal("Pretty", doc.Project.Editor.DesignObjectFor("A_copy")!.DisplayName);
    }

    [Fact]
    public void DuplicateRefusesBadNamesAndMissingFrames()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

        Assert.False(doc.Execute(new DuplicateFrame("Nope")).Ok);
        Assert.False(doc.Execute(new DuplicateFrame("A", "bad name")).Ok);
        Assert.False(doc.Execute(new DuplicateFrame("A", "B")).Ok);
    }
}
