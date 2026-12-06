using Runeforge.Core.Examples;
using Runeforge.Core.Serialization;
using Runeforge.Desktop.ViewModels;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>The acceptance scenario of the foundation: edit a real layout, then undo every step back to the original.</summary>
public sealed class UndoAcceptanceTests
{
    [Fact]
    public void EditingARealLayoutAndUndoingEveryStepRestoresTheOriginalFile()
    {
        var vm = new MainWindowViewModel(
            Path.Combine(Path.GetTempPath(), $"runeforge-acceptance-{Guid.NewGuid():N}.json"),
            stockTemplates: new InertStockTemplates());
        vm.Load(NativeHuntsExample.CreateProject(), null, "Loaded.");
        var original = ProjectCodec.Serialize(vm.Project);

        vm.OnCanvasSelectionRequested("Identity");
        vm.DragFrame("Identity", 12, -7);
        vm.EndDrag();
        vm.OnCanvasSelectionRequested("Content");
        vm.AddFrame();
        vm.OnCanvasSelectionRequested("Idle");
        vm.DeleteFrame();
        vm.OnCanvasSelectionRequested("State");
        vm.DragFrame("State", -3, 4);
        vm.EndDrag();

        var edited = ProjectCodec.Serialize(vm.Project);
        Assert.NotEqual(original, edited);
        Assert.True(vm.CanUndo);

        var steps = 0;
        while (vm.CanUndo)
        {
            vm.Undo();
            steps++;
            Assert.True(steps < 50, "Undo never finished.");
        }

        Assert.Equal(original, ProjectCodec.Serialize(vm.Project));

        while (vm.CanRedo)
        {
            vm.Redo();
        }

        Assert.Equal(edited, ProjectCodec.Serialize(vm.Project));
    }
}
