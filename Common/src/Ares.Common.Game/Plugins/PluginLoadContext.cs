using System.Reflection;
using System.Runtime.Loader;

namespace Ares.Common.Game.Plugins;

/// <summary>
/// Where the DLLs of one plugin are loaded. The server's own assemblies always win, whatever version the plugin brings: a second copy of one
/// would make its types different from the server's. Everything else comes from the plugin's folder, so two plugins can use different versions of a library.
/// </summary>
/// <param name="id">The plugin's id.</param>
/// <param name="path">The plugin's DLL.</param>
internal sealed class PluginLoadContext(string id, string path) : AssemblyLoadContext($"plugin {id}")
{
    private readonly AssemblyDependencyResolver _resolver = new(path);

    /// <inheritdoc />
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        ArgumentNullException.ThrowIfNull(assemblyName);

        // Translations are looked for next to the assembly they belong to.
        if (!string.IsNullOrEmpty(assemblyName.CultureName))
        {
            return null;
        }

        try
        {
            // By name only: a plugin may ask for another version than the server's.
            return Default.LoadFromAssemblyName(new AssemblyName(assemblyName.Name!));
        }
        catch (FileNotFoundException)
        {
            return _resolver.ResolveAssemblyToPath(assemblyName) is { } own ? LoadFromAssemblyPath(own) : null;
        }
    }

    /// <inheritdoc />
    protected override nint LoadUnmanagedDll(string unmanagedDllName) =>
        _resolver.ResolveUnmanagedDllToPath(unmanagedDllName) is { } own ? LoadUnmanagedDllFromPath(own) : 0;
}
