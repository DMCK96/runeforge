using Runeforge.Core.Models;
using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>Frames, regions, anchors, layout getters, scripts and events against the 3.3.5a API.</summary>
public class WidgetTests
{
    private static SimWorld Run(string code)
    {
        var world = new SimWorld();
        Assert.True(world.Run(code), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void CreateFrameReturnsAFrameRegisteredAsAGlobalWithItsParent()
    {
        var world = Run("""
            f = CreateFrame('Frame', 'MyFrame', UIParent)
            NAME = f:GetName()
            TYPE = f:GetObjectType()
            SAME = tostring(MyFrame == f)
            PARENT = tostring(f:GetParent() == UIParent)
            """);

        Assert.Equal("MyFrame", world.GlobalString("NAME"));
        Assert.Equal("Frame", world.GlobalString("TYPE"));
        Assert.Equal("true", world.GlobalString("SAME"));
        Assert.Equal("true", world.GlobalString("PARENT"));
    }

    [Fact]
    public void AFrameWithNoParentIsParentedToUIParentAndAnonymousFramesHaveNoGlobal()
    {
        var world = Run("f = CreateFrame('Button') NAME = tostring(f:GetName()) PARENT = tostring(f:GetParent() == UIParent)");

        Assert.Equal("nil", world.GlobalString("NAME"));
        Assert.Equal("true", world.GlobalString("PARENT"));
    }

    [Fact]
    public void UIParentIsTheScreen()
    {
        var world = Run("W = UIParent:GetWidth() H = UIParent:GetHeight() L = UIParent:GetLeft() B = UIParent:GetBottom()");

        Assert.Equal("1024", world.GlobalString("W"));
        Assert.Equal("768", world.GlobalString("H"));
        Assert.Equal("0", world.GlobalString("L"));
        Assert.Equal("0", world.GlobalString("B"));
    }

    [Fact]
    public void FieldsAssignedToAFrameTableSurviveAndMixinsCanBeAppliedToIt()
    {
        var world = Run("""
            f = CreateFrame('Frame')
            f.key = 'value'
            Mixin(f, { Hello = function(self) return 'hello ' .. self.key end })
            R = f:Hello()
            """);

        Assert.Equal("hello value", world.GlobalString("R"));
    }

    [Theory]
    [InlineData("SetSize")]
    [InlineData("SetShown")]
    [InlineData("SetEnabled")]
    public void MethodsThe335ClientLacksFailTheWayTheClientDoes(string method)
    {
        var world = new SimWorld();

        var ok = world.Run($"CreateFrame('Frame'):{method}(1, 2)", "call.lua");

        Assert.False(ok);
        Assert.Contains(world.Errors, e => e.Contains(method) && e.Contains("nil"));
    }

    [Fact]
    public void UnknownFrameTypesAreRefused()
    {
        var world = new SimWorld();

        Assert.False(world.Run("CreateFrame('Bogus')"));
        Assert.Contains(world.Errors, e => e.Contains("Bogus"));
    }

    [Fact]
    public void SetPointSupportsEveryArgumentForm()
    {
        var world = Run("""
            a = CreateFrame('Frame', 'A')
            b = CreateFrame('Frame', 'B', a)
            b:SetPoint('TOPLEFT')
            b:SetPoint('CENTER', 5, -6)
            b:SetPoint('TOP', a)
            b:SetPoint('BOTTOM', a, 'TOP')
            b:SetPoint('LEFT', 'A', 'RIGHT', 1, 2)
            N = b:GetNumPoints()
            P1 = table.concat({b:GetPoint(1)}, ',', 1, 1)
            point, rel, relPoint, x, y = b:GetPoint(2)
            R2 = point .. tostring(rel == a) .. relPoint .. x .. ',' .. y
            _, rel5, rp5, x5, y5 = b:GetPoint(5)
            R5 = tostring(rel5 == a) .. rp5 .. x5 .. ',' .. y5
            """);

        Assert.Equal("5", world.GlobalString("N"));
        Assert.Equal("TOPLEFT", world.GlobalString("P1"));
        Assert.Equal("CENTERtrueCENTER5,-6", world.GlobalString("R2"));
        Assert.Equal("trueRIGHT1,2", world.GlobalString("R5"));
    }

    [Fact]
    public void AnInvalidAnchorPointIsAnError()
    {
        var world = new SimWorld();

        Assert.False(world.Run("CreateFrame('Frame'):SetPoint('MIDDLE')"));
    }

    [Fact]
    public void ClearAllPointsAndSetAllPointsReplaceTheAnchors()
    {
        var world = Run("""
            a = CreateFrame('Frame')
            b = CreateFrame('Frame', nil, a)
            b:SetPoint('TOPLEFT', 1, 1)
            b:SetAllPoints(a)
            ALL = b:GetNumPoints()
            b:SetPoint('CENTER')
            b:ClearAllPoints()
            NONE = b:GetNumPoints()
            """);

        Assert.Equal("0", world.GlobalString("ALL"));
        Assert.Equal("0", world.GlobalString("NONE"));
    }

    [Fact]
    public void LayoutGettersFollowTheSharedSolver()
    {
        var world = Run("""
            f = CreateFrame('Frame', 'F', UIParent)
            f:SetWidth(200) f:SetHeight(100)
            f:SetPoint('BOTTOMLEFT', UIParent, 'BOTTOMLEFT', 50, 60)
            L, R, B, T = f:GetLeft(), f:GetRight(), f:GetBottom(), f:GetTop()
            CX, CY = f:GetCenter()
            g = CreateFrame('Frame', 'G', f)
            g:SetWidth(20) g:SetHeight(10)
            g:SetPoint('TOPRIGHT', f, 'TOPRIGHT', -5, -5)
            GR, GT = g:GetRight(), g:GetTop()
            """);

        Assert.Equal("50", world.GlobalString("L"));
        Assert.Equal("250", world.GlobalString("R"));
        Assert.Equal("60", world.GlobalString("B"));
        Assert.Equal("160", world.GlobalString("T"));
        Assert.Equal("150", world.GlobalString("CX"));
        Assert.Equal("110", world.GlobalString("CY"));
        Assert.Equal("245", world.GlobalString("GR"));
        Assert.Equal("155", world.GlobalString("GT"));
    }

    [Fact]
    public void AFrameWithoutAnchorsHasNoPosition()
    {
        var world = Run("f = CreateFrame('Frame') f:SetWidth(10) f:SetHeight(10) L = tostring(f:GetLeft())");

        Assert.Equal("nil", world.GlobalString("L"));
    }

    [Fact]
    public void ShowHideAndVisibilityFollowTheParentChain()
    {
        var world = Run("""
            p = CreateFrame('Frame')
            c = CreateFrame('Frame', nil, p)
            p:Hide()
            A, B, C = tostring(p:IsShown()), tostring(c:IsShown()), tostring(c:IsVisible())
            p:Show()
            D = tostring(c:IsVisible())
            """);

        Assert.Equal("nil", world.GlobalString("A"));
        Assert.Equal("1", world.GlobalString("B"));
        Assert.Equal("nil", world.GlobalString("C"));
        Assert.Equal("1", world.GlobalString("D"));
    }

    [Fact]
    public void StrataLevelAlphaAndIdRoundTrip()
    {
        var world = Run("""
            f = CreateFrame('Frame')
            f:SetFrameStrata('dialog') f:SetFrameLevel(7) f:SetAlpha(0.5) f:SetID(3)
            S, L, A, I = f:GetFrameStrata(), f:GetFrameLevel(), f:GetAlpha(), f:GetID()
            """);

        Assert.Equal("DIALOG", world.GlobalString("S"));
        Assert.Equal("7", world.GlobalString("L"));
        Assert.Equal("0.5", world.GlobalString("A"));
        Assert.Equal("3", world.GlobalString("I"));
    }

    [Fact]
    public void TexturesAndFontStringsAreRegionsOfTheirFrame()
    {
        var world = Run("""
            f = CreateFrame('Frame')
            t = f:CreateTexture('Tex', 'BACKGROUND')
            t:SetTexture('Interface\\Icons\\Spell')
            t:SetTexCoord(0.1, 0.9, 0.2, 0.8)
            fs = f:CreateFontString('Label', 'OVERLAY')
            fs:SetText('Hello')
            fs:SetJustifyH('LEFT')
            TYPE = t:GetObjectType() .. fs:GetObjectType()
            LAYER = t:GetDrawLayer()
            TEX = t:GetTexture()
            TEXT = fs:GetText()
            REGIONS = f:GetNumRegions()
            CHILDREN = f:GetNumChildren()
            PARENT = tostring(t:GetParent() == f)
            """);

        Assert.Equal("TextureFontString", world.GlobalString("TYPE"));
        Assert.Equal("BACKGROUND", world.GlobalString("LAYER"));
        Assert.Equal("Interface\\Icons\\Spell", world.GlobalString("TEX"));
        Assert.Equal("Hello", world.GlobalString("TEXT"));
        Assert.Equal("2", world.GlobalString("REGIONS"));
        Assert.Equal("0", world.GlobalString("CHILDREN"));
        Assert.Equal("true", world.GlobalString("PARENT"));
    }

    [Fact]
    public void ASolidColourTextureAndVertexColourAreKept()
    {
        var world = Run("f = CreateFrame('Frame') t = f:CreateTexture('Solid') t:SetTexture(1, 0, 0, 0.5)");

        var snapshot = world.Snapshot();
        var texture = snapshot.Find("Solid")!.Visual!.Texture!;
        Assert.Null(texture.File);
        Assert.Equal(new ColorRgba(1, 0, 0, 0.5), texture.Color);
    }

    [Fact]
    public void RegionsCannotBeReparentedToNil()
    {
        var world = new SimWorld();

        Assert.False(world.Run("t = CreateFrame('Frame'):CreateTexture() t:SetParent(nil)"));
        Assert.Contains(world.Errors, e => e.Contains("nil"));
    }

    [Fact]
    public void ButtonsKeepTextEnabledStateAndStateTextures()
    {
        var world = Run("""
            b = CreateFrame('Button', 'B')
            b:SetText('Go')
            b:Disable()
            b:SetNormalTexture('Interface\\Buttons\\Up')
            TEXT, ENABLED = b:GetText(), tostring(b:IsEnabled())
            NORMAL = b:GetNormalTexture():GetTexture()
            """);

        Assert.Equal("Go", world.GlobalString("TEXT"));
        Assert.Equal("nil", world.GlobalString("ENABLED"));
        Assert.Equal("Interface\\Buttons\\Up", world.GlobalString("NORMAL"));
    }

    [Fact]
    public void StatusBarsKeepRangeValueTextureAndColour()
    {
        var world = Run("""
            s = CreateFrame('StatusBar', 'S')
            s:SetMinMaxValues(0, 100) s:SetValue(40)
            s:SetStatusBarTexture('Interface\\TargetingFrame\\UI-StatusBar')
            s:SetStatusBarColor(0, 1, 0)
            MIN, MAX = s:GetMinMaxValues()
            VALUE = s:GetValue()
            """);

        Assert.Equal("0", world.GlobalString("MIN"));
        Assert.Equal("100", world.GlobalString("MAX"));
        Assert.Equal("40", world.GlobalString("VALUE"));
        var bar = world.Snapshot().Find("S")!.Visual!.StatusBar!;
        Assert.Equal(40, bar.DefaultValue);
        Assert.Equal(new ColorRgba(0, 1, 0, 1), bar.BarColor);
    }

    [Fact]
    public void ScriptsOnShowAndOnHideRunWhenVisibilityChanges()
    {
        var world = Run("""
            LOG = ''
            f = CreateFrame('Frame', 'F')
            f:SetScript('OnShow', function(self) LOG = LOG .. 'show,' end)
            f:SetScript('OnHide', function(self) LOG = LOG .. 'hide,' end)
            f:Hide()
            f:Hide()
            f:Show()
            """);

        Assert.Equal("hide,show,", world.GlobalString("LOG"));
    }

    [Fact]
    public void ShowingAParentRunsOnShowForShownChildren()
    {
        var world = Run("""
            LOG = ''
            p = CreateFrame('Frame', 'P')
            c = CreateFrame('Frame', 'C', p)
            c:SetScript('OnShow', function() LOG = LOG .. 'c' end)
            p:Hide()
            p:Show()
            """);

        Assert.Equal("c", world.GlobalString("LOG"));
    }

    [Fact]
    public void EventsReachRegisteredFramesWithTheirArguments()
    {
        var world = Run("""
            LOG = ''
            f = CreateFrame('Frame')
            f:RegisterEvent('PLAYER_LOGIN')
            f:SetScript('OnEvent', function(self, event, a, b) LOG = LOG .. event .. ':' .. tostring(a) .. ':' .. tostring(b) end)
            g = CreateFrame('Frame')
            g:SetScript('OnEvent', function() LOG = LOG .. 'wrong' end)
            REG = tostring(f:IsEventRegistered('PLAYER_LOGIN'))
            """);

        world.FireEvent("PLAYER_LOGIN", "x", 2);

        Assert.Equal("PLAYER_LOGIN:x:2", world.GlobalString("LOG"));
        Assert.Equal("true", world.GlobalString("REG"));
    }

    [Fact]
    public void OnUpdateRunsForVisibleFramesWithElapsedTime()
    {
        var world = Run("""
            TOTAL = 0
            f = CreateFrame('Frame')
            f:SetScript('OnUpdate', function(self, elapsed) TOTAL = TOTAL + elapsed end)
            h = CreateFrame('Frame')
            h:SetScript('OnUpdate', function(self, elapsed) TOTAL = TOTAL + 100 end)
            h:Hide()
            """);

        world.Advance(0.5);
        world.Advance(0.25);

        Assert.Equal("0.75", world.GlobalString("TOTAL"));
    }

    [Fact]
    public void HookScriptRunsAfterTheMainHandlerAndGetScriptReturnsIt()
    {
        var world = Run("""
            LOG = ''
            f = CreateFrame('Frame')
            f:SetScript('OnShow', function() LOG = LOG .. 'main,' end)
            f:HookScript('OnShow', function() LOG = LOG .. 'hook,' end)
            f:Hide() f:Show()
            HAS = tostring(f:HasScript('OnShow')) .. tostring(f:GetScript('OnShow') ~= nil)
            """);

        Assert.Equal("main,hook,", world.GlobalString("LOG"));
        Assert.Equal("truetrue", world.GlobalString("HAS"));
    }

    [Fact]
    public void AScriptThatErrorsIsReportedAndTheOthersStillRun()
    {
        var world = new SimWorld();
        world.Run("""
            LOG = ''
            a = CreateFrame('Frame', 'A') a:RegisterEvent('E') a:SetScript('OnEvent', function() error('bad') end)
            b = CreateFrame('Frame', 'B') b:RegisterEvent('E') b:SetScript('OnEvent', function() LOG = 'ok' end)
            """);

        world.FireEvent("E");

        Assert.Equal("ok", world.GlobalString("LOG"));
        Assert.Contains(world.Errors, e => e.Contains("bad") && e.Contains("OnEvent"));
    }

    [Fact]
    public void ClickRunsOnClickWithTheButtonName()
    {
        var world = Run("""
            LOG = ''
            b = CreateFrame('Button')
            b:SetScript('OnClick', function(self, button) LOG = button end)
            b:Click()
            """);

        Assert.Equal("LeftButton", world.GlobalString("LOG"));
    }

    [Fact]
    public void GetTexCoordReturnsTheEightCornerValuesOfTheClient()
    {
        var world = Run("""
            local t = CreateFrame("Frame"):CreateTexture()
            t:SetTexCoord(0.25, 0.75, 0.1, 0.9)
            C = table.concat({ t:GetTexCoord() }, ",")
            """);

        Assert.Equal("0.25,0.1,0.25,0.9,0.75,0.1,0.75,0.9", world.GlobalString("C"));
    }

    [Fact]
    public void SetPortraitToTexturePutsTheFileOnTheTexture()
    {
        var world = Run("""
            local t = CreateFrame("Frame"):CreateTexture()
            SetPortraitToTexture(t, "Interface\\Icons\\Trade_Engraving")
            P = t:GetTexture()
            """);

        Assert.Equal(@"Interface\Icons\Trade_Engraving", world.GlobalString("P"));
    }

    [Fact]
    public void AButtonStartsNormalAndKeepsTheStateItIsGiven()
    {
        var world = Run("""
            local b = CreateFrame("Button")
            A = b:GetButtonState()
            b:SetButtonState("PUSHED")
            B = b:GetButtonState()
            """);

        Assert.Equal("NORMAL", world.GlobalString("A"));
        Assert.Equal("PUSHED", world.GlobalString("B"));
    }

    [Fact]
    public void AFontStringWithoutASizeReportsTheSizeOfItsTextAndAnExplicitWidthWins()
    {
        var world = Run("""
            local f = CreateFrame("Frame")
            local fs = f:CreateFontString()
            fs:SetText("Workbench")
            W, H = fs:GetWidth(), fs:GetHeight()
            SW = fs:GetStringWidth()
            fs:SetWidth(200)
            EXPLICIT = fs:GetWidth()
            colored = f:CreateFontString()
            colored:SetText("|cffff0000Hi|r")
            CW = colored:GetStringWidth()
            plain = f:CreateFontString()
            plain:SetText("Hi")
            PW = plain:GetStringWidth()
            """);

        Assert.True(double.Parse(world.GlobalString("W")!, System.Globalization.CultureInfo.InvariantCulture) > 20);
        Assert.True(double.Parse(world.GlobalString("H")!, System.Globalization.CultureInfo.InvariantCulture) > 5);
        Assert.Equal(world.GlobalString("W"), world.GlobalString("SW"));
        Assert.Equal("200", world.GlobalString("EXPLICIT"));
        Assert.Equal(world.GlobalString("PW"), world.GlobalString("CW"));
    }

    [Fact]
    public void ASinglyAnchoredFontStringIsAsWideAsItsTextButAStretchedOneFollowsItsAnchors()
    {
        var world = Run("""
            local f = CreateFrame("Frame")
            f:SetWidth(300)
            f:SetHeight(40)
            f:SetPoint("CENTER")
            local one = f:CreateFontString()
            one:SetPoint("CENTER")
            one:SetText("Workbench")
            ONE = one:GetWidth()
            local stretched = f:CreateFontString()
            stretched:SetPoint("LEFT")
            stretched:SetPoint("RIGHT")
            stretched:SetText("Workbench")
            STRETCHED = stretched:GetWidth()
            """);

        Assert.True(double.Parse(world.GlobalString("ONE")!, System.Globalization.CultureInfo.InvariantCulture) > 20);
        Assert.Equal("300", world.GlobalString("STRETCHED"));
    }
}
