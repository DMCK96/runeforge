using Runeforge.Core.Editing;
using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Lua;

/// <summary>Problems the branch review found in the Lua export, each pinned by a test.</summary>
public class LuaReviewFixesTests
{
    private static FrameDef Frame(string name, string? parent = null, FrameKind kind = FrameKind.FRAME) =>
        new() { Name = name, Parent = parent, Kind = kind, Width = 10, Height = 10 };

    private static Project Proj(params FrameDef[] frames) => new() { Name = "Demo", Frames = frames };

    private static WowMock Run(LuaAddonPackage package, string? userHooks = null)
    {
        var mock = new WowMock();
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        mock.Load("Hooks.lua", userHooks ?? package.Files["Hooks.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);
        return mock;
    }

    [Theory]
    [InlineData("end")]
    [InlineData("function")]
    [InlineData("nil")]
    [InlineData("repeat")]
    public void LuaKeywordsAreNotValidHookNames(string keyword)
    {
        var package = LuaAddonExporter.Build(Proj(Frame("A") with { Hook = keyword }));

        Assert.Empty(package.Hooks);
        Assert.Contains(package.Diagnostics, d => d.Code == "HOOK_INVALID");
        Run(package);

        var doc = new Document(Proj(Frame("A")));
        Assert.False(doc.Execute(new SetHook("A", keyword)).Ok);
    }

    [Fact]
    public void AFontStringWithLiteralTextButNoTemplateStillGetsAFont()
    {
        var label = Frame("Label", "Main", FrameKind.FONTSTRING) with
        {
            Visual = new FrameVisual { Text = new TextVisual("Hello") },
        };

        var mock = Run(LuaAddonExporter.Build(Proj(Frame("Main"), label)));

        Assert.Contains(mock.Lines, line => line.StartsWith("FontString Label ", StringComparison.Ordinal) && line.Contains("text=Hello"));
    }

    [Fact]
    public void ProjectOwnedArtworkIsReportedBecauseTheLuaExportDoesNotPackageIt()
    {
        var art = Frame("Art", "Main", FrameKind.TEXTURE) with
        {
            Visual = new FrameVisual { Texture = new TextureVisual("art/button.png") },
        };
        var stock = Frame("Stock", "Main", FrameKind.TEXTURE) with
        {
            Visual = new FrameVisual { Texture = new TextureVisual("Interface/Buttons/UI-Panel-Button-Up") },
        };

        var package = LuaAddonExporter.Build(Proj(Frame("Main"), art, stock));

        Assert.Contains(package.Diagnostics, d => d.Code == "ARTWORK_NOT_PACKAGED" && d.FrameName == "Art");
        Assert.DoesNotContain(package.Diagnostics, d => d.Code == "ARTWORK_NOT_PACKAGED" && d.FrameName == "Stock");
    }

    [Fact]
    public void ABlizzardSourceIsWarnedAboutBecauseItsNamesAndTemplatesBelongToTheBaseUi()
    {
        var project = Proj(Frame("Main")) with
        {
            Source = new ProjectSource { Type = SourceTypes.WowFrameXml, ReferencePath = "Interface/AddOns/Blizzard_TalentUI/Blizzard_TalentUI.xml" },
        };

        var package = LuaAddonExporter.Build(project);

        Assert.Contains(package.Diagnostics, d => d.Code == "BLIZZARD_SOURCE");
        Assert.DoesNotContain(LuaAddonExporter.Build(Proj(Frame("Main"))).Diagnostics, d => d.Code == "BLIZZARD_SOURCE");
    }

    [Fact]
    public void ButtonTextThatIsAGlobalStringTokenIsLookedUpTheWayFrameXmlDoes()
    {
        var token = Frame("Cancel", "Main", FrameKind.BUTTON) with { Visual = new FrameVisual { Text = new TextVisual("CANCEL") } };
        var plain = Frame("Plain", "Main", FrameKind.BUTTON) with { Visual = new FrameVisual { Text = new TextVisual("Apply now") } };
        var package = LuaAddonExporter.Build(Proj(Frame("Main"), token, plain));
        var mock = new WowMock();
        mock.Load("globals.lua", "CANCEL = \"Cancelar\"");
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);

        Assert.Contains(mock.Lines, line => line.StartsWith("Button Cancel ", StringComparison.Ordinal) && line.Contains("text=Cancelar"));
        Assert.Contains(mock.Lines, line => line.StartsWith("Button Plain ", StringComparison.Ordinal) && line.Contains("text=Apply now"));
    }

    [Fact]
    public void AGuardedStubNeverReplacesAHookTheUserDefinedInAnotherStyle()
    {
        var package = LuaAddonExporter.Build(Proj(Frame("A") with { Hook = "Open" }));
        var user = "local NS = _G[\"Demo\"]\nNS.Hooks = NS.Hooks or {}\nlocal H = NS.Hooks\nfunction H.Open(frame) MINE = frame end\n";

        var merged = LuaAddonExporter.MergeHooks(user, package);
        Run(package, merged);

        Assert.True(Run(package, merged).Global("MINE").IsNotNil());
    }

    [Fact]
    public void MetadataCannotInjectTocLinesOrEscapeTheDestination()
    {
        var project = Proj(Frame("A")) with
        {
            Addon = new AddonMetadata { Title = "Nice\n## Dependencies: Evil", Author = "Me\r\n## X: y", Namespace = "..\\x" },
        };

        var package = LuaAddonExporter.Build(project);

        Assert.DoesNotContain("..", package.Namespace);
        Assert.True(FrameNames.IsValid(package.Namespace));
        var toc = package.Files[package.TocFileName];
        Assert.DoesNotContain("\n## Dependencies", toc);
        Assert.DoesNotContain("\n## X:", toc);
    }

    [Fact]
    public void ANamespaceThatNamesABuiltInGlobalStillWorks()
    {
        var project = new Project { Name = "print", Frames = [Frame("A")] };

        var mock = Run(LuaAddonExporter.Build(project));

        Assert.Single(mock.Lines);
    }

    [Fact]
    public void AHookOnASkippedRegionIsNotCalledWithNil()
    {
        var orphan = Frame("Orphan", null, FrameKind.TEXTURE) with { Hook = "Odd" };
        var package = LuaAddonExporter.Build(Proj(Frame("Main"), orphan));

        Assert.DoesNotContain("F[\"Orphan\"]", package.Files["Layout.lua"].Split("function NS.ApplyHooks")[1]);
        Run(package);
    }
}
