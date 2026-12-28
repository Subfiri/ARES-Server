using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Ares.Common.Game.Plugins;

/// <summary>
/// Finds the plugins that change methods of ARES with Harmony, by what their DLLs refer to and without loading them. ARES-Raid brings Harmony
/// along. Host does not: .NET drops a patch when it optimizes the patched method again, and only a process that starts with that turned off
/// keeps all of them. Host can start a raid that way, but not itself.
/// </summary>
public static class HarmonyUse
{
    /// <summary>The name of Harmony's assembly.</summary>
    public const string AssemblyName = "0Harmony";

    /// <summary>Whether a plugin patches in raids: it has a DLL for them, and a DLL in its folder uses Harmony.</summary>
    /// <param name="plugin">The plugin.</param>
    public static bool InRaids(InstalledPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        return plugin.Manifest.Raid is not null && Directory.EnumerateFiles(plugin.Directory, "*.dll", SearchOption.AllDirectories).Any(In);
    }

    /// <summary>Whether a DLL uses Harmony. One that is not of .NET, or damaged, does not.</summary>
    /// <param name="dll">Its path.</param>
    public static bool In(string dll)
    {
        try
        {
            using PEReader file = new(File.OpenRead(dll));
            if (!file.HasMetadata)
            {
                return false;
            }

            MetadataReader reader = file.GetMetadataReader();
            return reader.AssemblyReferences.Any(handle => reader.StringComparer.Equals(reader.GetAssemblyReference(handle).Name, AssemblyName));
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }
}
