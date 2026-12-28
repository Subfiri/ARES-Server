using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Ares.Common.Logging;

namespace Ares.Common.Game.Plugins;

/// <summary>What a loaded plugin works with.</summary>
/// <param name="plugin">The copy of the plugin the server runs.</param>
/// <param name="log">The server's log.</param>
internal sealed class PluginContext(InstalledPlugin plugin, JsonEventLog log) : IPluginContext
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter() },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly ConcurrentDictionary<Type, object> _settings = new();

    /// <inheritdoc />
    public string Id => plugin.Manifest.Id;

    /// <inheritdoc />
    public void Log(string message) => log.Write(new JsonObject { ["plugin"] = Id, ["plugin_message"] = message });

    /// <inheritdoc />
    public T Settings<T>()
        where T : class => (T)_settings.GetOrAdd(typeof(T), _ => Read<T>());

    private T Read<T>()
        where T : class
    {
        try
        {
            using Stream stream = File.OpenRead(Path.Combine(plugin.Directory, InstalledPlugin.SettingsFile));
            return JsonSerializer.Deserialize<T>(stream, s_options) ?? throw new PluginException($"{InstalledPlugin.SettingsFile} is empty (null).");
        }
        catch (JsonException error)
        {
            string changed = plugin.ChangedSettings > 0 ? $" with the changes in {PluginCopies.ChangesFolder}/{Id}.json" : "";
            throw new PluginException($"{InstalledPlugin.SettingsFile}{changed} does not fit the plugin: {error.Message}", error);
        }
        catch (IOException error)
        {
            throw new PluginException($"cannot read its {InstalledPlugin.SettingsFile}: {error.Message}", error);
        }
    }
}
