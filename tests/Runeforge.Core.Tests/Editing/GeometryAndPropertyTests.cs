using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Runeforge.Core.Serialization;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Anchors, size, visibility, texture and text edits, with their refusals.</summary>
public class GeometryAndPropertyTests
{
    private static Document Doc(Project project) => new(project);

    [Fact]
    public void SetAnchorWritesEveryAnchorField()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main"), Fx.Frame("B", parent: "Main")));

        var result = doc.Execute(new SetAnchor("B", AnchorPoint.CENTER, "A", AnchorPoint.BOTTOM, 3, -4));

        Assert.True(result.Ok);
        var b = doc.Project.Find("B")!;
        Assert.Equal(AnchorPoint.CENTER, b.Point);
        Assert.Equal("A", b.RelativeTo);
        Assert.Equal(AnchorPoint.BOTTOM, b.RelativePoint);
        Assert.Equal(3, b.OffsetX);
        Assert.Equal(-4, b.OffsetY);
    }

    [Fact]
    public void SetAnchorAcceptsANullTarget()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A", relativeTo: "B"), Fx.Frame("B")));

        Assert.True(doc.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, null, AnchorPoint.TOPLEFT, 0, 0)).Ok);

        Assert.Null(doc.Project.Find("A")!.RelativeTo);
    }

    [Fact]
    public void SetAnchorRefusesMissingTargetsSelfAndCycles()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B", relativeTo: "A")));

        Assert.False(doc.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, "Nope", AnchorPoint.TOPLEFT, 0, 0)).Ok);
        Assert.False(doc.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, "A", AnchorPoint.TOPLEFT, 0, 0)).Ok);
        var cycle = doc.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, "B", AnchorPoint.TOPLEFT, 0, 0));
        Assert.False(cycle.Ok);
        Assert.Contains("cycle", cycle.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void SetAnchorRefusesSetAllPointsLockedAndMissingFrames()
    {
        var setAll = Doc(Fx.Proj(Fx.Frame("A", setAllPoints: true)));
        var locked = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A")), "A"));

        var refused = setAll.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, null, AnchorPoint.TOPLEFT, 1, 1));
        Assert.False(refused.Ok);
        Assert.Contains("SetAllPoints", refused.Error!);
        Assert.False(locked.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, null, AnchorPoint.TOPLEFT, 1, 1)).Ok);
        Assert.False(setAll.Execute(new SetAnchor("Nope", AnchorPoint.TOPLEFT, null, AnchorPoint.TOPLEFT, 1, 1)).Ok);
    }

    [Fact]
    public void MoveByAddsToTheOffsets()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A", offsetX: 10, offsetY: -5)));

        Assert.True(doc.Execute(new MoveFrameBy("A", 2, 3)).Ok);

        Assert.Equal(12, doc.Project.Find("A")!.OffsetX);
        Assert.Equal(-2, doc.Project.Find("A")!.OffsetY);
    }

    [Fact]
    public void ConsecutiveMovesOfTheSameFrameAreOneUndoStep()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));
        var start = doc.Project;

        doc.Execute(new MoveFrameBy("A", 1, 0));
        doc.Execute(new MoveFrameBy("A", 1, 0));
        doc.Execute(new MoveFrameBy("A", 1, 0));

        Assert.True(doc.Undo());
        Assert.Equal(start, doc.Project);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void MovesOfDifferentFramesAreSeparateUndoSteps()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

        doc.Execute(new MoveFrameBy("A", 1, 0));
        doc.Execute(new MoveFrameBy("B", 1, 0));

        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void MoveRefusesSetAllPointsLockedMissingAndNonFiniteValues()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A", setAllPoints: true), Fx.Frame("B"), Fx.Frame("C")), "B"));

        Assert.False(doc.Execute(new MoveFrameBy("A", 1, 1)).Ok);
        Assert.False(doc.Execute(new MoveFrameBy("B", 1, 1)).Ok);
        Assert.False(doc.Execute(new MoveFrameBy("Nope", 1, 1)).Ok);
        Assert.False(doc.Execute(new MoveFrameBy("C", double.NaN, 1)).Ok);
        Assert.False(doc.Execute(new MoveFrameBy("C", 1, double.PositiveInfinity)).Ok);
    }

    [Fact]
    public void ResizeSetsTheSize()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        Assert.True(doc.Execute(new ResizeFrame("A", 320, 200)).Ok);

        Assert.Equal(320, doc.Project.Find("A")!.Width);
        Assert.Equal(200, doc.Project.Find("A")!.Height);
    }

    [Fact]
    public void ConsecutiveResizesOfTheSameFrameAreOneUndoStep()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));
        var start = doc.Project;

        doc.Execute(new ResizeFrame("A", 110, 100));
        doc.Execute(new ResizeFrame("A", 120, 100));

        Assert.True(doc.Undo());
        Assert.Equal(start, doc.Project);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, -1)]
    [InlineData(double.NaN, 10)]
    [InlineData(10, double.PositiveInfinity)]
    public void ResizeRefusesNonPositiveAndNonFiniteSizes(double width, double height)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        Assert.False(doc.Execute(new ResizeFrame("A", width, height)).Ok);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void ResizeRefusesSetAllPointsLockedAndMissingFrames()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A", setAllPoints: true), Fx.Frame("B")), "B"));

        Assert.False(doc.Execute(new ResizeFrame("A", 10, 10)).Ok);
        Assert.False(doc.Execute(new ResizeFrame("B", 10, 10)).Ok);
        Assert.False(doc.Execute(new ResizeFrame("Nope", 10, 10)).Ok);
    }

    [Fact]
    public void SetVisibleTogglesVisibility()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        Assert.True(doc.Execute(new SetVisible("A", false)).Ok);
        Assert.False(doc.Project.Find("A")!.Visible);
        Assert.True(doc.Execute(new SetVisible("A", true)).Ok);
        Assert.True(doc.Project.Find("A")!.Visible);
    }

    [Fact]
    public void SetVisibleRefusesLockedAndMissingFrames()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A")), "A"));

        Assert.False(doc.Execute(new SetVisible("A", false)).Ok);
        Assert.False(doc.Execute(new SetVisible("Nope", false)).Ok);
    }

    [Fact]
    public void SetTextureFileSetsTheFileAndKeepsOtherTextureSettings()
    {
        var color = new ColorRgba(1, 0, 0);
        var texture = Fx.Frame("T", kind: FrameKind.TEXTURE) with
        {
            Visual = new FrameVisual { Texture = new TextureVisual("old.blp", Color: color) },
        };
        var doc = Doc(Fx.Proj(texture));

        Assert.True(doc.Execute(new SetTextureFile("T", "Interface/Icons/new")).Ok);

        var visual = doc.Project.Find("T")!.Visual!.Texture!;
        Assert.Equal("Interface/Icons/new", visual.File);
        Assert.Equal(color, visual.Color);
    }

    [Fact]
    public void SetTextureFileCreatesTheVisualWhenThereIsNone()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("T", kind: FrameKind.TEXTURE)));

        Assert.True(doc.Execute(new SetTextureFile("T", "a.blp")).Ok);
        Assert.Equal("a.blp", doc.Project.Find("T")!.Visual!.Texture!.File);

        Assert.True(doc.Execute(new SetTextureFile("T", null)).Ok);
        Assert.Null(doc.Project.Find("T")!.Visual!.Texture!.File);
    }

    [Fact]
    public void SetTextureFileRefusesFramesThatAreNotTextures()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("F"), Fx.Frame("T", kind: FrameKind.TEXTURE)));
        var locked = Doc(Fx.Locked(Fx.Proj(Fx.Frame("T", kind: FrameKind.TEXTURE)), "T"));

        var refused = doc.Execute(new SetTextureFile("F", "a.blp"));
        Assert.False(refused.Ok);
        Assert.Contains("texture", refused.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(locked.Execute(new SetTextureFile("T", "a.blp")).Ok);
        Assert.False(doc.Execute(new SetTextureFile("Nope", "a.blp")).Ok);
    }

    [Fact]
    public void SetTextLiteralSetsTheTextAndKeepsJustification()
    {
        var label = Fx.Frame("L", kind: FrameKind.FONTSTRING) with
        {
            Visual = new FrameVisual { Text = new TextVisual("old", JustifyH: "LEFT") },
        };
        var doc = Doc(Fx.Proj(label));

        Assert.True(doc.Execute(new SetTextLiteral("L", "Hello")).Ok);

        var visual = doc.Project.Find("L")!.Visual!.Text!;
        Assert.Equal("Hello", visual.Text);
        Assert.Equal("LEFT", visual.JustifyH);
    }

    [Fact]
    public void SetTextLiteralWorksOnButtonsAndRefusesOtherKinds()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("B", kind: FrameKind.BUTTON), Fx.Frame("F")));

        Assert.True(doc.Execute(new SetTextLiteral("B", "Go")).Ok);
        Assert.Equal("Go", doc.Project.Find("B")!.Visual!.Text!.Text);

        var refused = doc.Execute(new SetTextLiteral("F", "Nope"));
        Assert.False(refused.Ok);
        Assert.Contains("text", refused.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EveryCommandCanBeUndoneToAByteIdenticalProject()
    {
        var project = Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("T", parent: "Main", kind: FrameKind.TEXTURE),
            Fx.Frame("L", parent: "Main", kind: FrameKind.FONTSTRING));
        var doc = Doc(project);
        var original = ProjectCodec.Serialize(doc.Project);

        doc.Execute(new MoveFrameBy("T", 4, 4));
        doc.Execute(new ResizeFrame("T", 50, 60));
        doc.Execute(new SetVisible("T", false));
        doc.Execute(new SetTextureFile("T", "a.blp"));
        doc.Execute(new SetTextLiteral("L", "Hi"));
        doc.Execute(new SetAnchor("L", AnchorPoint.CENTER, "T", AnchorPoint.CENTER, 1, 1));
        while (doc.Undo())
        {
        }

        Assert.Equal(original, ProjectCodec.Serialize(doc.Project));
    }

    [Fact]
    public void SetAnchorWithNoTargetRefusesACycleThroughTheParent()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("P", relativeTo: "F"), Fx.Frame("F", parent: "P", relativeTo: "Other"), Fx.Frame("Other")));

        var result = doc.Execute(new SetAnchor("F", AnchorPoint.TOPLEFT, null, AnchorPoint.TOPLEFT, 0, 0));

        Assert.False(result.Ok);
        Assert.Contains("cycle", result.Error!, StringComparison.OrdinalIgnoreCase);
    }
}
