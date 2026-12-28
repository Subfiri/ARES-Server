using Ares.Common.Game.Content;

namespace Ares.Common.Game.Plugins;

/// <summary>A plugin that is on.</summary>
/// <param name="Manifest">What it is.</param>
/// <param name="Directory">Its folder.</param>
public sealed record InstalledPlugin(PluginManifest Manifest, string Directory)
{
    /// <summary>The name of the file with its settings.</summary>
    public const string SettingsFile = "settings.json";

    private const string ContentFolder = "content";

    /// <summary>Its changes to the content.</summary>
    public ContentLayer Content => new($"plugin {Manifest.Id}", Path.Combine(Directory, ContentFolder));

    /// <summary>How many of its settings the operator changed.</summary>
    public int ChangedSettings { get; init; }
}

/// <summary>The plugins of a server. Every folder in the plugins folder is one, and is on unless the operator turned it off.</summary>
/// <param name="On">The plugins that are on, in load order: what a plugin requires or comes after loads before it, then by id.</param>
/// <param name="Off">The ids of the installed plugins the operator turned off.</param>
public sealed record InstalledPlugins(IReadOnlyList<InstalledPlugin> On, IReadOnlyList<string> Off)
{
    /// <summary>Finds, checks and orders the plugins.</summary>
    /// <param name="directory">The plugins folder; none when null or missing.</param>
    /// <param name="off">Ids of the plugins to leave out. Nothing of theirs is read.</param>
    /// <exception cref="PluginException">A plugin cannot be used, or the plugins do not fit together.</exception>
    public static InstalledPlugins Load(string? directory, IReadOnlyList<string> off)
    {
        ArgumentNullException.ThrowIfNull(off);
        // Folders with a dot in front are not the operator's: version control and file managers make them.
        string[] folders = Directory.Exists(directory)
            ? [.. Directory.GetDirectories(directory).Where(folder => !Path.GetFileName(folder).StartsWith('.')).Order(StringComparer.Ordinal)]
            : [];
        if (off.FirstOrDefault(id => folders.All(folder => Path.GetFileName(folder) != id)) is { } unknown)
        {
            throw new PluginException($"plugins-off names {unknown}, which is not installed.");
        }

        Dictionary<string, InstalledPlugin> plugins = folders.Where(folder => !off.Contains(Path.GetFileName(folder), StringComparer.Ordinal))
            .Select(folder => new InstalledPlugin(PluginManifest.Read(folder), folder)).ToDictionary(plugin => plugin.Manifest.Id, StringComparer.Ordinal);
        foreach (PluginManifest manifest in plugins.Values.Select(plugin => plugin.Manifest))
        {
            if ((manifest.Requires ?? []).FirstOrDefault(id => !plugins.ContainsKey(id)) is { } missing)
            {
                throw new PluginException($"plugin {manifest.Id} requires the plugin {missing}, which is {(off.Contains(missing) ? "turned off (plugins-off)" : "not installed")}.");
            }

            if ((manifest.Incompatible ?? []).FirstOrDefault(plugins.ContainsKey) is { } incompatible)
            {
                throw new PluginException($"plugin {manifest.Id} does not work with the plugin {incompatible}. Remove one of them or add it to plugins-off.");
            }
        }

        return new InstalledPlugins(InLoadOrder(plugins), [.. off.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
    }

    private static List<InstalledPlugin> InLoadOrder(Dictionary<string, InstalledPlugin> plugins)
    {
        List<InstalledPlugin> ordered = [];
        SortedDictionary<string, InstalledPlugin> waiting = new(plugins, StringComparer.Ordinal);
        while (waiting.Count > 0)
        {
            InstalledPlugin next = waiting.Values.FirstOrDefault(plugin => !Before(plugin.Manifest).Any(waiting.ContainsKey))
                ?? throw new PluginException($"The plugins {string.Join(", ", waiting.Keys)} cannot be put in order: some of them load after each other (requires, after).");
            ordered.Add(next);
            waiting.Remove(next.Manifest.Id);
        }

        return ordered;
    }

    private static IEnumerable<string> Before(PluginManifest manifest) => (manifest.Requires ?? []).Concat(manifest.After ?? []);
}
