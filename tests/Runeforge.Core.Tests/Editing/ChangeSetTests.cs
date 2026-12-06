using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>What changed between two projects, by frame name.</summary>
public class ChangeSetTests
{
    [Fact]
    public void IdenticalProjectsHaveAnEmptyChangeSet()
    {
        var project = Fx.Proj(Fx.Frame("A"));

        Assert.True(ChangeSet.Between(project, project).IsEmpty);
        Assert.True(ChangeSet.Empty.IsEmpty);
    }

    [Fact]
    public void AddedAndRemovedFramesAreReportedByName()
    {
        var before = Fx.Proj(Fx.Frame("A"), Fx.Frame("B"));
        var after = Fx.Proj(Fx.Frame("B"), Fx.Frame("C"));

        var changes = ChangeSet.Between(before, after);

        Assert.Equal(["C"], changes.Added);
        Assert.Equal(["A"], changes.Removed);
        Assert.Empty(changes.Changed);
        Assert.False(changes.IsEmpty);
    }

    [Fact]
    public void ChangedFramesAreReported()
    {
        var before = Fx.Proj(Fx.Frame("A"), Fx.Frame("B"));
        var after = before with { Frames = [before.Frames[0] with { OffsetX = 5 }, before.Frames[1]] };

        var changes = ChangeSet.Between(before, after);

        Assert.Equal(["A"], changes.Changed);
        Assert.Empty(changes.Added);
        Assert.Empty(changes.Removed);
        Assert.False(changes.OrderChanged);
    }

    [Fact]
    public void ReorderingReportsOrderChangedAndNothingElse()
    {
        var before = Fx.Proj(Fx.Frame("A"), Fx.Frame("B"), Fx.Frame("C"));
        var after = before with { Frames = [before.Frames[2], before.Frames[0], before.Frames[1]] };

        var changes = ChangeSet.Between(before, after);

        Assert.True(changes.OrderChanged);
        Assert.Empty(changes.Changed);
        Assert.Empty(changes.Added);
        Assert.Empty(changes.Removed);
    }

    [Fact]
    public void EditorMetadataChangesAreReported()
    {
        var before = Fx.Proj(Fx.Frame("A"));
        var after = before with { Editor = before.Editor with { Workspace = "other" } };

        var changes = ChangeSet.Between(before, after);

        Assert.True(changes.MetadataChanged);
        Assert.Empty(changes.Changed);
    }

    [Fact]
    public void ProjectNameAndScreenChangesCountAsMetadata()
    {
        var before = Fx.Proj(Fx.Frame("A"));

        Assert.True(ChangeSet.Between(before, before with { Name = "other" }).MetadataChanged);
        Assert.True(ChangeSet.Between(before, before with { Screen = new Screen(800, 600) }).MetadataChanged);
    }
}
