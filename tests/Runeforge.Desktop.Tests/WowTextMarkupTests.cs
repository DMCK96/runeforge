using Runeforge.Core.Models;
using Runeforge.Desktop.Rendering;
using Xunit;

namespace Runeforge.Desktop.Tests;

public class WowTextMarkupTests
{
    [Fact]
    public void ColourCodesAreStrippedAndColourTheTextTheyCover()
    {
        var (text, runs) = WowTextMarkup.Parse("Exp: |cffff0000Wrath|r done");

        Assert.Equal("Exp: Wrath done", text);
        Assert.Equal(3, runs.Count);
        Assert.Equal(new WowTextRun(0, 5, null), runs[0]);
        Assert.Equal(new WowTextRun(5, 5, new ColorRgba(1, 0, 0, 1)), runs[1]);
        Assert.Equal(new WowTextRun(10, 5, null), runs[2]);
    }

    [Fact]
    public void TexturesAreRemovedAndDoubledBarsAreLiteral()
    {
        var (text, _) = WowTextMarkup.Parse("a|TInterface\\Icons\\x:16|tb||c");

        Assert.Equal("ab|c", text);
    }

    [Fact]
    public void AnUnclosedColourRunsToTheEndAndABrokenCodeIsKeptAsText()
    {
        var (text, runs) = WowTextMarkup.Parse("|cff00ff00Go|cZZ");

        Assert.Equal("Go|cZZ", text);
        Assert.Single(runs);
        Assert.Equal(new ColorRgba(0, 1, 0, 1), runs[0].Color);
    }
}
