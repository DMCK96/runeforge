using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Lua;

/// <summary>The generated addon is executed against a recording mock of the 3.3.5a frame API.</summary>
public class LuaAddonExporterTests
{
    private static FrameDef Frame(
        string name,
        string? parent = null,
        FrameKind kind = FrameKind.FRAME,
        double width = 100,
        double height = 50,
        string? relativeTo = null,
        double offsetX = 0,
        double offsetY = 0) => new()
        {
            Name = name,
            Parent = parent,
            Kind = kind,
            Width = width,
            Height = height,
            Point = AnchorPoint.TOPLEFT,
            RelativeTo = relativeTo,
            RelativePoint = AnchorPoint.TOPLEFT,
            OffsetX = offsetX,
            OffsetY = offsetY,
        };

    private static Project Proj(params FrameDef[] frames) =>
        new()
        {
            Name = "Demo Panel",
            Frames = frames,
            Addon = new AddonMetadata { Title = "Demo", Namespace = "DemoUI", Author = "Me" },
        };

    private static WowMock Run(Project project, bool includeHooks = true)
    {
        var package = LuaAddonExporter.Build(project);
        var mock = new WowMock();
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        if (includeHooks)
            mock.Load("Hooks.lua", package.Files["Hooks.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);
        return mock;
    }

    [Fact]
    public void ARootFrameIsCreatedUnderUIParentWithSizeAndAnchor()
    {
        var mock = Run(Proj(Frame("Main", width: 300, height: 200, offsetX: 10, offsetY: -20)));

        Assert.Equal(["Frame Main parent=UIParent size=300x200 pt=TOPLEFT>UIParent:TOPLEFT:10:-20"], mock.Lines);
    }

    [Fact]
    public void ChildrenAnchorToTheirParentOrExplicitTarget()
    {
        var mock = Run(Proj(
            Frame("Main"),
            Frame("A", "Main", relativeTo: "Main", offsetX: 5),
            Frame("B", "Main", relativeTo: "A", offsetY: -8)));

        Assert.Contains("Frame A parent=Main size=100x50 pt=TOPLEFT>Main:TOPLEFT:5:0", mock.Lines);
        Assert.Contains("Frame B parent=Main size=100x50 pt=TOPLEFT>A:TOPLEFT:0:-8", mock.Lines);
    }

    [Fact]
    public void FramesAreCreatedAfterTheFramesTheyDependOnEvenWhenListedFirst()
    {
        var mock = Run(Proj(
            Frame("Child", "Main", relativeTo: "Sibling"),
            Frame("Sibling", "Main"),
            Frame("Main")));

        var names = mock.Lines.Select(line => line.Split(' ')[1]).ToArray();
        Assert.True(Array.IndexOf(names, "Main") < Array.IndexOf(names, "Sibling"));
        Assert.True(Array.IndexOf(names, "Sibling") < Array.IndexOf(names, "Child"));
    }

    [Fact]
    public void TexturesAndFontStringsAreRegionsOfTheirOwner()
    {
        var texture = Frame("Art", "Main", FrameKind.TEXTURE) with
        {
            Visual = new FrameVisual
            {
                DrawLayer = "BACKGROUND",
                Texture = new TextureVisual("Interface/Icons/Spell", new TexCoords(0.1, 0.9, 0, 1), Alpha: 0.5, BlendMode: "ADD"),
            },
        };
        var label = Frame("Title", "Main", FrameKind.FONTSTRING) with
        {
            Visual = new FrameVisual { Text = new TextVisual("Hello", "CENTER", "TOP", "GameFontNormal") },
        };

        var mock = Run(Proj(Frame("Main"), texture, label));

        Assert.Contains("Texture Art parent=Main size=100x50 pt=TOPLEFT>Main:TOPLEFT:0:0 layer=BACKGROUND tex=Interface\\Icons\\Spell coords=0.1,0.9,0,1 alpha=0.5 blend=ADD", mock.Lines);
        Assert.Contains("FontString Title parent=Main size=100x50 pt=TOPLEFT>Main:TOPLEFT:0:0 layer=ARTWORK inherits=GameFontNormal text=Hello justifyH=CENTER", mock.Lines);
    }

    [Fact]
    public void ASolidColourTextureUsesTheColourForm()
    {
        var solid = Frame("Fill", "Main", FrameKind.TEXTURE) with
        {
            Visual = new FrameVisual { Texture = new TextureVisual(null, TexCoords.Full, new ColorRgba(1, 0, 0, 0.5)) },
        };

        var mock = Run(Proj(Frame("Main"), solid));

        Assert.Contains(mock.Lines, line => line.Contains("solid=1,0,0,0.5"));
    }

    [Fact]
    public void ButtonsUseAKnownTemplateAndFallBackWhenItIsMissing()
    {
        var known = Frame("Go", "Main", FrameKind.BUTTON) with
        {
            Inherits = "UIPanelButtonTemplate",
            Visual = new FrameVisual { Text = new TextVisual("Go") },
        };
        var missing = Frame("Odd", "Main", FrameKind.BUTTON) with { Inherits = "NoSuchTemplate" };

        var mock = Run(Proj(Frame("Main"), known, missing));

        Assert.Contains(mock.Lines, line => line.StartsWith("Button Go ", StringComparison.Ordinal) && line.Contains("inherits=UIPanelButtonTemplate") && line.Contains("text=Go"));
        Assert.Contains(mock.Lines, line => line.StartsWith("Button Odd ", StringComparison.Ordinal) && !line.Contains("inherits="));
    }

    [Fact]
    public void StatusBarsCarryRangeValueTextureAndColour()
    {
        var bar = Frame("Bar", "Main", FrameKind.STATUSBAR) with
        {
            Visual = new FrameVisual
            {
                StatusBar = new StatusBarVisual(0, 100, 40, "Interface/TargetingFrame/UI-StatusBar", new ColorRgba(0, 1, 0, 1)),
            },
        };

        var mock = Run(Proj(Frame("Main"), bar));

        Assert.Contains(mock.Lines, line => line.Contains("range=0..100") && line.Contains("value=40")
            && line.Contains("bar=Interface\\TargetingFrame\\UI-StatusBar") && line.Contains("barColor=0,1,0,1"));
    }

    [Fact]
    public void HiddenStrataAndLevelAreApplied()
    {
        var hidden = Frame("Main") with { Visible = false, Stratum = Stratum.DIALOG, Level = 7 };

        var mock = Run(Proj(hidden));

        Assert.Contains(mock.Lines, line => line.Contains("strata=DIALOG") && line.Contains("level=7") && line.EndsWith("hidden", StringComparison.Ordinal));
    }

    [Fact]
    public void SetAllPointsFollowsTheTarget()
    {
        var fill = Frame("Fill", "Main") with { SetAllPoints = true };

        var mock = Run(Proj(Frame("Main"), fill));

        Assert.Contains("Frame Fill parent=Main all=Main", mock.Lines);
    }

    [Fact]
    public void ExtraAnchorsAreEmittedAfterThePrimary()
    {
        var wide = Frame("Wide", "Main") with
        {
            ExtraAnchors = [FrameAnchor.Create(AnchorPoint.BOTTOMRIGHT, "Main", AnchorPoint.BOTTOMRIGHT, -4, 4)],
        };

        var mock = Run(Proj(Frame("Main"), wide));

        Assert.Contains(mock.Lines, line => line.StartsWith("Frame Wide ", StringComparison.Ordinal)
            && line.Contains("pt=TOPLEFT>Main:TOPLEFT:0:0 pt=BOTTOMRIGHT>Main:BOTTOMRIGHT:-4:4"));
    }

    [Fact]
    public void AnonymousFramesGetNoGlobalNameButAreStillReachableThroughTheRegistry()
    {
        var anonymous = Frame("Anon1", "Main") with { Anonymous = true };

        var mock = Run(Proj(Frame("Main"), anonymous));

        Assert.Contains("Frame - parent=Main size=100x50 pt=TOPLEFT>Main:TOPLEFT:0:0", mock.Lines);
    }

    [Fact]
    public void ReferencesToExternalFramesResolveThroughGlobalsAndFallBackToUIParent()
    {
        var external = Frame("GameTooltip", null) with { Placeholder = true };
        var panel = Frame("Panel", relativeTo: "GameTooltip");

        var mock = Run(Proj(external, panel));

        Assert.Equal(["Frame Panel parent=UIParent size=100x50 pt=TOPLEFT>UIParent:TOPLEFT:0:0"], mock.Lines);
    }

    [Fact]
    public void RegionsWithoutAnExportedOwnerAreSkippedWithAWarning()
    {
        var package = LuaAddonExporter.Build(Proj(Frame("Orphan", null, FrameKind.TEXTURE)));

        Assert.Contains(package.Diagnostics, d => d.Code == "REGION_WITHOUT_OWNER");
    }

    [Fact]
    public void StringsAreEscapedSoHostileNamesAndTextCannotBreakTheLua()
    {
        var label = Frame("Title", "Main", FrameKind.FONTSTRING) with
        {
            Visual = new FrameVisual { Text = new TextVisual("say \"hi\"\nand \\ more") },
        };

        var mock = Run(Proj(Frame("Main"), label));

        Assert.Contains(mock.Lines, line => line.Contains("text=say \"hi\""));
    }

    [Fact]
    public void BuildingTwiceIsIdempotent()
    {
        var package = LuaAddonExporter.Build(Proj(Frame("Main")));
        var mock = new WowMock();
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);

        Assert.Single(mock.Lines);
    }

    [Fact]
    public void ExportIsDeterministic()
    {
        var project = Proj(Frame("Main"), Frame("A", "Main"));

        var first = LuaAddonExporter.Build(project);
        var second = LuaAddonExporter.Build(project);

        Assert.Equal(first.Files, second.Files);
    }

    [Fact]
    public void WidgetTypesAreCreatedAsTheirOwnTypeAndFallBackToFrameWhenUnknown()
    {
        var model = Frame("Model", "Main", FrameKind.OTHER) with { WidgetType = "DressUpModel" };
        var box = Frame("Box", "Main", FrameKind.BUTTON) with { WidgetType = "CheckButton" };
        var odd = Frame("Odd", "Main", FrameKind.OTHER) with { WidgetType = "Browser" };

        var package = LuaAddonExporter.Build(Proj(Frame("Main"), model, box, odd));
        var mock = new WowMock();
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);

        Assert.Contains(mock.Lines, line => line.StartsWith("DressUpModel Model ", StringComparison.Ordinal));
        Assert.Contains(mock.Lines, line => line.StartsWith("CheckButton Box ", StringComparison.Ordinal));
        Assert.Contains(mock.Lines, line => line.StartsWith("Frame Odd ", StringComparison.Ordinal));
        Assert.Contains(package.Diagnostics, d => d.Code == "KIND_AS_FRAME" && d.FrameName == "Odd");
    }

