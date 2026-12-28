using System.Reflection;
using Ares.Common.Logging;

namespace Ares.Common.Game.Plugins;

/// <summary>Loads the code of the plugins.</summary>
public static class PluginLoader
{
    // Of the things a plugin misses, how many an error names.
    private const int MostNamed = 5;

    /// <summary>Loads the DLLs of the plugins for one server and creates the plugin in each.</summary>
    /// <typeparam name="TPlugin">What a plugin's class extends on this server.</typeparam>
    /// <param name="plugins">The plugins to run.</param>
    /// <param name="dll">The DLL a plugin has for this server, or null for none.</param>
    /// <param name="log">The server's log.</param>
    /// <param name="watch">Watches the calls into the plugins.</param>
    /// <returns>The plugins that have one, in load order.</returns>
    /// <exception cref="PluginException">A plugin cannot be loaded.</exception>
    public static IReadOnlyList<TPlugin> Load<TPlugin>(InstalledPlugins plugins, Func<PluginManifest, string?> dll, JsonEventLog log, PluginWatch watch)
        where TPlugin : AresPlugin
    {
        ArgumentNullException.ThrowIfNull(plugins);
        ArgumentNullException.ThrowIfNull(dll);
        ArgumentNullException.ThrowIfNull(watch);
        List<TPlugin> loaded = [];
        foreach (InstalledPlugin plugin in plugins.On)
        {
            if (dll(plugin.Manifest) is not { } file)
            {
                continue;
            }

            TPlugin code = Create<TPlugin>(plugin, file, watch);
            code.Plugin = new PluginContext(plugin, log);
            loaded.Add(code);
        }

        return loaded;
    }

    private static TPlugin Create<TPlugin>(InstalledPlugin plugin, string dll, PluginWatch watch)
        where TPlugin : AresPlugin
    {
        string id = plugin.Manifest.Id;
        if (PluginManifest.IsSource(dll))
        {
            throw new PluginException($"plugin {id}: {dll} is source code. Only Host compiles it, for itself and for the raids it starts.");
        }

        int call = watch.Enter(id, "constructor");
        try
        {
            string path = Path.GetFullPath(Path.Combine(plugin.Directory, dll));
            PluginLoadContext context = new(id, path);
            Assembly assembly = context.LoadFromAssemblyPath(path);
            if (PluginReferences.Missing(context, assembly) is { Count: > 0 } missing)
            {
                throw new PluginException($"plugin {id}: {dll} was made for another version of ARES, or for the other server. It uses what is not here: "
                    + string.Join(", ", missing.Take(MostNamed)) + (missing.Count > MostNamed ? $" and {missing.Count - MostNamed} more" : "")
                    + ". Get a version of the plugin for this ARES, or turn it off with plugins-off.");
            }

            Type[] classes = [.. assembly.GetTypes().Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(TPlugin)))];
            return classes is [var only]
                ? (TPlugin)Activator.CreateInstance(only)!
                : throw new PluginException($"plugin {id}: {dll} needs exactly one class that extends {typeof(TPlugin).Name}, and has {classes.Length}.");
        }
        catch (TargetInvocationException error) when (error.InnerException is { } thrown)
        {
            throw Threw(id, "its constructor", thrown);
        }
        catch (Exception error) when (error is ReflectionTypeLoadException or BadImageFormatException or IOException or MissingMemberException or TypeLoadException
            or InvalidOperationException)
        {
            string reason = error is ReflectionTypeLoadException { LoaderExceptions: [{ } first, ..] } ? first.Message : error.Message;
            throw new PluginException($"plugin {id}: cannot load {dll}, which may be made for another version of ARES: {reason}", error);
        }
        finally
        {
            watch.Exit(call);
        }
    }

    /// <summary>The error for a plugin that threw while the server started.</summary>
    /// <param name="id">The plugin's id.</param>
    /// <param name="where">What threw.</param>
    /// <param name="thrown">What it threw. A <see cref="PluginException"/> is how a plugin refuses to start, so its message is enough.</param>
    public static PluginException Threw(string id, string where, Exception thrown)
    {
        ArgumentNullException.ThrowIfNull(thrown);
        return new PluginException(thrown is PluginException ? $"plugin {id}: {thrown.Message}"
            : $"plugin {id}: {where} threw {thrown.GetType().Name}: {thrown.Message}{Environment.NewLine}{thrown.StackTrace}", thrown);
    }
}
