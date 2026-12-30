using System.Text.Json.Nodes;
using Ares.Common.Game.Content;

namespace Ares.Common.Game.Plugins;

/// <summary>
/// The copies of the plugins that the servers load their code from, each with the operator's settings merged into its own. Replacing a plugin
/// while Host runs therefore changes nothing before the next start.
/// </summary>
public static class PluginCopies
{
    /// <summary>The folder of the operator's changes that holds the settings of plugins, one file <c>&lt;id&gt;.json</c> each.</summary>
    public const string ChangesFolder = "plugins";

    /// <summary>Copies the plugins when one of them has code. Without code nothing is copied, and the plugins stay where they are.</summary>
    /// <param name="plugins">The installed plugins.</param>
    /// <param name="changes">The operator's changes, or null for none.</param>
    /// <param name="directory">The folder for the copies. It is deleted and written anew.</param>
    /// <returns>The plugins to run.</returns>
    /// <exception cref="PluginException">The copies cannot be written.</exception>
    /// <exception cref="AresContentException">The operator's settings do not fit a plugin.</exception>
    public static InstalledPlugins Write(InstalledPlugins plugins, ContentLayer? changes, string directory)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }

            Dictionary<string, string> changed = ChangesOf(plugins, changes);
            return plugins.On.Any(plugin => plugin.Manifest.HasCode || changed.ContainsKey(plugin.Manifest.Id))
                ? plugins with { On = [.. plugins.On.Select(plugin => Copy(plugin, changes, changed.GetValueOrDefault(plugin.Manifest.Id), directory))] }
                : plugins;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new PluginException($"Cannot copy the plugins to {directory}: {error.Message}", error);
        }
    }

    // The operator's settings files by the id of their plugin. The settings of a plugin that is off may stay.
    private static Dictionary<string, string> ChangesOf(InstalledPlugins plugins, ContentLayer? changes)
    {
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        if (changes is null || Path.Combine(changes.Directory, ChangesFolder) is not { } folder || !Directory.Exists(folder))
        {
            return files;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string id = Path.ChangeExtension(Path.GetRelativePath(folder, file), null);
            InstalledPlugin? plugin = plugins.On.FirstOrDefault(plugin => plugin.Manifest.Id == id);
            if (plugin is null && !plugins.Off.Contains(id))
            {
                throw new AresContentException($"{changes.Name}: {file}: no plugin {id} is installed. A file in this folder has the id of the plugin whose settings it changes.");
            }

            if (plugin is not null && !File.Exists(Path.Combine(plugin.Directory, InstalledPlugin.SettingsFile)))
            {
                throw new AresContentException($"{changes.Name}: {file}: the plugin {id} has no settings ({InstalledPlugin.SettingsFile}).");
            }

            files.Add(id, file);
        }

        return files;
    }

    private static InstalledPlugin Copy(InstalledPlugin plugin, ContentLayer? changes, string? changed, string directory)
    {
        string copy = Path.Combine(directory, plugin.Manifest.Id);
        foreach (string file in Directory.EnumerateFiles(plugin.Directory, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(copy, Path.GetRelativePath(plugin.Directory, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return plugin with { Directory = copy, ChangedSettings = changed is null ? 0 : MergeSettings(plugin, changes!, changed, copy) };
    }

    // Merges the operator's settings over the plugin's into its copy, and counts them.
    private static int MergeSettings(InstalledPlugin plugin, ContentLayer changes, string file, string copy)
    {
        string shipped = Path.Combine(plugin.Directory, InstalledPlugin.SettingsFile);
        if (ContentLayers.Read(shipped, problem => new AresContentException($"plugin {plugin.Manifest.Id}: {shipped}: {problem}")) is not JsonObject settings)
        {
            throw new AresContentException($"plugin {plugin.Manifest.Id}: {shipped}: must be an object with a member for each setting");
        }

        if (ContentLayers.Read(file, problem => Invalid("", problem)) is not JsonObject own)
        {
            throw Invalid("", "must be an object with the settings to change");
        }

        // The plugin's file has every setting, so one that is not there is a mistake or belongs to another version.
        if (own.FirstOrDefault(setting => !settings.ContainsKey(setting.Key)).Key is { } unknown)
        {
            throw Invalid(unknown, $"the plugin {plugin.Manifest.Id} {plugin.Manifest.Version} has no such setting");
        }

        ContentMerge merge = new(ContentLists.Of(InstalledPlugin.SettingsFile), Invalid);
        JsonNode? merged = merge.Apply(settings, own);
        File.WriteAllText(Path.Combine(copy, InstalledPlugin.SettingsFile), merged!.ToJsonString());
        return merge.Changes;

        AresContentException Invalid(string place, string problem) => new($"{changes.Name}: {file}: {(place.Length == 0 ? "" : $"{place}: ")}{problem}");
    }
}
