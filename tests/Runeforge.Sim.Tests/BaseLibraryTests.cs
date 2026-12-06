using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

/// <summary>The 5.1 and WoW base library every panel's Lua expects to find.</summary>
public class BaseLibraryTests
{
    private static SimWorld World() => new();

    private static string Eval(SimWorld world, string expression)
    {
        Assert.True(world.Run($"RESULT = tostring({expression})"), string.Join("; ", world.Errors));
        return world.GlobalString("RESULT")!;
    }

    [Fact]
    public void StrsplitSplitsOnAnyDelimiterCharacterAndHonoursThePieceLimit()
    {
        var world = World();

        Assert.Equal("a|b|c", Eval(world, "table.concat({strsplit(',;', 'a,b;c')}, '|')"));
        Assert.Equal("a|b;c", Eval(world, "table.concat({strsplit(',;', 'a,b;c', 2)}, '|')"));
        Assert.Equal("only", Eval(world, "strsplit(',', 'only')"));
    }

    [Fact]
    public void StrjoinAndStrtrimBehaveAsInTheClient()
    {
        var world = World();

        Assert.Equal("1-2-x", Eval(world, "strjoin('-', 1, 2, 'x')"));
        Assert.Equal("hi", Eval(world, "strtrim('  hi \\n')"));
        Assert.Equal("hi  ", Eval(world, "strtrim('xxhi  ', 'x')"));
    }

    [Fact]
    public void TableAndStringAliasesExist()
    {
        var world = World();

        Assert.Equal("3", Eval(world, "(function() local t = {} tinsert(t, 1) tinsert(t, 2) tinsert(t, 3) return #t end)()"));
        Assert.Equal("3", Eval(world, "tremove({1, 2, 3})"));
        Assert.Equal("5", Eval(world, "strlen('hello')"));
        Assert.Equal("HELLO", Eval(world, "strupper('hello')"));
        Assert.Equal("2", Eval(world, "(select('#', unpack({1, 2})))"));
        Assert.Equal("3", Eval(world, "table.getn({1, 2, 3})"));
        Assert.Equal("7", Eval(world, "max(3, 7, 5)"));
        Assert.Equal("002", Eval(world, "format('%03d', 2)"));
    }

    [Fact]
    public void WipeEmptiesATableInPlaceAndReturnsIt()
    {
        var world = World();

        Assert.Equal("0|true", Eval(world, "(function() local t = {1, 2, a = 3} local r = wipe(t) return #t .. '|' .. tostring(r == t and next(t) == nil) end)()"));
    }

    [Fact]
    public void MixinCopiesFieldsAndCreateFromMixinMakesANewObject()
    {
        var world = World();
        world.Run("""
            local A = { Hello = function(self) return 'hi ' .. self.name end }
            local B = { Bye = function(self) return 'bye' end }
            obj = CreateFromMixin(A, B)
            obj.name = 'x'
            SAME = tostring(Mixin({}, A) ~= A)
            """);

        Assert.True(world.Run("R1 = obj:Hello() R2 = obj:Bye()"));
        Assert.Equal("hi x", world.GlobalString("R1"));
        Assert.Equal("bye", world.GlobalString("R2"));
        Assert.Equal("true", world.GlobalString("SAME"));
    }

    [Fact]
    public void BitLibraryIsAvailableAsBit()
    {
        var world = World();

        Assert.Equal("4", Eval(world, "bit.band(6, 5)"));
        Assert.Equal("7", Eval(world, "bit.bor(6, 5)"));
        Assert.Equal("3", Eval(world, "bit.bxor(6, 5)"));
        Assert.Equal("8", Eval(world, "bit.lshift(1, 3)"));
    }

    [Fact]
    public void GetTimeFollowsTheManualClock()
    {
        var world = World();

        Assert.Equal("0", Eval(world, "GetTime()"));
        world.Advance(2.5);
        Assert.Equal("2.5", Eval(world, "GetTime()"));
    }

    [Fact]
    public void PrintGoesToTheConsole()
    {
        var world = World();

        world.Run("print('a', 1, nil, true)");

        Assert.Equal(["a\t1\tnil\ttrue"], world.Output);
    }

    [Fact]
    public void AnErrorIsCollectedWithItsMessageAndDoesNotThrow()
    {
        var world = World();

        var ok = world.Run("error('boom')", "bad.lua");

        Assert.False(ok);
        Assert.Contains(world.Errors, e => e.Contains("boom") && e.Contains("bad.lua"));
    }

    [Fact]
    public void ASyntaxErrorIsCollectedToo()
    {
        var world = World();

        Assert.False(world.Run("this is not lua", "syntax.lua"));
        Assert.Single(world.Errors);
    }

    [Fact]
    public void SecurecallRunsTheFunctionAndSwallowsNothing()
    {
        var world = World();

        Assert.Equal("5", Eval(world, "securecall(function(a, b) return a + b end, 2, 3)"));
    }
}
