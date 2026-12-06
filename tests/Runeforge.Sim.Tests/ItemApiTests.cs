using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>Bag, equipment, item and spell APIs answered from the mock data.</summary>
public class ItemApiTests
{
    private const string Data = """
        {"items":[{"entry":100,"name":"Blade","quality":3,"itemLevel":60,"requiredLevel":55,"icon":"Interface\\Icons\\Sword","equipLoc":"INVTYPE_WEAPON"}],
         "bags":{"0":[0,100],"1":[]},
         "equipped":{"16":100},
         "spells":[{"id":14530100,"name":"Scroll","icon":"Interface\\Icons\\Scroll"}]}
        """;

    private static SimWorld World(string code)
    {
        var world = new SimWorld(null, SimProfile.Ascension) { Data = MockData.FromJson(Data) };
        Assert.True(world.Run(code), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void BagsReportTheirSlotsAndLinks()
    {
        var world = World("""
            N0, N1, N9 = GetContainerNumSlots(0), GetContainerNumSlots(1), GetContainerNumSlots(9)
            EMPTY = tostring(GetContainerItemLink(0, 1))
            LINK = GetContainerItemLink(0, 2)
            WORN = GetInventoryItemLink("player", 16)
            """);

        Assert.Equal("2", world.GlobalString("N0"));
        Assert.Equal("0", world.GlobalString("N1"));
        Assert.Equal("0", world.GlobalString("N9"));
        Assert.Equal("nil", world.GlobalString("EMPTY"));
        Assert.Equal("|cff0070dd|Hitem:100:0:0:0:0:0:0:0:0|h[Blade]|h|r", world.GlobalString("LINK"));
        Assert.Equal(world.GlobalString("LINK"), world.GlobalString("WORN"));
    }

    [Fact]
    public void ItemInfoReadsByEntryOrLink()
    {
        var world = World("""
            local name, link, quality, ilvl, req, _, _, _, equipLoc, icon = GetItemInfo(100)
            A = table.concat({ name, quality, ilvl, req, equipLoc, icon }, ",")
            B = (GetItemInfo(GetContainerItemLink(0, 2)))
            ICON = GetItemIcon(100)
            """);

        Assert.Equal(@"Blade,3,60,55,INVTYPE_WEAPON,Interface\Icons\Sword", world.GlobalString("A"));
        Assert.Equal("Blade", world.GlobalString("B"));
        Assert.Equal(@"Interface\Icons\Sword", world.GlobalString("ICON"));
    }

    [Fact]
    public void AnItemMissingFromTheMockDataIsUncached()
    {
        var world = World("""
            A = tostring(GetItemInfo(999))
            B = tostring(GetItemIcon(999))
            """);

        Assert.Equal("nil", world.GlobalString("A"));
        Assert.Equal("nil", world.GlobalString("B"));
        Assert.Empty(world.Errors);
    }

    [Fact]
    public void SpellInfoReturnsNameRankAndIcon()
    {
        var world = World("""
            local name, rank, icon = GetSpellInfo(14530100)
            S = name .. "|" .. rank .. "|" .. icon
            NONE = tostring(GetSpellInfo(1))
            """);

        Assert.Equal(@"Scroll||Interface\Icons\Scroll", world.GlobalString("S"));
        Assert.Equal("nil", world.GlobalString("NONE"));
    }

    [Fact]
    public void TheEnchantingDataSetOpensTheWorkbenchAndFillsBothPrefixes()
    {
        var data = MockGenerators.Enchanting();

        Assert.Equal("/coaworkbench", data.GetArray("startup")![0]!.GetValue<string>());
        var prefixes = data.GetArray("addonMessages")!.Select(m => m!["prefix"]!.GetValue<string>()).ToHashSet();
        Assert.Contains("COAAFX", prefixes);
        Assert.Contains("COADIS", prefixes);
        Assert.NotEmpty(data.GetArray("items")!);
    }
}
