using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Plugins;

namespace Ares.Common.Tests;

public sealed class PluginResultsEdgeTests
{
    [Fact]
    public void Add_clones_value_and_isolates_later_mutations()
    {
        Dictionary<string, JsonElement> results = new(StringComparer.Ordinal);
        JsonObject payload = new() { ["score"] = 10 };

        PluginResults.Add(results, "plugin-a", payload);
        payload["score"] = 999;

        Assert.Equal(10, results["plugin-a"].GetProperty("score").GetInt32());
    }

    [Fact]
    public void Add_rejects_null_or_blank_arguments()
    {
        Dictionary<string, JsonElement> results = new(StringComparer.Ordinal);
        JsonObject payload = new();

        Assert.Throws<ArgumentNullException>(() => PluginResults.Add(null!, "plugin-a", payload));
        Assert.Throws<ArgumentNullException>(() => PluginResults.Add(results, null!, payload));
        Assert.Throws<ArgumentException>(() => PluginResults.Add(results, "", payload));
        Assert.Throws<ArgumentException>(() => PluginResults.Add(results, "   ", payload));
        Assert.Throws<ArgumentNullException>(() => PluginResults.Add(results, "plugin-a", null!));
    }

    [Fact]
    public void Add_rejects_single_value_exceeding_maximum_bytes()
    {
        Dictionary<string, JsonElement> results = new(StringComparer.Ordinal);
        JsonValue oversized = JsonValue.Create(new string('x', PluginResults.MaximumBytes))!;

        Assert.Throws<PluginException>(() => PluginResults.Add(results, "plugin-a", oversized));
        Assert.Empty(results);
    }

    [Fact]
    public void Add_replacing_existing_plugin_entry_does_not_double_count_previous_size()
    {
        Dictionary<string, JsonElement> results = new(StringComparer.Ordinal);
        JsonValue chunk = JsonValue.Create(new string('a', 4000))!;

        // 4 entries of ~4002 bytes each + 2-byte ids => ~16016 bytes, under 16384.
        PluginResults.Add(results, "p1", chunk);
        PluginResults.Add(results, "p2", chunk);
        PluginResults.Add(results, "p3", chunk);
        PluginResults.Add(results, "p4", chunk);

        // Replacing p1 with another ~4002 byte value stays under MaximumPlayerBytes.
        JsonValue replacement = JsonValue.Create(new string('b', 4000))!;
        PluginResults.Add(results, "p1", replacement);

        Assert.Equal(new string('b', 4000), results["p1"].GetString());

        // Adding a fifth plugin exceeds MaximumPlayerBytes.
        Assert.Throws<PluginException>(() => PluginResults.Add(results, "p5", JsonValue.Create(new string('c', 500))!));
        Assert.False(results.ContainsKey("p5"));
    }

    [Fact]
    public void Add_rejects_excessive_nesting_depth()
    {
        Dictionary<string, JsonElement> results = new(StringComparer.Ordinal);
        JsonNode deep = new JsonObject();
        JsonNode current = deep;
        for (int i = 0; i < 40; i++)
        {
            JsonObject next = new();
            current.AsObject()["n"] = next;
            current = next;
        }

        Assert.ThrowsAny<JsonException>(() => PluginResults.Add(results, "deep-plugin", deep));
        Assert.Empty(results);
    }
}
