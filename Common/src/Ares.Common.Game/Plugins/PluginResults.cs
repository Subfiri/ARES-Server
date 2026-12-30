using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ares.Common.Game.Plugins;

/// <summary>
/// What the plugins of a raid add to a player's result, for their halves in Host: a small JSON value for each plugin. The limits keep it from
/// ever standing in the way of the rest of the result.
/// </summary>
public static class PluginResults
{
    /// <summary>Most bytes of one plugin's value for one player.</summary>
    public const int MaximumBytes = 4096;

    /// <summary>Most bytes of all plugins' values for one player, with their ids.</summary>
    public const int MaximumPlayerBytes = 16384;

    // Far below what the servers read, which counts what is around the value too.
    private static readonly JsonDocumentOptions s_options = new() { MaxDepth = 32, AllowDuplicateProperties = false };

    /// <summary>Adds a plugin's value. What the plugin changes in <paramref name="value"/> later has no effect.</summary>
    /// <param name="results">The values so far, by plugin id.</param>
    /// <param name="plugin">The plugin's id.</param>
    /// <param name="value">Its value.</param>
    /// <exception cref="PluginException">The value is too large. Nothing is added.</exception>
    /// <exception cref="JsonException">The value is nested too deeply, or has two members of one name. Nothing is added.</exception>
    public static void Add(IDictionary<string, JsonElement> results, string plugin, JsonNode value)
    {
        ArgumentNullException.ThrowIfNull(results);
        ArgumentException.ThrowIfNullOrWhiteSpace(plugin);
        ArgumentNullException.ThrowIfNull(value);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(value);
        if (json.Length > MaximumBytes)
        {
            throw new PluginException($"the result for a player has {json.Length} bytes as JSON, and the most is {MaximumBytes}");
        }

        int others = results
            .Where(result => !string.Equals(result.Key, plugin, StringComparison.Ordinal))
            .Sum(result => Size(result.Key, Encoding.UTF8.GetByteCount(result.Value.GetRawText())));
        if (others + Size(plugin, json.Length) > MaximumPlayerBytes)
        {
            throw new PluginException($"the results of all plugins for a player have more than {MaximumPlayerBytes} bytes as JSON");
        }

        using JsonDocument document = JsonDocument.Parse(json, s_options);
        results[plugin] = document.RootElement.Clone();
    }

    private static int Size(string plugin, int value) => Encoding.UTF8.GetByteCount(plugin) + value;
}
