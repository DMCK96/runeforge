using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Lua;

/// <summary>The toc, the user-owned hooks file, identity defaults and writing to disk.</summary>
public class LuaAddonFilesTests
{
    private static Project Proj(AddonMetadata? addon, params FrameDef[] frames) =>
        new() { Name = "My Demo-Panel", Frames = frames, Addon = addon };

    private static FrameDef Frame(string name, string? hook = null) => new() { Name = name, Hook = hook };

    [Fact]
    public void TheTocCarriesTheAddonMetadataAndListsTheFilesInLoadOrder()
    {
        var package = LuaAddonExporter.Build(Proj(
            new AddonMetadata { Title = "Demo", Version = "2.0", Author = "Me", Interface = 30300, Namespace = "DemoUI" },
            Frame("Main")));

        Assert.Equal("DemoUI.toc", package.TocFileName);
        var toc = package.Files["DemoUI.toc"];
        Assert.Contains("## Interface: 30300", toc);
        Assert.Contains("## Title: Demo", toc);
        Assert.Contains("## Version: 2.0", toc);
        Assert.Contains("## Author: Me", toc);
        Assert.Equal(["Layout.lua", "Hooks.lua", "Start.lua"], toc.Split('\n').Where(l => l.EndsWith(".lua", StringComparison.Ordinal)));
    }

    [Fact]
    public void WithoutAddonMetadataTheIdentityComesFromTheProjectName()
    {
        var package = LuaAddonExporter.Build(Proj(null, Frame("Main")));

        Assert.Equal("My_Demo_Panel", package.Namespace);
        Assert.Equal("My Demo-Panel", package.Title);
        Assert.Contains("## Interface: 30300", package.Files["My_Demo_Panel.toc"]);
    }

    [Fact]
    public void TheHooksTemplateHasAStubPerDistinctHook()
    {
        var package = LuaAddonExporter.Build(Proj(null, Frame("A", "Open"), Frame("B", "Open"), Frame("C", "Close")));

        Assert.Equal(["Close", "Open"], package.Hooks);
        var hooks = package.Files["Hooks.lua"];
        Assert.Equal(1, Count(hooks, "function NS.Hooks.Open(frame)"));
        Assert.Equal(1, Count(hooks, "function NS.Hooks.Close(frame)"));
    }

    [Fact]
    public void InvalidHookNamesAreSkippedWithAWarning()
    {
        var package = LuaAddonExporter.Build(Proj(null, Frame("A", "not valid"), Frame("B", "Fine")));

        Assert.Equal(["Fine"], package.Hooks);
        Assert.Contains(package.Diagnostics, d => d.Code == "HOOK_INVALID" && d.FrameName == "A");
        Assert.DoesNotContain("not valid", package.Files["Layout.lua"]);
    }

    [Fact]
    public void HooksAreCalledWithTheirFrameAfterTheLayoutIsBuilt()
    {
        var package = LuaAddonExporter.Build(Proj(null, Frame("A", "Open")));
        var mock = new WowMock();
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        mock.Load("Hooks.lua", package.Files["Hooks.lua"].Replace("function NS.Hooks.Open(frame)", "function NS.Hooks.Open(frame)\n  OPENED = frame"));
        mock.Load("Start.lua", package.Files["Start.lua"]);

        Assert.Equal("A", mock.Global("OPENED").Table.Get("_name").String);
    }

    [Fact]
    public void MergingKeepsTheUsersCodeAndAppendsOnlyMissingStubs()
    {
        var package = LuaAddonExporter.Build(Proj(null, Frame("A", "Open"), Frame("B", "Close")));
        var existing = "local NS = _G[\"My_Demo_Panel\"]\nNS.Hooks = NS.Hooks or {}\nfunction NS.Hooks.Open(frame)\n  print(\"mine\")\nend\n";

        var merged = LuaAddonExporter.MergeHooks(existing, package);

        Assert.StartsWith(existing.TrimEnd('\n'), merged, StringComparison.Ordinal);
        Assert.Contains("print(\"mine\")", merged);
        Assert.Equal(1, Count(merged, "NS.Hooks.Open"));
        Assert.Equal(1, Count(merged, "NS.Hooks.Close = NS.Hooks.Close or function(frame)"));
        Assert.Equal(merged, LuaAddonExporter.MergeHooks(merged, package));
    }

    [Fact]
    public void MergingRecognisesBracketStyleDefinitions()
    {
        var package = LuaAddonExporter.Build(Proj(null, Frame("A", "Open")));

        var merged = LuaAddonExporter.MergeHooks("NS.Hooks[\"Open\"] = function() end\n", package);

        Assert.Equal(0, Count(merged, "function NS.Hooks.Open"));
    }

    [Fact]
    public void MergingWithNoExistingFileGivesTheTemplate()
    {
        var package = LuaAddonExporter.Build(Proj(null, Frame("A", "Open")));

        Assert.Equal(package.Files["Hooks.lua"], LuaAddonExporter.MergeHooks(null, package));
        Assert.Equal(package.Files["Hooks.lua"], LuaAddonExporter.MergeHooks("", package));
    }

    [Fact]
    public void ExportWritesTheAddonFolderAndNeverRewritesTheUsersHooks()
    {
        var root = Path.Combine(Path.GetTempPath(), $"runeforge-lua-{Guid.NewGuid():N}");
        try
        {
            var project = Proj(null, Frame("A", "Open"));
            var package = LuaAddonExporter.Export(project, root);
            var folder = Path.Combine(root, package.Namespace);
            Assert.True(File.Exists(Path.Combine(folder, package.TocFileName)));
            Assert.True(File.Exists(Path.Combine(folder, "Layout.lua")));
            Assert.True(File.Exists(Path.Combine(folder, "Start.lua")));

            var hooksPath = Path.Combine(folder, "Hooks.lua");
            File.AppendAllText(hooksPath, "-- my own code\n");
            var edited = File.ReadAllText(hooksPath);

            LuaAddonExporter.Export(project with { Frames = [Frame("A", "Open"), Frame("B", "Close")] }, root);

            var after = File.ReadAllText(hooksPath);
            Assert.StartsWith(edited.TrimEnd('\n'), after, StringComparison.Ordinal);
            Assert.Contains("NS.Hooks.Close = NS.Hooks.Close or function(frame)", after);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ANamespaceThatIsAlsoAFrameNameIsRenamed()
    {
        var project = new Project { Name = "Panel", Frames = [new FrameDef { Name = "Panel" }] };

        var package = LuaAddonExporter.Build(project);

        Assert.Equal("Panel_Addon", package.Namespace);
        Assert.Contains(package.Diagnostics, d => d.Code == "NAMESPACE_COLLISION");
        Assert.True(package.Files.ContainsKey("Panel_Addon.toc"));
    }

    private static int Count(string text, string needle)
    {
        var count = 0;
        for (var i = text.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = text.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}
