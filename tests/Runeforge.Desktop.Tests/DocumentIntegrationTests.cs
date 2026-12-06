using Runeforge.Core;
using Runeforge.Core.Models;
using Runeforge.Desktop.Assets;
using Runeforge.Desktop.Templates;
using Runeforge.Desktop.ViewModels;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>Every edit the editor makes goes through the document, so it can be undone and redone.</summary>
public sealed class DocumentIntegrationTests
{
    private static MainWindowViewModel ViewModel(params FrameDef[] frames)
    {
        var vm = new MainWindowViewModel(
            Path.Combine(Path.GetTempPath(), $"runeforge-document-{Guid.NewGuid():N}.json"),
            stockTemplates: new PassThroughStockTemplates());
        vm.Load(ProjectFactory.Create("document", frames, new Screen(1024, 768)), null, "Loaded.");
        return vm;
    }

    private static FrameDef Frame(string name, double offsetX = 0, double offsetY = 0) => new()
    {
        Name = name,
        Width = 100,
        Height = 50,
        OffsetX = offsetX,
        OffsetY = offsetY,
    };

    [Fact]
    public void ALoadedProjectStartsWithNothingToUndo()
    {
        var vm = ViewModel(Frame("A"), Frame("B"));

        Assert.False(vm.CanUndo);
        Assert.False(vm.CanRedo);
        Assert.False(vm.UndoCommand.CanExecute(null));
    }

    [Fact]
    public void AddingAFrameCanBeUndoneAndRedone()
    {
        var vm = ViewModel(Frame("A"));
        var before = vm.Project;

        vm.AddFrame();
        var after = vm.Project;

        Assert.NotEqual(before, after);
        Assert.True(vm.CanUndo);
        Assert.True(vm.UndoCommand.CanExecute(null));

        vm.Undo();
        Assert.Equal(before, vm.Project);
        Assert.True(vm.CanRedo);

        vm.Redo();
        Assert.Equal(after, vm.Project);
    }

    [Fact]
    public void DeletingAFrameCanBeUndone()
    {
        var vm = ViewModel(Frame("A"), Frame("B"));
        var before = vm.Project;
        vm.OnCanvasSelectionRequested("B");

        vm.DeleteFrame();
        Assert.Null(vm.Project.Find("B"));

        vm.Undo();
        Assert.Equal(before, vm.Project);
        Assert.NotNull(vm.Project.Find("B"));
    }

    [Fact]
    public void ADragIsOneUndoStep()
    {
        var vm = ViewModel(Frame("A", offsetX: 10, offsetY: -10));
        var before = vm.Project;

        vm.DragFrame("A", 5, 0);
        vm.DragFrame("A", 5, 0);
        vm.DragFrame("A", 5, 0);
        vm.EndDrag();

        Assert.Equal(25, vm.Project.Find("A")!.OffsetX);
        vm.Undo();
        Assert.Equal(before, vm.Project);
        Assert.False(vm.CanUndo);
    }

    [Fact]
    public void TwoSeparateDragsAreTwoUndoSteps()
    {
        var vm = ViewModel(Frame("A"));

        vm.DragFrame("A", 5, 0);
        vm.EndDrag();
        vm.DragFrame("A", 5, 0);
        vm.EndDrag();

        vm.Undo();
        Assert.Equal(5, vm.Project.Find("A")!.OffsetX);
        Assert.True(vm.CanUndo);
    }

    [Fact]
    public void UndoCannotCrossALoad()
    {
        var vm = ViewModel(Frame("A"));
        vm.AddFrame();

        vm.Load(ProjectFactory.Create("other", [Frame("Z")], new Screen(1024, 768)), null, "Loaded.");

        Assert.False(vm.CanUndo);
        vm.Undo();
        Assert.NotNull(vm.Project.Find("Z"));
    }

    [Fact]
    public void UndoClearsASelectionThatNoLongerExists()
    {
        var vm = ViewModel(Frame("A"));
        vm.AddFrame();
        var added = vm.SelectedName;
        Assert.NotNull(added);

        vm.Undo();

        Assert.NotEqual(added, vm.SelectedName);
        Assert.DoesNotContain(added!, vm.SelectedNames);
    }

    [Fact]
    public void UndoAndRedoMarkTheProjectDirtyAndRefreshTheLayout()
    {
        var vm = ViewModel(Frame("A"));
        vm.AddFrame();
        vm.IsDirty = false;

        vm.Undo();

        Assert.True(vm.IsDirty);
        Assert.Equal(vm.Project.Frames.Count, vm.Layout.Frames.Count);
    }

    [Fact]
    public void TheDescriptionsNameTheStepsToUndoAndRedo()
    {
        var vm = ViewModel(Frame("A"));
        vm.AddFrame();

        Assert.False(string.IsNullOrWhiteSpace(vm.UndoDescription));
        vm.Undo();
        Assert.False(string.IsNullOrWhiteSpace(vm.RedoDescription));
        Assert.Null(vm.UndoDescription);
    }

    private sealed class PassThroughStockTemplates : IStockTemplateResolver
    {
        public int Generation => 1;
        public IReadOnlyList<StockDefinitionDiagnostic> Diagnostics => [];
        public IReadOnlyList<AssetMaterializationResult> MaterializeRequired(WowClientValidation client) => [];
        public void Reload() { }
        public Project ApplyEffectiveGeometry(Project declaredProject) => declaredProject;
        public StockFontStyle? ResolveFont(string? name) => null;
        public StockButtonStyle? ResolveButton(string? name) => null;
        public StockExternalFrameStyle? ResolveExternalFrame(string? name) => null;
        public IReadOnlyList<string> Describe(FrameDef frame) => [];
        public IReadOnlyList<string> ExpandedChildNames(string instanceName, StockButtonStyle style) => [];
        public double MeasureText(StockFontStyle style, string text) => text.Length * 6;
    }
}
