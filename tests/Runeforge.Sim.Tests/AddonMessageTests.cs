using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>Addon messages: the server's replies come in as CHAT_MSG_ADDON, and what the panel sends is recorded.</summary>
public class AddonMessageTests
{
    private static SimWorld World(string json)
    {
        var world = new SimWorld(null, SimProfile.Ascension) { Data = MockData.FromJson(json) };
        Assert.True(world.Run("""
            GOT = ""
            local f = CreateFrame("Frame")
            f:RegisterEvent("CHAT_MSG_ADDON")
            f:SetScript("OnEvent", function(_, event, prefix, message, channel, sender)
              GOT = GOT .. prefix .. "|" .. message .. "|" .. channel .. "|" .. sender .. ";"
            end)
            """), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void MockMessagesAreDeliveredInOrderFromThePlayer()
    {
        var world = World("""
            {"player":{"name":"Fenwick"},
             "addonMessages":[{"prefix":"COAAFX","message":"BEGIN"},{"prefix":"COAAFX","message":"HOLD 12 3"}]}
            """);

        world.DeliverAddonMessages();

        Assert.Equal("COAAFX|BEGIN|WHISPER|Fenwick;COAAFX|HOLD 12 3|WHISPER|Fenwick;", world.GlobalString("GOT"));
    }

    [Fact]
    public void MessagesForAnotherPrefixAreDeliveredAndIgnored()
    {
        var world = World("""{"player":{"name":"A"},"addonMessages":[{"prefix":"OTHER","message":"x"}]}""");

        world.DeliverAddonMessages();

        Assert.Empty(world.Errors);
        Assert.Equal("OTHER|x|WHISPER|A;", world.GlobalString("GOT"));
    }

    [Fact]
    public void MessagesThePanelSendsAreRecorded()
    {
        var world = new SimWorld(null, SimProfile.Ascension);

        Assert.True(world.Run("""SendAddonMessage("COAAFX", "LIST", "WHISPER", UnitName("player"))"""), string.Join("; ", world.Errors));

        var sent = Assert.Single(world.SentAddonMessages);
        Assert.Equal(new SentAddonMessage("COAAFX", "LIST", "WHISPER", world.Data.GetString("player.name")), sent);
    }

    [Fact]
    public void NoMessagesIsNotAnError()
    {
        var world = World("""{"player":{"name":"A"}}""");

        world.DeliverAddonMessages();

        Assert.Empty(world.Errors);
        Assert.Equal("", world.GlobalString("GOT"));
    }
}
