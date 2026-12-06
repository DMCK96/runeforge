using System.Text.Json;
using System.Text.Json.Nodes;

namespace Runeforge.Sim;

/// <summary>
/// The data a simulated panel reads: the player, realms, inventory and so on, as one JSON document. The API layer reads
/// it when a panel calls <c>UnitName</c>, <c>GetRealmInfo</c> and the rest, so editing it and re-running changes what the
/// panel shows.
/// </summary>
public sealed class MockData
{
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    public MockData(JsonObject? root = null)
    {
        Root = root ?? [];
    }

    public JsonObject Root { get; }

    public static MockData FromJson(string json) =>
        JsonNode.Parse(json) is JsonObject root ? new MockData(root) : throw new JsonException("The mock data must be a JSON object.");

    public string ToJson() => Root.ToJsonString(Pretty);

    /// <summary>The node at a dotted path such as <c>player.name</c> or <c>realms.list[0].name</c>, or null.</summary>
    public JsonNode? Get(string path)
    {
        JsonNode? at = Root;
        foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (at is null)
                return null;

            var bracket = part.IndexOf('[');
            var key = bracket < 0 ? part : part[..bracket];
            if (key.Length > 0)
                at = at is JsonObject obj && obj.TryGetPropertyValue(key, out var next) ? next : null;
            while (bracket >= 0 && at is not null)
            {
                var close = part.IndexOf(']', bracket);
                if (close < 0 || !int.TryParse(part[(bracket + 1)..close], out var index))
                    return null;
                at = at is JsonArray array && index >= 0 && index < array.Count ? array[index] : null;
                bracket = part.IndexOf('[', close);
            }
        }

        return at;
    }

    public string? GetString(string path, string? fallback = null) =>
        Get(path) is JsonValue value && value.TryGetValue<string>(out var text) ? text : fallback;

    public double GetNumber(string path, double fallback = 0) =>
        AsNumber(Get(path)) ?? fallback;

    public bool GetBool(string path, bool fallback = false) =>
        Get(path) is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : fallback;

    /// <summary>
    /// The number a node holds, whatever numeric type it was built with: values parsed from JSON and values set from code
    /// (an <c>int</c> stays an <c>int</c> inside a <see cref="JsonValue"/>) both convert.
    /// </summary>
    public static double? AsNumber(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.Number
            ? double.Parse(value.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture)
            : null;

    public JsonArray? GetArray(string path) => Get(path) as JsonArray;

    /// <summary>Sets the value at a dotted path, creating the objects on the way.</summary>
    public void Set(string path, JsonNode? value)
    {
        var parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var at = Root;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (at[parts[i]] is not JsonObject next)
                at[parts[i]] = next = [];
            at = next;
        }

        at[parts[^1]] = value;
    }
}
