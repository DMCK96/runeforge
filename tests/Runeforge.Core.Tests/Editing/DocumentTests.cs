using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>History, undo and redo, coalescing, batches and thread safety of the document.</summary>
public class DocumentTests
{
    private sealed record Reject(string Reason) : ProjectCommand
    {
        public override string Description => "Reject";

        public override Project Apply(Project project) => throw new CommandRejectedException(Reason);
    }

    private static Document Doc() => new(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

    [Fact]
    public void StartsCleanAtVersionZero()
    {
        var doc = Doc();

        Assert.False(doc.CanUndo);
        Assert.False(doc.CanRedo);
        Assert.Null(doc.UndoDescription);
        Assert.Null(doc.RedoDescription);
        Assert.Equal(0, doc.Version);
    }

    [Fact]
    public void ExecuteAppliesTheChangeAndRecordsAnUndoStep()
    {
        var doc = Doc();
        var before = doc.Project;

        var result = doc.Execute("Nudge A", p => Fx.Offset(p, "A", 5));

        Assert.True(result.Ok);
        Assert.Equal("Nudge A", result.Description);
        Assert.Equal(["A"], result.Changes.Changed);
        Assert.Equal(5, doc.Project.Find("A")!.OffsetX);
        Assert.True(doc.CanUndo);
        Assert.Equal("Nudge A", doc.UndoDescription);
        Assert.Equal(1, doc.Version);
        Assert.NotEqual(before, doc.Project);
    }

    [Fact]
    public void UndoAndRedoRestoreTheExactProjects()
    {
        var doc = Doc();
        var before = doc.Project;
        doc.Execute("Nudge A", p => Fx.Offset(p, "A", 5));
        var after = doc.Project;

        Assert.True(doc.Undo());
        Assert.Equal(before, doc.Project);
        Assert.True(doc.CanRedo);
        Assert.Equal("Nudge A", doc.RedoDescription);
        Assert.False(doc.CanUndo);

        Assert.True(doc.Redo());
        Assert.Equal(after, doc.Project);
        Assert.Equal(3, doc.Version);
    }

    [Fact]
    public void UndoAndRedoDoNothingWhenThereIsNothingToDo()
    {
        var doc = Doc();

        Assert.False(doc.Undo());
        Assert.False(doc.Redo());
        Assert.Equal(0, doc.Version);
    }

    [Fact]
    public void ANewCommandClearsTheRedoStack()
    {
        var doc = Doc();
        doc.Execute("One", p => Fx.Offset(p, "A", 1));
        doc.Undo();

        doc.Execute("Two", p => Fx.Offset(p, "B", 1));

        Assert.False(doc.CanRedo);
    }

    [Fact]
    public void ARejectedCommandChangesNothing()
    {
        var doc = Doc();

        var result = doc.Execute(new Reject("not allowed"));

        Assert.False(result.Ok);
        Assert.Equal("not allowed", result.Error);
        Assert.Equal(0, doc.Version);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void AChangeThatReturnsTheSameProjectIsANoOp()
    {
        var doc = Doc();

        var result = doc.Execute("Nothing", p => p);

        Assert.True(result.Ok);
        Assert.True(result.Changes.IsEmpty);
        Assert.False(doc.CanUndo);
        Assert.Equal(0, doc.Version);
    }

    [Fact]
    public void AChangeThatReturnsAnEqualProjectIsANoOp()
    {
        var doc = Doc();

        var result = doc.Execute("Same again", p => p with { Name = p.Name });

        Assert.True(result.Ok);
        Assert.False(doc.CanUndo);
        Assert.Equal(0, doc.Version);
    }

    [Fact]
    public void AnUnexpectedExceptionPropagatesAndLeavesTheDocumentIntact()
    {
        var doc = Doc();
        doc.Execute("One", p => Fx.Offset(p, "A", 1));
        var project = doc.Project;
        var version = doc.Version;

        Assert.Throws<InvalidOperationException>(() =>
            doc.Execute("Boom", _ => throw new InvalidOperationException("bug")));

        Assert.Equal(project, doc.Project);
        Assert.Equal(version, doc.Version);
        Assert.Equal("One", doc.UndoDescription);
        Assert.True(doc.Execute("Still works", p => Fx.Offset(p, "A", 1)).Ok);
    }

    [Fact]
    public void ChangedIsRaisedForEveryKindOfChange()
    {
        var doc = Doc();
        var other = Fx.Proj(Fx.Frame("Z"));
        var events = new List<DocumentChangedEventArgs>();
        doc.Changed += (_, e) => events.Add(e);

        doc.Execute("Nudge", p => Fx.Offset(p, "A", 1));
        doc.Undo();
        doc.Redo();
        doc.Reset(other);

        Assert.Equal(
            [DocumentChangeKind.Executed, DocumentChangeKind.Undone, DocumentChangeKind.Redone, DocumentChangeKind.Reset],
            events.Select(e => e.Kind));
        Assert.Equal([1, 2, 3, 4], events.Select(e => e.Version));
        Assert.Equal(["A"], events[0].Changes.Changed);
        Assert.Equal(["A"], events[1].Changes.Changed);
        Assert.Equal(other, events[3].Project);
        Assert.Equal(["Z"], events[3].Changes.Added);
    }

    [Fact]
    public void ResetReplacesTheProjectAndClearsHistory()
    {
        var doc = Doc();
        doc.Execute("Nudge", p => Fx.Offset(p, "A", 1));
        doc.Undo();
        var other = Fx.Proj(Fx.Frame("Z"));

        doc.Reset(other);

        Assert.Equal(other, doc.Project);
        Assert.False(doc.CanUndo);
        Assert.False(doc.CanRedo);
    }

    [Fact]
    public void UndoStopsAtTheLoadedBoundary()
    {
        var doc = Doc();
        doc.Execute("Nudge", p => Fx.Offset(p, "A", 1));
        var other = Fx.Proj(Fx.Frame("Z"));
        doc.Reset(other);

        Assert.False(doc.Undo());
        Assert.Equal(other, doc.Project);
    }

    [Fact]
    public void ConsecutiveCommandsWithTheSameKeyBecomeOneUndoStep()
    {
        var doc = Doc();
        var start = doc.Project;

        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");
        doc.Execute("Move A", p => Fx.Offset(p, "A", 2), "move:A");
        doc.Execute("Move A", p => Fx.Offset(p, "A", 3), "move:A");

        Assert.Equal(6, doc.Project.Find("A")!.OffsetX);
        Assert.True(doc.Undo());
        Assert.Equal(start, doc.Project);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void DifferentKeysStaySeparateSteps()
    {
        var doc = Doc();

        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");
        doc.Execute("Move B", p => Fx.Offset(p, "B", 1), "move:B");

        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void AnotherCommandBetweenBreaksTheRun()
    {
        var doc = Doc();

        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");
        doc.Execute("Rename", p => p with { Name = "renamed" });
        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");

        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void ACoalescedStepKeepsTheFirstDescriptionAndStillRaisesChanged()
    {
        var doc = Doc();
        var raised = 0;
        doc.Changed += (_, _) => raised++;

        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");
        doc.Execute("Move A again", p => Fx.Offset(p, "A", 1), "move:A");

        Assert.Equal("Move A", doc.UndoDescription);
        Assert.Equal(2, raised);
    }

    [Fact]
    public void ABatchGroupsCommandsIntoOneUndoStep()
    {
        var doc = Doc();
        var start = doc.Project;

        using (doc.BeginBatch("Build panel"))
        {
            doc.Execute("One", p => Fx.Offset(p, "A", 1));
            doc.Execute("Two", p => Fx.Offset(p, "B", 1));
        }

        Assert.Equal("Build panel", doc.UndoDescription);
        Assert.True(doc.Undo());
        Assert.Equal(start, doc.Project);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void NestedBatchesOnlyCountTheOutermost()
    {
        var doc = Doc();

        using (doc.BeginBatch("Outer"))
        {
            using (doc.BeginBatch("Inner"))
            {
                doc.Execute("One", p => Fx.Offset(p, "A", 1));
            }

            doc.Execute("Two", p => Fx.Offset(p, "B", 1));
        }

        Assert.Equal("Outer", doc.UndoDescription);
        Assert.True(doc.Undo());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void AnEmptyBatchRecordsNothing()
    {
        var doc = Doc();

        using (doc.BeginBatch("Nothing"))
        {
        }

        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void UndoIsRefusedInsideABatch()
    {
        var doc = Doc();
        doc.Execute("Before", p => Fx.Offset(p, "A", 1));

        using (doc.BeginBatch("Work"))
        {
            Assert.False(doc.Undo());
        }
    }

    [Fact]
    public void ARejectionInsideABatchKeepsTheEarlierWork()
    {
        var doc = Doc();

        using (doc.BeginBatch("Work"))
        {
            doc.Execute("One", p => Fx.Offset(p, "A", 1));
            Assert.False(doc.Execute(new Reject("no")).Ok);
        }

        Assert.Equal(1, doc.Project.Find("A")!.OffsetX);
        Assert.True(doc.Undo());
        Assert.Equal(0, doc.Project.Find("A")!.OffsetX);
    }

    [Fact]
    public void HistoryIsCappedAtTwoHundredSteps()
    {
        var doc = Doc();

        for (var i = 0; i < 250; i++)
        {
            doc.Execute("Step", p => Fx.Offset(p, "A", 1));
        }

        var undone = 0;
        while (doc.Undo())
        {
            undone++;
        }

        Assert.Equal(Document.MaxHistory, undone);
        Assert.Equal(50, doc.Project.Find("A")!.OffsetX);
    }

    [Fact]
    public async Task HandlersMayReadTheDocumentWithoutDeadlock()
    {
        var doc = Doc();
        var observed = 0.0;
        doc.Changed += (_, _) =>
        {
            observed = doc.Project.Find("A")!.OffsetX;
            _ = doc.CanUndo;
            _ = doc.Version;
        };

        var work = Task.Run(() => doc.Execute("Nudge", p => Fx.Offset(p, "A", 7)));
        var finished = await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(5))) == work;

        Assert.True(finished);
        Assert.Equal(7, observed);
    }

    [Fact]
    public async Task ConcurrentExecutionsAllLandAndHistoryStaysConsistent()
    {
        var doc = Doc();

        var tasks = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                doc.Execute("Add", p => Fx.Offset(p, "A", 1));
            }
        })).ToArray();
        await Task.WhenAll(tasks);

        Assert.Equal(400, doc.Project.Find("A")!.OffsetX);
        Assert.Equal(400, doc.Version);

        var undone = 0;
        while (doc.Undo())
        {
            undone++;
        }

        Assert.Equal(Document.MaxHistory, undone);
        Assert.Equal(200, doc.Project.Find("A")!.OffsetX);
    }

    [Fact]
    public void AmendChangesTheProjectWithoutTouchingHistory()
    {
        var doc = Doc();
        doc.Execute("Nudge", p => Fx.Offset(p, "A", 1));
        doc.Undo();
        var raised = 0;
        doc.Changed += (_, _) => raised++;

        doc.Amend(p => p with { Editor = p.Editor with { Workspace = "inspect" } });

        Assert.Equal("inspect", doc.Project.Editor.Workspace);
        Assert.True(doc.CanRedo);
        Assert.False(doc.CanUndo);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void AmendWithNoChangeDoesNothing()
    {
        var doc = Doc();

        doc.Amend(p => p);

        Assert.Equal(0, doc.Version);
    }

    [Fact]
    public void ACoalescedRunThatEndsWhereItStartedLeavesNoUndoStep()
    {
        var doc = Doc();

        doc.Execute("Move A", p => Fx.Offset(p, "A", 5), "move:A");
        doc.Execute("Move A", p => Fx.Offset(p, "A", -5), "move:A");

        Assert.False(doc.CanUndo);
    }
}
