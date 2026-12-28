using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ares.Common.Game.Plugins;
using Ares.Host.Services.Persistence;

namespace Ares.Host.Services.Plugins;

/// <summary>The data of one plugin in Host's database.</summary>
/// <param name="plugin">The plugin's id.</param>
/// <param name="database">Host's database.</param>
public sealed class PluginStore(string plugin, HostDatabase database) : IPluginStore
{
    /// <summary>Most bytes of one value, as JSON.</summary>
    public const int MaximumBytes = 262144;

    private const int MaximumKeyLength = 100;

    private static readonly JsonSerializerOptions s_options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <inheritdoc />
    public T? Read<T>(string key)
        where T : class
    {
        CheckKey(key);
        return Decode<T>(database.ReadPluginData(plugin, key), $"\"{key}\"");
    }

    /// <inheritdoc />
    public void Write<T>(string key, T? value)
        where T : class
    {
        CheckKey(key);
        database.WritePluginData(plugin, key, Encode(value, $"\"{key}\""));
    }

    /// <inheritdoc />
    public T? ReadPlayer<T>(long userId)
        where T : class => Decode<T>(database.ReadPluginPlayerData(plugin, userId), $"player {userId}");

    /// <inheritdoc />
    public void WritePlayer<T>(long userId, T? value)
        where T : class
    {
        if (!database.WritePluginPlayerData(plugin, userId, Encode(value, $"player {userId}")))
        {
            throw new PluginException($"cannot store data for player {userId}: there is no such account");
        }
    }

    private static void CheckKey(string key)
    {
        if (key is not { Length: > 0 and <= MaximumKeyLength } || !key.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_'))
        {
            throw new PluginException($"cannot store data under \"{key}\": a key has 1 to {MaximumKeyLength} letters, digits, dots, hyphens and underscores");
        }
    }

    private static string? Encode<T>(T? value, string what)
        where T : class
    {
        if (value is null)
        {
            return null;
        }

        string json = JsonSerializer.Serialize(value, s_options);
        return Encoding.UTF8.GetByteCount(json) is var bytes and > MaximumBytes
            ? throw new PluginException($"cannot store the data for {what}: it has {bytes} bytes as JSON, and the most is {MaximumBytes}")
            : json;
    }

    private static T? Decode<T>(string? json, string what)
        where T : class
    {
        try
        {
            return json is null ? null : JsonSerializer.Deserialize<T>(json, s_options);
        }
        catch (JsonException error)
        {
            throw new PluginException($"the stored data for {what} does not fit {typeof(T).Name}: {error.Message}", error);
        }
    }
}
