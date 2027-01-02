using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Ares.Common.Game.Plugins;

/// <summary>The installed plugins cannot be used; the message names the plugin and tells the operator why.</summary>
public sealed class PluginException : Exception
{
    /// <summary>Creates the exception.</summary>
    public PluginException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with the failure that caused it.</summary>
    public PluginException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary><c>plugin.json</c>: what a plugin is, and which other plugins it needs or does not work with.</summary>
/// <param name="Id">Its id, which is the name of its folder too.</param>
/// <param name="Name">What operators read.</param>
/// <param name="Version">Its version, in whatever form its author likes.</param>
/// <param name="Hooks">The hook level its code needs (<see cref="HookLevel"/>); null when it has no code.</param>
/// <param name="Host">The DLL in its folder that Host loads, or the source file or folder of source files to make it from; null for none.</param>
/// <param name="Raid">The same for every Raid.</param>
/// <param name="Requires">Ids of the plugins it does not work without. They load before it.</param>
/// <param name="After">Ids of plugins that load before it when they are installed.</param>
/// <param name="Incompatible">Ids of plugins it does not work with.</param>
public sealed partial record PluginManifest(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("hooks")] int? Hooks = null,
    [property: JsonPropertyName("host")] string? Host = null,
    [property: JsonPropertyName("raid")] string? Raid = null,
    [property: JsonPropertyName("requires")] IReadOnlyList<string>? Requires = null,
    [property: JsonPropertyName("after")] IReadOnlyList<string>? After = null,
    [property: JsonPropertyName("incompatible")] IReadOnlyList<string>? Incompatible = null)
{
    /// <summary>The name of the file in a plugin's folder.</summary>
    public const string FileName = "plugin.json";

    /// <summary>What the names of source files end with.</summary>
    public const string SourceExtension = ".cs";

    /// <summary>The level of this ARES's hooks. It goes up when hooks are added; released hooks do not change.</summary>
    public const int HookLevel = 4;

    private static readonly JsonSerializerOptions s_options = new()
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Whether the plugin has code, which can do everything the server can.</summary>
    [JsonIgnore]
    public bool HasCode => Host is not null || Raid is not null;

    /// <summary>Whether Host has to compile some of its code.</summary>
    [JsonIgnore]
    public bool HasSource => IsSource(Host) || IsSource(Raid);

    /// <summary>Whether <see cref="Host"/> or <see cref="Raid"/> names source code instead of a DLL.</summary>
    /// <param name="half">One of the two.</param>
    public static bool IsSource([NotNullWhen(true)] string? half) => half is not null && !half.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the manifest of the plugin in <paramref name="directory"/>.</summary>
    /// <exception cref="PluginException">There is none, or it is malformed.</exception>
    internal static PluginManifest Read(string directory)
    {
        string folder = Path.GetFileName(directory);
        string path = Path.Combine(directory, FileName);
        if (!File.Exists(path))
        {
            throw new PluginException($"plugin {folder}: {directory} has no {FileName}. Every folder in the plugins folder is a plugin.");
        }

        PluginManifest manifest;
        try
        {
            using Stream stream = File.OpenRead(path);
            manifest = JsonSerializer.Deserialize<PluginManifest>(stream, s_options) ?? throw new PluginException($"plugin {folder}: {path} is empty (null).");
        }
        catch (JsonException error)
        {
            throw new PluginException($"plugin {folder}: {path} is not a manifest this ARES understands: {error.Message}", error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new PluginException($"plugin {folder}: cannot read {path}: {error.Message}", error);
        }

        if (!IdPattern().IsMatch(manifest.Id) || manifest.Id != folder)
        {
            throw new PluginException($"plugin {folder}: the id in {path} is \"{manifest.Id}\". It must be the name of the folder, "
                + "in lowercase letters, digits and hyphens.");
        }

        IEnumerable<string?> others = [.. manifest.Requires ?? [], .. manifest.After ?? [], .. manifest.Incompatible ?? []];
        if (string.IsNullOrWhiteSpace(manifest.Name) || string.IsNullOrWhiteSpace(manifest.Version) || others.Any(string.IsNullOrWhiteSpace))
        {
            throw new PluginException($"plugin {folder}: {path} needs a name and a version, and only ids in its lists.");
        }

        manifest.CheckCode(directory);
        return manifest;
    }

    private void CheckCode(string directory)
    {
        if (Hooks > HookLevel)
        {
            throw new PluginException($"plugin {Id} needs hook level {Hooks}, and this ARES has {HookLevel}. Update ARES, or use an older version of the plugin.");
        }

        if (HasCode && Hooks is null or < 1)
        {
            throw new PluginException($"plugin {Id}: a plugin with code needs \"hooks\" in {FileName}, the hook level it was made for (this ARES has {HookLevel}).");
        }

        CheckHalf("host", Host);
        CheckHalf("raid", Raid);
        return;

        void CheckHalf(string member, string? name)
        {
            if (name is null)
            {
                return;
            }

            // Only what is right in the folder: both kinds of separators are refused on every system.
            if (name is "" or "." or ".." || name.IndexOfAny(['/', '\\', ':']) >= 0)
            {
                throw new PluginException($"plugin {Id}: \"{member}\" in {FileName} is \"{name}\". It must be the name of a DLL, of a {SourceExtension} file or of a folder "
                    + $"with {SourceExtension} files, in the plugin's own folder.");
            }

            string path = Path.Combine(directory, name);
            bool isFile = !IsSource(name) || name.EndsWith(SourceExtension, StringComparison.OrdinalIgnoreCase);
            if (!(isFile ? File.Exists(path) : Directory.Exists(path)))
            {
                throw new PluginException($"plugin {Id}: {directory} has no {(isFile ? "" : "folder ")}{name}, which {FileName} names as \"{member}\".");
            }
        }
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex IdPattern();
}
