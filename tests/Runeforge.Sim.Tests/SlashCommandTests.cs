using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>Slash commands registered through SLASH_KEYn and SlashCmdList, and startup actions from the mock data.</summary>
public class SlashCommandTests
{
    private static SimWorld WithCommand()
    {
        var world = new SimWorld(null, SimProfile.Ascension);
        Assert.True(world.Run("""
            SLASH_COAWORKBENCH1 = "/coaworkbench"
            SLASH_COAWORKBENCH2 = "/cwb"
            SlashCmdList = SlashCmdList or {}
            SlashCmdList["COAWORKBENCH"] = function(rest) RAN = (RAN or "") .. "[" .. rest .. "]" end
            """), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void ACommandRunsWithTheRestOfTheLine()
    {
        var world = WithCommand();

        Assert.True(world.RunSlashCommand("/coaworkbench dissolve now"));
        Assert.True(world.RunSlashCommand("/cwb"));

        Assert.Equal("[dissolve now][]", world.GlobalString("RAN"));
    }

    [Fact]
    public void SlashCommandsMatchCaseInsensitively()
    {
        var world = WithCommand();

        Assert.True(world.RunSlashCommand("/CoAWorkbench"));

        Assert.Equal("[]", world.GlobalString("RAN"));
    }

    [Fact]
    public void AnUnknownCommandIsReportedNotThrown()
    {
        var world = WithCommand();

        Assert.False(world.RunSlashCommand("/nothing"));

        Assert.Contains(world.Errors, e => e.Contains("/nothing"));
    }

    [Fact]
    public void StartupRunsSlashCommandsAndLuaInOrder()
    {
        var world = WithCommand();
        world.Data = MockData.FromJson("""{"startup":["/coaworkbench a","AFTER = RAN .. '!'"]}""");

        world.RunStartup();

        Assert.Equal("[a]!", world.GlobalString("AFTER"));
    }
}
