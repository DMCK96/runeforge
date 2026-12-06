using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>The parentKey a frame is stored under on its parent, which the panel's code reaches it by.</summary>
public class SetParentKeyTests
{
    private static Project Window() => new()
    {
        Name = "p",
        Frames =
        [
            new FrameDef { Name = "Win" },
            new FrameDef { Name = "Win.A", Parent = "Win", ParentKey = "List" },
            new FrameDef { Name = "Win.B", Parent = "Win" },
        ],
    };

    [Fact]
    public void ASiblingFreeIdentifierIsSetAndAnEmptyKeyClearsIt()
    {
        var set = new SetParentKey("Win.B", "Search").Apply(Window());
        var cleared = new SetParentKey("Win.A", "").Apply(Window());

        Assert.Equal("Search", set.Find("Win.B")!.ParentKey);
        Assert.Null(cleared.Find("Win.A")!.ParentKey);
    }

    [Theory]
    [InlineData("two words")]
    [InlineData("1st")]
    [InlineData("end")]
    public void AKeyLuaCannotUseAfterADotIsRefused(string key)
    {
        Assert.Throws<CommandRejectedException>(() => new SetParentKey("Win.B", key).Apply(Window()));
    }

    [Fact]
    public void ASecondSiblingWithTheSameKeyOrAFrameWithoutAParentIsRefused()
    {
        Assert.Throws<CommandRejectedException>(() => new SetParentKey("Win.B", "List").Apply(Window()));
        Assert.Throws<CommandRejectedException>(() => new SetParentKey("Win", "Root").Apply(Window()));
        Assert.Throws<CommandRejectedException>(() => new SetParentKey("Missing", "X").Apply(Window()));
    }

    [Fact]
    public void ItIsOneUndoStep()
    {
        var document = new Document(Window());

        document.Execute(new SetParentKey("Win.B", "Search"));
        Assert.True(document.Undo());

        Assert.Equal(Window(), document.Project);
    }
}
