using System.Text.Json.Nodes;
using MoonSharp.Interpreter;

namespace Runeforge.Sim;

/// <summary>
/// The game APIs a panel calls to read state: the unit, realm and client functions. They read <see cref="SimWorld.Data"/>
/// each time they are called, so changing the data and re-running a panel changes what it shows.
/// </summary>
internal static class ApiLibrary
{
    public static void Install(SimWorld world)
    {
        void Def(string name, Func<CallbackArguments, DynValue> body) =>
            world.Lua.Globals[name] = DynValue.NewCallback((_, args) => body(args), name);

        MockData D() => world.Data;
        DynValue Str(string? value) => value is null ? DynValue.Nil : DynValue.NewString(value);
        DynValue Num(double value) => DynValue.NewNumber(value);
        string Pl(string key, string fallback = "") => D().GetString("player." + key, fallback) ?? fallback;

        Def("SendAddonMessage", a =>
        {
            world.SentAddonMessages.Add(new SentAddonMessage(a[0].CastToString() ?? string.Empty, a[1].CastToString() ?? string.Empty,
                a[2].CastToString() ?? string.Empty, a.Count > 3 && !a[3].IsNil() ? a[3].CastToString() : null));
            return DynValue.Nil;
        });
        Def("UnitName", a => IsPlayer(a) ? Str(Pl("name", "Unknown")) : DynValue.Nil);
        Def("UnitClass", a => IsPlayer(a)
            ? DynValue.NewTuple(Str(Pretty(Pl("class", "WARRIOR"))), Str(Pl("class", "WARRIOR")))
            : DynValue.Nil);
        Def("UnitRace", a => IsPlayer(a) ? DynValue.NewTuple(Str(Pl("race", "Human")), Str(Pl("race", "Human"))) : DynValue.Nil);
        Def("UnitLevel", a => IsPlayer(a) ? Num(D().GetNumber("player.level", 1)) : DynValue.Nil);
        Def("UnitFactionGroup", a => IsPlayer(a) ? DynValue.NewTuple(Str(Pl("faction", "Alliance")), Str(Pl("faction", "Alliance"))) : DynValue.Nil);
        Def("UnitExists", a => DynValue.NewBoolean(IsPlayer(a)));
        Def("UnitIsPlayer", a => DynValue.NewBoolean(IsPlayer(a)));
        Def("UnitHealth", a => Num(D().GetNumber("player.health", 100)));
        Def("UnitHealthMax", a => Num(D().GetNumber("player.health", 100)));
        Def("UnitPower", a => Num(D().GetNumber("player.power", 100)));
        Def("UnitPowerMax", a => Num(D().GetNumber("player.power", 100)));
        Def("GetMoney", _ => Num(D().GetNumber("player.money")));
        Def("GetGuildInfo", a => IsPlayer(a)
            ? DynValue.NewTuple(Str(Pl("guild")), Str(Pl("guildRank")), Num(1))
            : DynValue.Nil);
        Def("GetRealmName", _ => Str(D().GetString("client.realmName") ?? Pl("realm")));
        Def("GetNormalizedRealmName", _ => Str((D().GetString("client.realmName") ?? Pl("realm")).Replace(" ", string.Empty)));
        Def("GetZoneText", _ => Str(Pl("zone")));
        Def("issecure", _ => DynValue.True);
        Def("InGlue", _ => DynValue.NewBoolean(world.InGlue));
        Def("GetLocale", _ => Str(D().GetString("client.locale", "enUS")));
        Def("GetBuildInfo", _ => DynValue.NewTuple(
            Str(D().GetString("client.version", "3.3.5")), Str(((int)D().GetNumber("client.build", 12340)).ToString()), Str("Jan 1 2010"), Num(30300)));
        Def("GetCVar", a => Str(D().GetString("client.cvars." + a[0].CastToString())));
        Def("SetCVar", a =>
        {
            D().Set("client.cvars." + a[0].CastToString(), JsonValue.Create(a[1].CastToString()));
            return DynValue.Nil;
        });
        Def("IsLoggedIn", _ => DynValue.NewBoolean(true));
        Def("IsAddOnLoaded", _ => DynValue.NewBoolean(false));

        Def("GetRealmCategories", _ =>
            DynValue.NewTuple([.. (D().GetArray("realms.categories") ?? []).Select(n => Str(n?.GetValue<string>()))]));
        Def("GetNumRealms", a => Num(RealmsIn(D(), a.Count > 0 && !a[0].IsNil() ? (int)a[0].CastToNumber()!.Value : 0).Count));
        Def("GetRealmInfo", a =>
        {
            var category = (int)(a[0].CastToNumber() ?? 0);
            var realms = RealmsIn(D(), category);
            var index = (int)(a[1].CastToNumber() ?? 0) - 1;
            if (index < 0 || index >= realms.Count || realms[index] is not JsonObject realm)
                return DynValue.Nil;

            string S(string k) => realm[k]?.GetValue<string>() ?? string.Empty;
            double N(string k) => MockData.AsNumber(realm[k]) ?? 0;
            bool B(string k) => realm[k] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
            if (category >= (D().GetArray("realms.categories")?.Count ?? 0))
            {
                var description = string.Join('!', S("name"), N("expansion"), N("gameMode"), S("image"), B("unlocked") ? "1" : "0",
                    N("page"), N("index"), N("descriptionSpell"));
                return DynValue.NewTuple(Str(description), Num(N("characters")));
            }

            return DynValue.NewTuple(Str(S("name")), Num(N("characters")), DynValue.NewBoolean(B("invalid")),
                DynValue.NewBoolean(B("offline")), DynValue.NewBoolean(B("isCurrent")), DynValue.NewBoolean(B("pvp")),
                DynValue.NewBoolean(B("rp")), Num(N("load")), DynValue.NewBoolean(B("locked")), Num(N("major")),
                Num(N("minor")), Num(N("revision")), Num(N("build")), Num(N("types")));
        });
        Def("RealmListUpdateRate", _ => Num(5));
        foreach (var quiet in new[] { "RequestRealmList", "CancelRealmListQuery", "RealmListDialogCancelled", "PlaySound", "PlaySoundFile" })
            Def(quiet, _ => DynValue.Nil);
    }

    private static bool IsPlayer(CallbackArguments args) =>
        args.Count == 0 || args[0].IsNil() || args[0].CastToString() is "player" or "target" or "mouseover" or "focus";

    private static string Pretty(string token) =>
        token.Length == 0 ? token : char.ToUpperInvariant(token[0]) + token[1..].ToLowerInvariant();

    private static List<JsonNode?> RealmsIn(MockData data, int category)
    {
        var all = data.GetArray("realms.list")?.ToList() ?? [];
        var categories = data.GetArray("realms.categories")?.Count ?? 0;
        if (category <= 0 || category >= categories)
            return all;

        return [.. all.Where(r => r is JsonObject o && MockData.AsNumber(o["category"]) == category)];
    }
}
