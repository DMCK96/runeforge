using System.Text.Json.Nodes;

namespace Runeforge.Sim;

/// <summary>Produces coherent mock data from a seed, so a panel can be shown quickly and the same data reproduced.</summary>
public static class MockGenerators
{
    private static readonly string[] Classes =
        ["WARRIOR", "PALADIN", "HUNTER", "ROGUE", "PRIEST", "DEATHKNIGHT", "SHAMAN", "MAGE", "WARLOCK", "DRUID"];

    private static readonly string[] Names =
        ["Aeris", "Brannoc", "Caelith", "Dorvak", "Elowen", "Fenwick", "Garrosh", "Halvard", "Isolde", "Jorund", "Kestrel", "Lyra"];

    private static readonly string[] Races = ["Human", "Orc", "Dwarf", "NightElf", "Undead", "Tauren", "Gnome", "Troll", "BloodElf", "Draenei"];

    private static readonly string[] RealmNames =
        ["Conquest of Azeroth", "Bronzebeard", "Area 52", "Elune", "Sirus", "Warcraft Reborn", "Feral", "Painforge", "Zenith", "Ember"];

    /// <summary>A full default data set: a player, a realm list and client settings.</summary>
    public static MockData Default(int seed = 1)
    {
        var random = new Random(seed);
        var data = new MockData();
        data.Root["player"] = Player(random);
        data.Root["realms"] = new JsonObject
        {
            ["categories"] = new JsonArray("Conquest of Azeroth", "Other", "All"),
            ["list"] = Realms(random, 6),
        };
        data.Root["globals"] = new JsonObject
        {
            ["EXPANSION0"] = "Classic",
            ["EXPANSION1"] = "The Burning Crusade",
            ["EXPANSION2"] = "Wrath of the Lich King",
            ["EXPANSION3"] = "Cataclysm",
            ["GAMEMODE0"] = "Conquest of Azeroth",
            ["GAMEMODE1"] = "Classic",
            ["GAMEMODE2"] = "Hardcore",
        };
        data.Root["client"] = new JsonObject
        {
            ["locale"] = "enUS",
            ["build"] = 12340,
            ["version"] = "3.3.5",
            ["realmName"] = "Conquest of Azeroth",
            ["cvars"] = new JsonObject { ["realmList"] = "logon.example.net", ["uiScale"] = "1" },
        };
        return data;
    }

