using Runeforge.Core;
using Runeforge.Core.Models;
using Runeforge.Desktop.ViewModels;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>The editor side of an addon layout: template frames locked, making templates and editing bindings.</summary>
public sealed class AddonLayoutViewModelTests
{
    private static MainWindowViewModel ViewModel() =>
        new(Path.Combine(Path.GetTempPath(), $"runeforge-addon-vm-{Guid.NewGuid():N}.json"), stockTemplates: new InertStockTemplates());

    private static Project Simulated() => ProjectFactory.Create("CoAItemProbe",
    [
        new FrameDef { Name = "Win", Width = 400, Height = 300 },
        new FrameDef { Name = "Win.NineSlice", Parent = "Win", ParentKey = "NineSlice", FromTemplate = true },
        new FrameDef { Name = "Row1", Parent = "Win", Width = 200, Height = 30 },
        new FrameDef { Name = "Row1Icon", Parent = "Row1", ParentKey = "Icon", Kind = FrameKind.TEXTURE, Width = 24, Height = 24 },
        new FrameDef { Name = "Row2", Parent = "Win", Width = 200, Height = 30 },
    ], new Screen(1024, 768));

    [Fact]
    public void FramesATemplateMadeAreLockedWhenASimulationLoads()
    {
        var vm = ViewModel();

        vm.LoadAddonSimulation(Simulated(), "Simulated.");

        Assert.Contains("Win.NineSlice", vm.Project.Editor.LockedElements);
        Assert.DoesNotContain("Row1", vm.Project.Editor.LockedElements);
    }

    [Fact]
    public void MakingATemplateIsAnUndoableEdit()
    {
        var vm = ViewModel();
        vm.LoadAddonSimulation(Simulated(), "Simulated.");

        Assert.True(vm.MakeTemplate("Row1", "CoARowTemplate", ["Row2"]));

        Assert.True(vm.Project.Find("CoARowTemplate")!.Virtual);
        Assert.False(vm.Project.Contains("Row2"));
        vm.Undo();
        Assert.True(vm.Project.Contains("Row2"));
    }

    [Fact]
    public void ARejectedTemplateLeavesTheProjectAloneAndSaysWhy()
    {
        var vm = ViewModel();
        vm.LoadAddonSimulation(Simulated(), "Simulated.");

        Assert.False(vm.MakeTemplate("Row1", "Row2", []));

        Assert.False(vm.Project.Contains("CoARowTemplate"));
        Assert.Contains("Row2", vm.Status);
    }

    [Fact]
    public void BindingsAreEditedOnePathPerLineAndValidated()
    {
        var vm = ViewModel();
        vm.LoadAddonSimulation(Simulated(), "Simulated.");

        vm.BindingsText = "Win.NineSlice\nWin.Missing\n\n";

        Assert.Equal(["Win.NineSlice", "Win.Missing"], vm.Project.Editor.Bindings);
        Assert.Contains("Win.Missing", vm.BindingProblems);
        Assert.DoesNotContain("Win.NineSlice", vm.BindingProblems);
    }

    [Fact]
    public void AParentKeyCanBeSetOnTheSelectedFrameAndMakesABindingResolve()
    {
        var vm = ViewModel();
        vm.LoadAddonSimulation(Simulated(), "Simulated.");
        vm.SelectedName = "Row2";

        Assert.True(vm.SetParentKey("List"));
        vm.BindingsText = "Win.List";

        Assert.Equal("List", vm.Project.Find("Row2")!.ParentKey);
        Assert.Equal(string.Empty, vm.BindingProblems);
        vm.Undo();
        vm.Undo();
        Assert.Null(vm.Project.Find("Row2")!.ParentKey);
    }

    [Fact]
    public void ARefusedParentKeyKeepsTheProjectAndSaysWhy()
    {
        var vm = ViewModel();
        vm.LoadAddonSimulation(Simulated(), "Simulated.");
        vm.SelectedName = "Row1Icon";

        Assert.False(vm.SetParentKey("two words"));

        Assert.Equal("Icon", vm.Project.Find("Row1Icon")!.ParentKey);
        Assert.Contains("two words", vm.Status);
    }
}
