using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>The live frame tree converts to a Runeforge project, and the Lua exporter's output rebuilds it.</summary>
public class SnapshotTests
{
    private const string Panel = """
        main = CreateFrame('Frame', 'Main', UIParent)
        main:SetWidth(300) main:SetHeight(200)
        main:SetPoint('CENTER', UIParent, 'CENTER', 10, -20)
        main:SetFrameStrata('DIALOG')
        bg = main:CreateTexture('MainBg', 'BACKGROUND')
        bg:SetTexture('Interface\\DialogFrame\\UI-DialogBox-Background')
        bg:SetAllPoints(main)
        title = main:CreateFontString('MainTitle', 'OVERLAY')
        title:SetText('Hello')
        title:SetJustifyH('LEFT')
        title:SetPoint('TOP', main, 'TOP', 0, -10)
        title:SetWidth(100) title:SetHeight(14)
        close = CreateFrame('Button', 'MainClose', main)
        close:SetWidth(24) close:SetHeight(24)
        close:SetPoint('TOPRIGHT', main, 'TOPRIGHT', -4, -4)
        close:SetText('X')
        bar = CreateFrame('StatusBar', 'MainBar', main)
        bar:SetWidth(100) bar:SetHeight(10)
        bar:SetPoint('BOTTOM', main, 'BOTTOM', 0, 8)
        bar:SetMinMaxValues(0, 100) bar:SetValue(25)
        hidden = CreateFrame('Frame', 'MainHidden', main)
        hidden:SetWidth(10) hidden:SetHeight(10)
        hidden:SetPoint('TOPLEFT', close, 'BOTTOMLEFT')
        hidden:Hide()
        box = CreateFrame('EditBox', 'MainBox', main)
        box:SetWidth(50) box:SetHeight(20)
        box:SetPoint('LEFT')
        """;

    private static SimWorld Build()
    {
        var world = new SimWorld();
        Assert.True(world.Run(Panel, "panel.lua"), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void TheSnapshotHasTheTreeNamesKindsAndGeometry()
    {
        var project = Build().Snapshot();

        Assert.Equal(["Main", "MainBg", "MainTitle", "MainClose", "MainBar", "MainHidden", "MainBox"], project.Frames.Select(f => f.Name));
        var main = project.Find("Main")!;
        Assert.Null(main.Parent);
        Assert.Equal(300, main.Width);
        Assert.Equal(AnchorPoint.CENTER, main.Point);
        Assert.Equal(10, main.OffsetX);
        Assert.Equal(-20, main.OffsetY);
        Assert.Equal(Stratum.DIALOG, main.Stratum);
        Assert.Equal("Main", project.Find("MainClose")!.Parent);
        Assert.Equal(FrameKind.BUTTON, project.Find("MainClose")!.Kind);
        Assert.Equal(FrameKind.TEXTURE, project.Find("MainBg")!.Kind);
        Assert.True(project.Find("MainBg")!.SetAllPoints);
        Assert.Equal("BACKGROUND", project.Find("MainBg")!.Visual!.DrawLayer);
        Assert.Equal("Hello", project.Find("MainTitle")!.Visual!.Text!.Text);
        Assert.Equal("LEFT", project.Find("MainTitle")!.Visual!.Text!.JustifyH);
        Assert.False(project.Find("MainHidden")!.Visible);
        Assert.Equal("MainClose", project.Find("MainHidden")!.RelativeTo);
        Assert.Equal(FrameKind.OTHER, project.Find("MainBox")!.Kind);
        Assert.Equal("EditBox", project.Find("MainBox")!.WidgetType);
    }

    [Fact]
    public void TheSnapshotLaysOutLikeTheLiveGetters()
    {
        var world = Build();
        var (project, layout) = (world.Snapshot(), Runeforge.Core.Geometry.LayoutResolver.Resolve(world.Snapshot()));

        Assert.True(layout.IsClean, string.Join("; ", layout.Issues));
        world.Run("L, B = MainClose:GetLeft(), MainClose:GetBottom()");
        var close = layout.Rects["MainClose"];
        Assert.Equal(close.Left + 512, double.Parse(world.GlobalString("L")!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(close.Bottom + 384, double.Parse(world.GlobalString("B")!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(7, project.Frames.Count);
    }

    [Fact]
    public void AnonymousObjectsGetStableGeneratedNames()
    {
        var world = new SimWorld();
        world.Run("f = CreateFrame('Frame') t = f:CreateTexture()");

        var project = world.Snapshot();

        Assert.All(project.Frames, f => Assert.True(f.Anonymous));
        Assert.Equal(2, project.Frames.Select(f => f.Name).Distinct().Count());
    }

    [Fact]
    public void ExportingTheSnapshotAsLuaAndRunningItRebuildsTheSameTree()
    {
        var original = Build().Snapshot();
        var package = LuaAddonExporter.Build(original);

        var replay = new SimWorld();
        foreach (var file in new[] { "Layout.lua", "Hooks.lua", "Start.lua" })
            Assert.True(replay.Run(package.Files[file], file), string.Join("; ", replay.Errors));
        var rebuilt = replay.Snapshot();

        Assert.Equal(original.Frames.Select(f => f.Name), rebuilt.Frames.Select(f => f.Name));
        foreach (var frame in original.Frames)
        {
            var other = rebuilt.Find(frame.Name)!;
            Assert.Equal(frame.Parent, other.Parent);
            Assert.Equal(frame.Kind, other.Kind);
            Assert.Equal(frame.WidgetType, other.WidgetType);
            Assert.Equal(frame.Width, other.Width);
            Assert.Equal(frame.Height, other.Height);
            Assert.Equal(frame.Visible, other.Visible);
            Assert.Equal(frame.SetAllPoints, other.SetAllPoints);
            Assert.Equal(frame.AllAnchors.Count, other.AllAnchors.Count);
            if (!frame.SetAllPoints)
            {
                Assert.Equal(frame.Point, other.Point);
                Assert.Equal(frame.RelativePoint, other.RelativePoint);
                Assert.Equal(frame.OffsetX, other.OffsetX);
                Assert.Equal(frame.OffsetY, other.OffsetY);
            }

            Assert.Equal(frame.Visual?.Texture?.File, other.Visual?.Texture?.File);
            Assert.Equal(frame.Visual?.Text?.Text, other.Visual?.Text?.Text);
            Assert.Equal(frame.Visual?.StatusBar?.DefaultValue, other.Visual?.StatusBar?.DefaultValue);
        }
    }
}
