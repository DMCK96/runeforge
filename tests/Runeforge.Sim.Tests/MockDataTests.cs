using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>The mock data store, its generators and the APIs that read it.</summary>
public class MockDataTests
{
    [Fact]
    public void PathsReadAndWriteNestedValuesAndArrays()
    {
        var data = MockData.FromJson("""{"a":{"b":[{"c":5},{"c":"x"}]},"flag":true}""");

        Assert.Equal(5, data.GetNumber("a.b[0].c"));
        Assert.Equal("x", data.GetString("a.b[1].c"));
        Assert.True(data.GetBool("flag"));
        Assert.Null(data.Get("a.b[9]"));
        data.Set("new.deep.value", System.Text.Json.Nodes.JsonValue.Create("hi"));
        Assert.Equal("hi", data.GetString("new.deep.value"));
    }

    [Fact]
    public void TheJsonRoundTrips()
    {
        var data = MockGenerators.Default(7);

        var again = MockData.FromJson(data.ToJson());

        Assert.Equal(data.GetString("player.name"), again.GetString("player.name"));
        Assert.Equal(6, again.GetArray("realms.list")!.Count);
    }

    [Fact]
    public void GeneratorsAreDeterministicPerSeedAndVaryAcrossSeeds()
    {
        Assert.Equal(MockGenerators.Default(3).ToJson(), MockGenerators.Default(3).ToJson());
        Assert.NotEqual(MockGenerators.Default(3).ToJson(), MockGenerators.Default(4).ToJson());
    }

    [Fact]
    public void ThePlayerApisReadTheData()
    {
        var world = new SimWorld();
        world.Data = MockData.FromJson("""{"player":{"name":"Zed","class":"MAGE","race":"Gnome","level":70,"faction":"Alliance","money":1234,"guild":"G"},"client":{"locale":"deDE","realmName":"R"}}""");

        Assert.True(world.Run("""
            NAME = UnitName('player')
            CLASS, TOKEN = UnitClass('player')
            LEVEL = UnitLevel('player')
            FACTION = UnitFactionGroup('player')
            MONEY = GetMoney()
            GUILD = GetGuildInfo('player')
            LOCALE = GetLocale()
            REALM = GetRealmName()
            OTHER = tostring(UnitName('party1'))
            """), string.Join("; ", world.Errors));

        Assert.Equal("Zed", world.GlobalString("NAME"));
        Assert.Equal("Mage", world.GlobalString("CLASS"));
        Assert.Equal("MAGE", world.GlobalString("TOKEN"));
        Assert.Equal("70", world.GlobalString("LEVEL"));
        Assert.Equal("Alliance", world.GlobalString("FACTION"));
        Assert.Equal("1234", world.GlobalString("MONEY"));
        Assert.Equal("G", world.GlobalString("GUILD"));
        Assert.Equal("deDE", world.GlobalString("LOCALE"));
        Assert.Equal("R", world.GlobalString("REALM"));
        Assert.Equal("nil", world.GlobalString("OTHER"));
    }

    [Fact]
    public void ChangingTheDataChangesWhatThePanelSeesWithoutReinstallingAnything()
    {
        var world = new SimWorld();
        world.Data.Set("player.name", System.Text.Json.Nodes.JsonValue.Create("First"));
        world.Run("A = UnitName('player')");
        world.Data.Set("player.name", System.Text.Json.Nodes.JsonValue.Create("Second"));
        world.Run("B = UnitName('player')");

        Assert.Equal("First", world.GlobalString("A"));
        Assert.Equal("Second", world.GlobalString("B"));
    }

    [Fact]
    public void TheRealmApisServeCategoriesAndRealms()
    {
        var world = new SimWorld();
        world.Data = MockData.FromJson("""
            {"realms":{"categories":["One","Two","All"],"list":[
              {"name":"A","characters":2,"isCurrent":true,"pvp":true,"load":1,"major":3,"minor":3,"revision":5,"build":12340,"category":1},
              {"name":"B","characters":0,"offline":true,"category":2},
              {"name":"C","characters":4,"category":1}]}}
            """);

        Assert.True(world.Run("""
            N = select('#', GetRealmCategories())
            C1 = GetNumRealms(1) C2 = GetNumRealms(2) ALL = GetNumRealms(3)
            name, chars, invalid, offline, isCurrent, pvp = GetRealmInfo(1, 1)
            R = name .. chars .. tostring(isCurrent) .. tostring(pvp)
            NAME3 = GetRealmInfo(3, 3)
            NONE = tostring(GetRealmInfo(1, 9))
            """), string.Join("; ", world.Errors));

        Assert.Equal("3", world.GlobalString("N"));
        Assert.Equal("2", world.GlobalString("C1"));
        Assert.Equal("1", world.GlobalString("C2"));
        Assert.Equal("3", world.GlobalString("ALL"));
        Assert.Equal("A2truetrue", world.GlobalString("R"));
        Assert.StartsWith("C!", world.GlobalString("NAME3"));
        Assert.Equal("nil", world.GlobalString("NONE"));
    }

    [Fact]
    public void TheLastRealmCategoryDescribesEachRealmAsABangSeparatedString()
    {
        var world = new SimWorld();
        world.Data = MockData.FromJson("""
            {"realms":{"categories":["One","All"],"list":[
              {"name":"A","characters":2,"category":1,"expansion":2,"gameMode":1,"image":"Art","unlocked":true,"page":3,"index":4,"descriptionSpell":9}]}}
            """);

        Assert.True(world.Run("INFO, CHARS = GetRealmInfo(2, 1)"), string.Join("; ", world.Errors));

        Assert.Equal("A!2!1!Art!1!3!4!9", world.GlobalString("INFO"));
        Assert.Equal("2", world.GlobalString("CHARS"));
    }

    [Fact]
    public void GlobalsInTheMockDataBecomeLuaGlobals()
    {
        var world = new SimWorld();
        world.Data = MockData.FromJson("""{"globals":{"EXPANSION1":"Burning","LEVEL_CAP":80,"FLAG":true}}""");

        world.ApplyDataGlobals();

        Assert.True(world.Run("S = EXPANSION1 .. LEVEL_CAP .. tostring(FLAG)"), string.Join("; ", world.Errors));
        Assert.Equal("Burning80true", world.GlobalString("S"));
    }

    [Fact]
    public void NumbersSetFromCodeReadTheSameAsNumbersParsedFromJson()
    {
        var world = new SimWorld();
        var data = new MockData();
        data.Root["realms"] = new System.Text.Json.Nodes.JsonObject
        {
            ["categories"] = new System.Text.Json.Nodes.JsonArray("One", "All"),
            ["list"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject
            {
                ["name"] = "A", ["characters"] = 7, ["category"] = 1, ["expansion"] = 2, ["gameMode"] = 1, ["image"] = "Art",
                ["unlocked"] = true, ["page"] = 3, ["index"] = 4, ["descriptionSpell"] = 0,
            }),
        };
        data.Root["player"] = new System.Text.Json.Nodes.JsonObject { ["level"] = 60 };
        world.Data = data;

        Assert.True(world.Run("INFO, CHARS = GetRealmInfo(2, 1) NAME, TABCHARS = GetRealmInfo(1, 1) N = GetNumRealms(1)"), string.Join("; ", world.Errors));

        Assert.Equal("A!2!1!Art!1!3!4!0", world.GlobalString("INFO"));
        Assert.Equal("7", world.GlobalString("CHARS"));
        Assert.Equal("7", world.GlobalString("TABCHARS"));
        Assert.Equal("1", world.GlobalString("N"));
        Assert.Equal(60, data.GetNumber("player.level"));
    }
}
