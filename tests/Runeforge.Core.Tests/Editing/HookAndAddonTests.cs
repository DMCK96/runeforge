using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Hook names and addon metadata are validated like everything else the exporters will rely on.</summary>
public class HookAndAddonTests
{
    [Fact]
    public void SetHookStoresAValidIdentifierAndNullClearsIt()
    {
        var doc = new Document(Fx.Proj(Fx.Frame("A")));

        Assert.True(doc.Execute(new SetHook("A", "Extract")).Ok);
        Assert.Equal("Extract", doc.Project.Find("A")!.Hook);

        Assert.True(doc.Execute(new SetHook("A", null)).Ok);
        Assert.Null(doc.Project.Find("A")!.Hook);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2fast")]
    [InlineData("a b")]
    public void SetHookRefusesInvalidIdentifiers(string hook)
    {
        var doc = new Document(Fx.Proj(Fx.Frame("A")));

        var result = doc.Execute(new SetHook("A", hook));

        Assert.False(result.Ok);
        Assert.Contains("hook", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SetHookRefusesLockedAndMissingFrames()
    {
        var doc = new Document(Fx.Locked(Fx.Proj(Fx.Frame("A")), "A"));

        Assert.False(doc.Execute(new SetHook("A", "X")).Ok);
        Assert.False(doc.Execute(new SetHook("Nope", "X")).Ok);
    }

    [Fact]
    public void SetAddonMetadataStoresValidMetadataAndNullClearsIt()
    {
        var doc = new Document(Fx.Proj(Fx.Frame("A")));
        var addon = new AddonMetadata { Title = "Demo", Version = "1.2.3", Author = "Me", Interface = 30300, Namespace = "Demo" };

        Assert.True(doc.Execute(new SetAddonMetadata(addon)).Ok);
        Assert.Equal(addon, doc.Project.Addon);
        Assert.True(doc.Execute(new SetAddonMetadata(null)).Ok);
        Assert.Null(doc.Project.Addon);
    }

    [Fact]
    public void SetAddonMetadataRefusesBlankTitleBadInterfaceAndBadNamespace()
    {
        var doc = new Document(Fx.Proj(Fx.Frame("A")));

        Assert.False(doc.Execute(new SetAddonMetadata(new AddonMetadata { Title = " ", Namespace = "Demo" })).Ok);
        Assert.False(doc.Execute(new SetAddonMetadata(new AddonMetadata { Title = "Demo", Interface = 0, Namespace = "Demo" })).Ok);
        Assert.False(doc.Execute(new SetAddonMetadata(new AddonMetadata { Title = "Demo", Namespace = "not valid" })).Ok);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void ChangingAddonMetadataIsReportedAsAMetadataChange()
    {
        var before = Fx.Proj(Fx.Frame("A"));
        var after = before with { Addon = new AddonMetadata { Title = "Demo", Namespace = "Demo" } };

        Assert.True(ChangeSet.Between(before, after).MetadataChanged);
    }
}