    /// <summary>
    /// Data for the CoA Enchanting window (Workbench, Dissolve and Ledger): items in the backpack and worn, Aether Dust
    /// and Enchanting Vellum, and the server replies the window parses (<c>COAAFX</c> and <c>COADIS</c>), in the formats of
    /// coa-server's <c>CoAAffixWindow.lua</c> and <c>CoADissolveWindow.lua</c>. Item names and enchant ids are mock values.
    /// </summary>
    public static MockData Enchanting(int seed = 1)
    {
        var random = new Random(seed);
        var data = Default(seed);
        (int Entry, string Name, int Quality, string Icon, string EquipLoc)[] gear =
        [
            (90001, "Runed Greatsword", 4, @"Interface\Icons\INV_Sword_39", "INVTYPE_2HWEAPON"),
            (90002, "Embroidered Mantle", 3, @"Interface\Icons\INV_Shoulder_02", "INVTYPE_SHOULDER"),
            (90003, "Gnarled Staff", 3, @"Interface\Icons\INV_Staff_08", "INVTYPE_2HWEAPON"),
            (90004, "Scaled Leggings", 2, @"Interface\Icons\INV_Pants_03", "INVTYPE_LEGS"),
            (90005, "Signet of the Tide", 4, @"Interface\Icons\INV_Jewelry_Ring_15", "INVTYPE_FINGER"),
            (90006, "Wolfhide Boots", 2, @"Interface\Icons\INV_Boots_05", "INVTYPE_FEET"),
        ];
        var items = new JsonArray();
        foreach (var item in gear)
        {
            items.Add(new JsonObject
            {
                ["entry"] = item.Entry, ["name"] = item.Name, ["quality"] = item.Quality, ["itemLevel"] = 50 + random.Next(30),
                ["requiredLevel"] = 45 + random.Next(15), ["icon"] = item.Icon, ["equipLoc"] = item.EquipLoc,
            });
        }

        items.Add(new JsonObject { ["entry"] = 14520000, ["name"] = "Aether Dust", ["quality"] = 1, ["itemLevel"] = 1, ["requiredLevel"] = 0, ["icon"] = @"Interface\Icons\INV_Enchant_DustArcane", ["equipLoc"] = "" });
        items.Add(new JsonObject { ["entry"] = 14520002, ["name"] = "Enchanting Vellum", ["quality"] = 1, ["itemLevel"] = 1, ["requiredLevel"] = 0, ["icon"] = @"Interface\Icons\INV_Inscription_Parchment", ["equipLoc"] = "" });
        data.Root["items"] = items;
        data.Root["bags"] = new JsonObject { ["0"] = new JsonArray(90001, 90002, 0, 90003, 90004, 14520000, 14520002, 0) };
        data.Root["equipped"] = new JsonObject { ["11"] = 90005, ["8"] = 90006 };
        data.Root["spells"] = new JsonArray(
            new JsonObject { ["id"] = 14530101, ["name"] = "Searing Edge", ["icon"] = @"Interface\Icons\Spell_Fire_Flametounge" },
            new JsonObject { ["id"] = 14530102, ["name"] = "Tidal Ward", ["icon"] = @"Interface\Icons\Spell_Frost_FrostWard" },
            new JsonObject { ["id"] = 14530103, ["name"] = "Hunter's Focus", ["icon"] = @"Interface\Icons\Ability_Hunter_Focusfire" });
        data.Root["startup"] = new JsonArray("/coaworkbench");
        data.Root["tabs"] = new JsonArray(
            new JsonObject { ["id"] = "workbench", ["name"] = "Workbench", ["startup"] = new JsonArray("CoAEnchanting.Show(\"workbench\")") },
            new JsonObject { ["id"] = "dissolve", ["name"] = "Dissolve", ["startup"] = new JsonArray("CoAEnchanting.Show(\"dissolve\")") },
            new JsonObject { ["id"] = "ledger", ["name"] = "Ledger", ["startup"] = new JsonArray("CoAEnchanting.Show(\"ledger\")") });

        var messages = new JsonArray();
        void Add(string prefix, string message) => messages.Add(new JsonObject { ["prefix"] = prefix, ["message"] = message });
        Add("COAAFX", "BEGIN");
        Add("COAAFX", "ITEM bag:0:1 90001 4 1:14530101:5:1:1,2:14530102:5:1:0 Runed Greatsword");
        Add("COAAFX", "ITEM bag:0:2 90002 3 1:14530103:3:1:1 Embroidered Mantle");
        Add("COAAFX", "HOLD 42 3");
        Add("COAAFX", "END");
        Add("COAAFX", "NAME 14530101 14530101 60 1 Searing Edge");
        Add("COAAFX", "NAME 14530102 14530102 55 2 Tidal Ward");
        Add("COAAFX", "NAME 14530103 14530103 50 3 Hunter's Focus");
        Add("COADIS", "MARK bag:0:1 pays");
        Add("COADIS", "MARK bag:0:2 pays");
        Add("COADIS", "MARK bag:0:4 pays");
        Add("COADIS", "LEDGER_RESET");
        Add("COADIS", "LEDGER 1:3:90003:Gnarled Staff;2:2:90004:Scaled Leggings");
        Add("COADIS", "TOTALS 4:12 7:9 32:15");
        data.Root["addonMessages"] = messages;
        return data;
    }

    /// <summary>A player character: name, class, race, level, faction, guild, money and realm.</summary>
    public static JsonObject Player(Random random, string? className = null)
    {
        var cls = className ?? Classes[random.Next(Classes.Length)];
        var race = Races[random.Next(Races.Length)];
        var horde = race is "Orc" or "Undead" or "Tauren" or "Troll" or "BloodElf";
        return new JsonObject
        {
            ["name"] = Names[random.Next(Names.Length)],
            ["class"] = cls,
            ["race"] = race,
            ["level"] = 80,
            ["faction"] = horde ? "Horde" : "Alliance",
            ["guild"] = "Mocked Guild",
            ["guildRank"] = "Member",
            ["money"] = random.Next(10_000, 9_000_000),
            ["realm"] = "Conquest of Azeroth",
            ["zone"] = "Dalaran",
            ["health"] = 25_000,
            ["power"] = 18_000,
        };
    }

    /// <summary>A list of realms with populations, character counts and flags.</summary>
    public static JsonArray Realms(Random random, int count)
    {
        var list = new JsonArray();
        for (var i = 0; i < count; i++)
        {
            list.Add(new JsonObject
            {
                ["name"] = RealmNames[i % RealmNames.Length],
                ["characters"] = random.Next(0, 9),
                ["invalid"] = false,
                ["offline"] = i == count - 1 && count > 2,
                ["isCurrent"] = i == 0,
                ["pvp"] = random.Next(2) == 0,
                ["rp"] = false,
                ["load"] = random.Next(0, 4),
                ["locked"] = false,
                ["major"] = 3,
                ["minor"] = 3,
                ["revision"] = 5,
                ["build"] = 12340,
                ["types"] = 0,
                ["category"] = i < 3 ? 1 : 2,
                ["expansion"] = i % 3,
                ["gameMode"] = i % 3,
                ["image"] = "Default",
                ["unlocked"] = true,
                ["page"] = Math.Min(i / 2 + 1, 3),
                ["index"] = i % 2 + 1,
                ["descriptionSpell"] = 0,
            });
        }

        return list;
    }
}
