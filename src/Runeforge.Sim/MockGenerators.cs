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