    [Fact]
    public void AFrameTheMockDoesNotKnowStillBecomesAFrame()
    {
        var odd = Frame("Odd", "Main", FrameKind.OTHER) with { WidgetType = "ScrollingMessageFrame" };

        var package = LuaAddonExporter.Build(Proj(Frame("Main"), odd));
        var mock = new WowMock();
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);

        Assert.Contains(mock.Lines, line => line.StartsWith("Frame Odd ", StringComparison.Ordinal));
    }

    [Fact]
    public void ParentKeysAreStoredOnTheirParent()
    {
        var go = Frame("Go", "Main", FrameKind.BUTTON) with { ParentKey = "GoButton" };
        var package = LuaAddonExporter.Build(Proj(Frame("Main"), go));
        var mock = new WowMock();
        mock.Load("Layout.lua", package.Files["Layout.lua"]);
        mock.Load("Start.lua", package.Files["Start.lua"]);

        mock.Load("check.lua", "KEYED = Main.GoButton");
        Assert.Equal("Go", mock.Global("KEYED").Table.Get("_name").String);
    }

    [Fact]
    public void ZeroSizesAreLeftUnsetSoTheClientDecides()
    {
        var mock = Run(Proj(Frame("Main", width: 0, height: 0)));

        Assert.Equal(["Frame Main parent=UIParent pt=TOPLEFT>UIParent:TOPLEFT:0:0"], mock.Lines);
    }
}
