using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>The Ascension profile adds the retail-style methods its client provides; stock 3.3.5a does not have them.</summary>
public class ProfileTests
{
    [Fact]
    public void AscensionAddsSetSizeGetSizeAndSetShown()
    {
        var world = new SimWorld(null, SimProfile.Ascension);

        Assert.True(world.Run("""
            f = CreateFrame('Frame', 'F')
            f:SetSize(30, 20)
            W, H = f:GetSize()
            f:SetShown(false)
            SHOWN = tostring(f:IsShown())
            f:SetShown(true)
            SHOWN2 = tostring(f:IsShown())
            """), string.Join("; ", world.Errors));

        Assert.Equal("30", world.GlobalString("W"));
        Assert.Equal("20", world.GlobalString("H"));
        Assert.Equal("false", world.GlobalString("SHOWN"));
        Assert.Equal("true", world.GlobalString("SHOWN2"));
    }

    [Fact]
    public void SetAtlasRecordsAnAtlasTextureAndSetColorTextureASolidColour()
    {
        var world = new SimWorld(null, SimProfile.Ascension);

        Assert.True(world.Run("""
            f = CreateFrame('Frame')
            a = f:CreateTexture('A') a:SetAtlas('realm-select-icon-bg')
            s = f:CreateTexture('S') s:SetColorTexture(1, 0, 0, 0.5)
            NAME = a:GetAtlas()
            """), string.Join("; ", world.Errors));

        Assert.Equal("realm-select-icon-bg", world.GlobalString("NAME"));
        var project = world.Snapshot();
        Assert.Equal("atlas:realm-select-icon-bg", project.Find("A")!.Visual!.Texture!.File);
        Assert.Null(project.Find("S")!.Visual!.Texture!.File);
    }

    [Fact]
    public void TheStockProfileStillLacksThem()
    {
        var world = new SimWorld();

        Assert.False(world.Run("CreateFrame('Frame'):SetSize(1, 2)"));
        Assert.False(world.Run("CreateFrame('Frame'):CreateTexture():SetAtlas('x')"));
    }

    [Fact]
    public void SetAtlasLooksTheAtlasUpInTheClientsTableAndAppliesItsFileCoordinatesAndSize()
    {
        var world = new SimWorld(null, SimProfile.Ascension);
        Assert.True(world.Run("""
            AtlasInfo = { ["realm-icon"] = { "Interface/Glues/RealmListAtlas", 128, 64, 0.25, 0.5, 0.125, 0.375, false, false } }
            f = CreateFrame('Frame')
            a = f:CreateTexture('A')
            a:SetAtlas('realm-icon', true)
            W, H = a:GetSize()
            """), string.Join("; ", world.Errors));

        var texture = world.Snapshot().Find("A")!.Visual!.Texture!;
        Assert.Equal("Interface/Glues/RealmListAtlas", texture.File);
        Assert.Equal(0.25, texture.TexCoords.Left);
        Assert.Equal(0.5, texture.TexCoords.Right);
        Assert.Equal(0.125, texture.TexCoords.Top);
        Assert.Equal(0.375, texture.TexCoords.Bottom);
        Assert.Equal("128", world.GlobalString("W"));
        Assert.Equal("64", world.GlobalString("H"));
    }
}
