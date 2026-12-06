using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Creating, deleting and renaming frames keeps names, parents, anchors and editor metadata consistent.</summary>
public class CreateDeleteRenameTests
{
    private static Document Doc(Project project) => new(project);

    [Fact]
    public void CreateAddsAChildAnchoredToItsParentsCorner()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));

        var result = doc.Execute(new CreateFrame("Child", "Main", FrameKind.BUTTON, 80, 20));

        Assert.True(result.Ok);
        var child = doc.Project.Find("Child")!;
        Assert.Equal("Main", child.Parent);
        Assert.Equal(FrameKind.BUTTON, child.Kind);
        Assert.Equal(80, child.Width);
        Assert.Equal(20, child.Height);
        Assert.Equal(AnchorPoint.TOPLEFT, child.Point);
        Assert.Equal("Main", child.RelativeTo);
        Assert.Equal(AnchorPoint.TOPLEFT, child.RelativePoint);
        Assert.Equal(0, child.OffsetX);
        Assert.Equal(0, child.OffsetY);
        Assert.Equal(["Child"], result.Changes.Added);
        Assert.Equal(["Main", "Child"], Fx.Names(doc.Project));
    }

    [Fact]
    public void CreateAtTheRootHasNoParentAndNoAnchorTarget()
    {
        var doc = Doc(Fx.Proj());

        Assert.True(doc.Execute(new CreateFrame("Top", null)).Ok);

        var top = doc.Project.Find("Top")!;
        Assert.Null(top.Parent);
        Assert.Null(top.RelativeTo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1x")]
    [InlineData("a b")]
    public void CreateRefusesInvalidNames(string name)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));

        var result = doc.Execute(new CreateFrame(name, "Main"));

        Assert.False(result.Ok);
        Assert.Contains("name", result.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void CreateRefusesAnExistingName()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));

        var result = doc.Execute(new CreateFrame("Main", null));

        Assert.False(result.Ok);
        Assert.Contains("exists", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CreateRefusesAMissingParent()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));

        Assert.False(doc.Execute(new CreateFrame("Child", "Nope")).Ok);
    }

    [Theory]
    [InlineData(FrameKind.TEXTURE)]
    [InlineData(FrameKind.FONTSTRING)]
    public void CreateRefusesAParentThatCannotHoldFrames(FrameKind parentKind)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Leaf", kind: parentKind)));

        var result = doc.Execute(new CreateFrame("Child", "Leaf"));

        Assert.False(result.Ok);
        Assert.Contains("cannot hold", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CreateCanBeUndone()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));
        var before = doc.Project;
        doc.Execute(new CreateFrame("Child", "Main"));

        Assert.True(doc.Undo());

        Assert.Equal(before, doc.Project);
    }

    [Fact]
    public void DeleteRemovesTheWholeSubtree()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "A"),
            Fx.Frame("C", parent: "Main")));

        var result = doc.Execute(new DeleteFrame("A"));

        Assert.True(result.Ok);
        Assert.Equal(["Main", "C"], Fx.Names(doc.Project));
        Assert.Equal(["A", "B"], result.Changes.Removed);
    }

    [Fact]
    public void DeleteKeepingChildrenReparentsThemToTheDeletedFramesParent()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "A"),
            Fx.Frame("C", parent: "Main")));

        Assert.True(doc.Execute(new DeleteFrame("A", KeepChildren: true)).Ok);

        Assert.Equal(["Main", "B", "C"], Fx.Names(doc.Project));
        Assert.Equal("Main", doc.Project.Find("B")!.Parent);
        Assert.Equal("Main", AnchorGraph.Target(doc.Project.Find("B")!));
        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void DeleteRepairsAnchorsThatPointedAtRemovedFrames()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "Main", relativeTo: "A")));

        Assert.True(doc.Execute(new DeleteFrame("A")).Ok);

        Assert.Equal("Main", AnchorGraph.Target(doc.Project.Find("B")!));
        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void DeleteRepairsExtraAnchorsThatPointedAtRemovedFrames()
    {
        var x = Fx.Frame("X", parent: "Main") with
        {
            ExtraAnchors = [FrameAnchor.Create(AnchorPoint.RIGHT, "A", AnchorPoint.LEFT)],
        };
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main"), x));

        Assert.True(doc.Execute(new DeleteFrame("A")).Ok);

        Assert.NotEqual("A", doc.Project.Find("X")!.ExtraAnchors[0].RelativeTo);
        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void DeleteCleansEditorMetadata()
    {
        var project = Fx.Proj(Fx.Frame("A"), Fx.Frame("B")) with
        {
            Editor = new EditorMetadata
            {
                DesignObjects = [new DesignObjectMetadata { FrameName = "A" }, new DesignObjectMetadata { FrameName = "B" }],
                Groups = [new EditorGroup { Name = "g", Members = ["A", "B"] }],
                DesignOrder = ["A", "B"],
            },
        };
        var doc = Doc(project);

        Assert.True(doc.Execute(new DeleteFrame("A")).Ok);

        Assert.Equal(["B"], doc.Project.Editor.DesignObjects.Select(d => d.FrameName));
        Assert.Equal(["B"], doc.Project.Editor.Groups[0].Members);
        Assert.Equal(["B"], doc.Project.Editor.DesignOrder);
    }

    [Fact]
    public void DeleteRefusesALockedFrameAndALockedDescendant()
    {
        var project = Fx.Locked(
            Fx.Proj(Fx.Frame("A"), Fx.Frame("B", parent: "A")),
            "B");
        var doc = Doc(project);

        var result = doc.Execute(new DeleteFrame("A"));

        Assert.False(result.Ok);
        Assert.Contains("locked", result.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["A", "B"], Fx.Names(doc.Project));
    }

    [Fact]
    public void DeleteRefusesAMissingFrame()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        Assert.False(doc.Execute(new DeleteFrame("Nope")).Ok);
    }

    [Fact]
    public void RenameUpdatesEveryReferenceToTheFrame()
    {
        var b = Fx.Frame("B", parent: "A", relativeTo: "A") with
        {
            ExtraAnchors = [FrameAnchor.Create(AnchorPoint.RIGHT, "A", AnchorPoint.LEFT)],
        };
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main"), b));

        var result = doc.Execute(new RenameFrame("A", "Panel"));

        Assert.True(result.Ok);
        Assert.Null(doc.Project.Find("A"));
        Assert.Equal("Main", doc.Project.Find("Panel")!.Parent);
        var renamed = doc.Project.Find("B")!;
        Assert.Equal("Panel", renamed.Parent);
        Assert.Equal("Panel", renamed.RelativeTo);
        Assert.Equal("Panel", renamed.ExtraAnchors[0].RelativeTo);
        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void RenameUpdatesEditorMetadata()
    {
        var project = Fx.Proj(Fx.Frame("A"), Fx.Frame("B")) with
        {
            Editor = new EditorMetadata
            {
                DesignObjects = [new DesignObjectMetadata { FrameName = "A" }],
                Groups = [new EditorGroup { Name = "g", Members = ["A", "B"] }],
                DesignOrder = ["A", "B"],
            },
        };
        var doc = Doc(project);

        Assert.True(doc.Execute(new RenameFrame("A", "Panel")).Ok);

        Assert.Equal(["Panel"], doc.Project.Editor.DesignObjects.Select(d => d.FrameName));
        Assert.Equal(["Panel", "B"], doc.Project.Editor.Groups[0].Members);
        Assert.Equal(["Panel", "B"], doc.Project.Editor.DesignOrder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("9lives")]
    [InlineData("has space")]
    public void RenameRefusesInvalidNames(string newName)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        var result = doc.Execute(new RenameFrame("A", newName));

        Assert.False(result.Ok);
        Assert.NotNull(doc.Project.Find("A"));
    }

    [Fact]
    public void RenameRefusesAnExistingName()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

        var result = doc.Execute(new RenameFrame("A", "B"));

        Assert.False(result.Ok);
        Assert.Contains("exists", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RenameToTheSameNameIsANoOp()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        var result = doc.Execute(new RenameFrame("A", "A"));

        Assert.True(result.Ok);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void RenameRefusesALockedFrameAndAMissingFrame()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A")), "A"));

        Assert.False(doc.Execute(new RenameFrame("A", "B")).Ok);
        Assert.False(doc.Execute(new RenameFrame("Nope", "B")).Ok);
    }

    [Fact]
    public void RenameKeepsTheImportedSourceName()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A") with { SourceName = "OriginalName" }));

        Assert.True(doc.Execute(new RenameFrame("A", "Panel")).Ok);

        Assert.Equal("OriginalName", doc.Project.Find("Panel")!.SourceName);
    }

    [Fact]
    public void RenameKeepsTheFramesPositionInTheList()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B"), Fx.Frame("C")));

        Assert.True(doc.Execute(new RenameFrame("B", "Middle")).Ok);

        Assert.Equal(["A", "Middle", "C"], Fx.Names(doc.Project));
    }

    [Fact]
    public void RenameFollowsAHookThatWasNamedAfterTheFrame()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A") with { Hook = "A" }, Fx.Frame("B") with { Hook = "Other" }));

        Assert.True(doc.Execute(new RenameFrame("A", "Panel")).Ok);

        Assert.Equal("Panel", doc.Project.Find("Panel")!.Hook);
        Assert.Equal("Other", doc.Project.Find("B")!.Hook);
    }
}
