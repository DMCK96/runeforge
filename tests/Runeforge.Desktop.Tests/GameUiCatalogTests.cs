using System.Text;
using Runeforge.Desktop.Assets;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>Listing and reading UI XML files from a client's loose files and archive listfiles.</summary>
public sealed class GameUiCatalogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"runeforge-client-{Guid.NewGuid():N}");

    private sealed class FakeArchives(Dictionary<string, Dictionary<string, string>> contents) : IWoWArchiveReader
    {
        public bool TryRead(string archivePath, string entryPath, out byte[]? bytes)
        {
            var key = Path.GetFileName(archivePath);
            if (contents.TryGetValue(key, out var files) && files.TryGetValue(entryPath, out var text))
            {
                bytes = Encoding.UTF8.GetBytes(text);
                return true;
            }

            bytes = null;
            return false;
        }
    }

    private void Touch(string relative, string text = "")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void ListsXmlEntriesFromArchiveListfilesAndIgnoresEverythingElse()
    {
        Touch("Data/patch-B.MPQ");
        var archives = new FakeArchives(new()
        {
            ["patch-B.MPQ"] = new()
            {
                ["(listfile)"] = "Interface\\AddOns\\Ascension_AppearanceUI\\AppearanceUI.xml\r\nInterface\\AddOns\\Ascension_AppearanceUI\\AppearanceUI.lua\r\nDBFilesClient\\Spell.dbc\r\nWorld\\a.xml\r\n",
            },
        });

        var entries = GameUiCatalog.Scan(_root, archives);

        var entry = Assert.Single(entries);
        Assert.Equal("Interface\\AddOns\\Ascension_AppearanceUI\\AppearanceUI.xml", entry.Path);
        Assert.Equal(GameFileSource.Archive, entry.Source);
        Assert.Equal("Ascension_AppearanceUI", entry.Addon);
        Assert.Equal("AppearanceUI.xml", entry.FileName);
    }

    [Fact]
    public void RootArchivesLoadBeforeSubfolderArchivesAndLaterOnesOverride()
    {
        Touch("Data/common.MPQ");
        Touch("Data/patch-2.MPQ");
        Touch("Data/enUS/locale-enUS.MPQ");
        Touch("Data/area-52/patch-D.MPQ");
        var listing = "Interface\\FrameXML\\A.xml";
        var archives = new FakeArchives(new()
        {
            ["common.MPQ"] = new() { ["(listfile)"] = listing },
            ["patch-2.MPQ"] = new() { ["(listfile)"] = listing },
            ["locale-enUS.MPQ"] = new() { ["(listfile)"] = listing },
            ["patch-D.MPQ"] = new() { ["(listfile)"] = listing },
        });

        var order = GameUiCatalog.DiscoverArchives(_root).Select(p => Path.GetFileName(p)!).ToArray();
        var entry = Assert.Single(GameUiCatalog.Scan(_root, archives));

        Assert.Equal(["common.MPQ", "patch-2.MPQ", "patch-D.MPQ", "locale-enUS.MPQ"], order);
        Assert.Equal("locale-enUS.MPQ", Path.GetFileName(entry.PhysicalPath));
    }

    [Fact]
    public void LooseFilesOutrankArchivesAndAreFoundRecursively()
    {
        Touch("Data/patch-B.MPQ");
        Touch("Interface/AddOns/Foo/Foo.xml", "<Ui/>");
        var archives = new FakeArchives(new()
        {
            ["patch-B.MPQ"] = new() { ["(listfile)"] = "interface\\addons\\foo\\foo.xml" },
        });

        var entry = Assert.Single(GameUiCatalog.Scan(_root, archives));

        Assert.Equal(GameFileSource.Loose, entry.Source);
        Assert.Equal("Foo", entry.Addon);
        Assert.Equal("<Ui/>", Encoding.UTF8.GetString(GameUiCatalog.Read(entry)!));
    }

    [Fact]
    public void ReadsArchiveEntriesThroughTheReaderAndReportsMissingOnes()
    {
        Touch("Data/patch-B.MPQ");
        var archives = new FakeArchives(new()
        {
            ["patch-B.MPQ"] = new()
            {
                ["(listfile)"] = "Interface\\FrameXML\\A.xml",
                ["Interface\\FrameXML\\A.xml"] = "<Ui>hello</Ui>",
            },
        });
        var entry = Assert.Single(GameUiCatalog.Scan(_root, archives));

        Assert.Equal("<Ui>hello</Ui>", Encoding.UTF8.GetString(GameUiCatalog.Read(entry, archives)!));
        Assert.Null(GameUiCatalog.Read(entry with { Path = "Interface\\Missing.xml" }, archives));
    }

    [Fact]
    public void AnArchiveWithAnUnreadableListfileIsSkipped()
    {
        Touch("Data/bad.MPQ");
        Touch("Data/good.MPQ");
        var archives = new FakeArchives(new()
        {
            ["good.MPQ"] = new() { ["(listfile)"] = "Interface\\FrameXML\\A.xml" },
        });

        Assert.Single(GameUiCatalog.Scan(_root, archives));
    }

    [Fact]
    public void AClientWithoutADataFolderYieldsNothing()
    {
        Assert.Empty(GameUiCatalog.Scan(_root, new FakeArchives([])));
    }
}
