using System.Globalization;
using System.Text.Json.Nodes;
using MoonSharp.Interpreter;

namespace Runeforge.Sim;

/// <summary>
/// The bag, equipment, item and spell queries a panel makes, answered from the mock data: <c>items</c>, <c>bags</c>,
/// <c>equipped</c> and <c>spells</c>. An entry the data does not list behaves like an item the client has not cached yet.
/// </summary>
internal static class ItemApi
{
    private static readonly string[] QualityColours = ["9d9d9d", "ffffff", "1eff00", "0070dd", "a335ee", "ff8000", "e6cc80", "e6cc80"];

    public static void Install(SimWorld world)
    {
        void Def(string name, Func<CallbackArguments, DynValue> body) =>
            world.Lua.Globals[name] = DynValue.NewCallback((_, args) => body(args), name);

        Def("GetContainerNumSlots", a => DynValue.NewNumber(Bag(world, a[0])?.Count ?? 0));
        Def("GetContainerItemLink", a => Link(world, SlotEntry(Bag(world, a[0]), a[1])));
        Def("GetInventoryItemLink", a =>
        {
            if (!string.Equals(a[0].CastToString(), "player", StringComparison.OrdinalIgnoreCase))
                return DynValue.Nil;
            var slot = a[1].CastToNumber();
            return slot is null ? DynValue.Nil : Link(world, MockData.AsNumber(world.Data.Get($"equipped.{(int)slot}")));
        });
        Def("GetItemInfo", a =>
        {
            if (Item(world, EntryOf(a[0])) is not { } item)
                return DynValue.Nil;

            return DynValue.NewTuple(Text(item, "name"), Link(world, MockData.AsNumber(item["entry"])), Num(item, "quality"),
                Num(item, "itemLevel"), Num(item, "requiredLevel"), DynValue.NewString(string.Empty), DynValue.NewString(string.Empty),
                DynValue.NewNumber(1), Text(item, "equipLoc"), Text(item, "icon"), DynValue.NewNumber(0));
        });
        Def("GetItemIcon", a => Item(world, EntryOf(a[0])) is { } item ? Text(item, "icon") : DynValue.Nil);
        Def("SetPortraitToTexture", a =>
        {
            if (world.ObjectOf(a[0]) is { Kind: SimKind.Texture } texture)
            {
                texture.Texture = a[1].CastToString();
                world.Touch();
            }

            return DynValue.Nil;
        });
        Def("GetSpellInfo", a =>
        {
            var id = a[0].CastToNumber();
            var spell = (world.Data.GetArray("spells") ?? []).OfType<JsonObject>().FirstOrDefault(s => MockData.AsNumber(s["id"]) == id);
            return spell is null
                ? DynValue.Nil
                : DynValue.NewTuple(Text(spell, "name"), DynValue.NewString(string.Empty), Text(spell, "icon"),
                    DynValue.NewNumber(0), DynValue.NewNumber(0), DynValue.NewNumber(0));
        });
    }

    private static JsonArray? Bag(SimWorld world, DynValue bag) =>
        bag.CastToNumber() is { } index ? world.Data.Get($"bags.{(int)index}") as JsonArray : null;

    private static double? SlotEntry(JsonArray? bag, DynValue slot)
    {
        var index = (int)(slot.CastToNumber() ?? 0) - 1;
        return bag is null || index < 0 || index >= bag.Count ? null : MockData.AsNumber(bag[index]);
    }

    private static double? EntryOf(DynValue value)
    {
        if (value.Type == DataType.Number)
            return value.Number;

        var text = value.CastToString();
        if (text is null)
            return null;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return number;

        var match = System.Text.RegularExpressions.Regex.Match(text, @"item:(\d+)");
        return match.Success ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private static JsonObject? Item(SimWorld world, double? entry) =>
        entry is null or 0
            ? null
            : (world.Data.GetArray("items") ?? []).OfType<JsonObject>().FirstOrDefault(i => MockData.AsNumber(i["entry"]) == entry);

    private static DynValue Link(SimWorld world, double? entry)
    {
        if (Item(world, entry) is not { } item)
            return DynValue.Nil;

        var quality = (int)(MockData.AsNumber(item["quality"]) ?? 1);
        var colour = QualityColours[Math.Clamp(quality, 0, QualityColours.Length - 1)];
        var name = item["name"]?.GetValue<string>() ?? string.Empty;
        return DynValue.NewString($"|cff{colour}|Hitem:{(int)entry!.Value}:0:0:0:0:0:0:0:0|h[{name}]|h|r");
    }

    private static DynValue Text(JsonObject node, string key) =>
        node[key] is JsonValue value && value.TryGetValue<string>(out var text) ? DynValue.NewString(text) : DynValue.Nil;

    private static DynValue Num(JsonObject node, string key) => DynValue.NewNumber(MockData.AsNumber(node[key]) ?? 0);
}
