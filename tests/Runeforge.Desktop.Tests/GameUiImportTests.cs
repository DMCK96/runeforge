using Runeforge.Desktop.Assets;
using Runeforge.Desktop.ViewModels;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>Importing a panel out of a client's files into the editor, and exporting it again.</summary>
public sealed class GameUiImportTests : IDisposable
{
    private const string Xml = """
        <Ui xmlns="http://www.blizzard.com/wow/ui/">
          <Frame name="WardrobeFrame" parent="UIParent" hidden="true">
            <Size x="400" y="300"/>
            <Anchors><Anchor point="BOTTOM" x="3" y="4"/></Anchors>
            <Frames>
              <Button name="$parentApply" parentKey="ApplyButton" text="APPLY"><Size x="120" y="32"/><Anchors><Anchor point="TOP" x="-64" y="-14"/></Anchors></Button>
            </Frames>
          </Frame>
        </Ui>
        """;

    private readonly string _client = Path.Combine(Path.GetTempPath(), $"runeforge-gameui-{Guid.NewGuid():N}");

    public GameUiImportTests()
    {
        var folder = Path.Combine(_client, "Interface", "AddOns", "Wardrobe");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Wardrobe.xml"), Xml);
        Directory.CreateDirectory(Path.Combine(_client, "Data"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_client))
            Directory.Delete(_client, recursive: true);
    }

    [Fact]
    public void ImportsAnEntryByItsClientPathWithAnySlashStyleAndCase()
    {
        var result = GameUiImporter.Import(_client, "interface/addons/WARDROBE/wardrobe.xml");

        Assert.NotNull(result);
        Assert.True(result!.Ok);
        Assert.Equal(["WardrobeFrame", "WardrobeFrameApply"], result.Project!.Frames.Select(f => f.Name));
    }

    [Fact]
    public void TopLevelPanelsAreShownBecauseTheGameShowsThemFromScript()
    {
        var result = GameUiImporter.Import(_client, "Interface/AddOns/Wardrobe/Wardrobe.xml");

        var project = result!.Project!;
        Assert.True(project.Find("WardrobeFrame")!.Visible);
    }

    [Fact]
    public void TemplatesDefinedInOtherFilesOfTheClientAreAppliedToTheImportedPanel()
    {
        var shared = Path.Combine(_client, "Interface", "FrameXML");
        Directory.CreateDirectory(shared);
        File.WriteAllText(Path.Combine(shared, "Templates.xml"), """
            <Ui xmlns="http://www.blizzard.com/wow/ui/">
              <Button name="SharedButtonTemplate" virtual="true"><Size x="165" y="38"/></Button>
            </Ui>
            """);
        var folder = Path.Combine(_client, "Interface", "AddOns", "Panel");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Panel.xml"), """
            <Ui xmlns="http://www.blizzard.com/wow/ui/">
              <Frame name="Panel" parent="UIParent" hidden="true"><Size x="400" y="300"/>
                <Frames><Button name="$parentClose" inherits="SharedButtonTemplate"/></Frames>
              </Frame>
            </Ui>
            """);

        var project = GameUiImporter.Import(_client, "Interface/AddOns/Panel/Panel.xml")!.Project!;

        Assert.Equal(165, project.Find("PanelClose")!.Width);
        Assert.Equal(38, project.Find("PanelClose")!.Height);
        Assert.Null(project.Find("SharedButtonTemplate"));
    }

    [Fact]
    public void AnUnknownPathImportsNothing()
    {
        Assert.Null(GameUiImporter.Import(_client, "Interface/AddOns/Nope/Nope.xml"));
    }

    [Fact]
    public void TheEditorLoadsTheImportedPanelAsAnUnsavedProject()
    {
        var entry = Assert.Single(GameUiCatalog.Scan(_client));
        var vm = new MainWindowViewModel(
            Path.Combine(Path.GetTempPath(), $"runeforge-gameui-settings-{Guid.NewGuid():N}.json"),
            stockTemplates: new InertStockTemplates());

        vm.ImportGameUi(entry);

        Assert.Equal("Wardrobe", vm.Project.Name);
        Assert.Equal(2, vm.Project.Frames.Count);
        Assert.Equal(string.Empty, vm.ProjectPath);
        Assert.NotNull(vm.Source);
        Assert.False(vm.CanUndo);
        Assert.Equal(3, vm.Project.Find("WardrobeFrame")!.OffsetX);
    }
}
