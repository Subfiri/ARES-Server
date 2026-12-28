using System.Reflection;
using System.Runtime.CompilerServices;
using Ares.Common.Game.Plugins;
using HarmonyLib;

namespace Ares.Raid.World.Plugins;

/// <summary>
/// The Harmony patches of plugins. Only methods that are called for a plugin with patches name a type of Harmony, so a raid without such a
/// plugin never loads it.
/// </summary>
internal static class PluginPatches
{
    /// <summary>Whether a plugin uses Harmony.</summary>
    /// <param name="plugin">The loaded plugin.</param>
    public static bool Has(RaidPlugin plugin) => plugin.GetType().Assembly.GetReferencedAssemblies().Any(used => used.Name == HarmonyUse.AssemblyName);

    /// <summary>Applies the patch classes of a plugin (<c>[HarmonyPatch]</c>).</summary>
    /// <param name="plugin">A plugin that uses Harmony.</param>
    /// <exception cref="PluginException">A patch does not fit, for example because its method is gone.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Apply(RaidPlugin plugin)
    {
        Harmony harmony = new(plugin.Plugin.Id);
        foreach (Type patch in plugin.GetType().Assembly.GetTypes().Where(type => HarmonyMethodExtensions.GetFromType(type).Count > 0))
        {
            try
            {
                harmony.CreateClassProcessor(patch).Patch();
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // Harmony does not say which method it looked for.
                HarmonyMethod target = HarmonyMethodExtensions.GetMergedFromType(patch);
                string method = target.declaringType is { } type ? $" ({type.Name}.{target.methodName ?? target.methodType.ToString()})" : "";
                throw new PluginException($"plugin {plugin.Plugin.Id}: the patch {patch.FullName}{method} does not fit this version of ARES: {error.GetBaseException().Message}", error);
            }
        }
    }

    /// <summary>What is patched now, by the plugins' patch classes or by their own code.</summary>
    /// <param name="plugins">The loaded plugins.</param>
    /// <returns>The id of each plugin that patches, and the methods.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IEnumerable<(string Plugin, string Methods)> List(IEnumerable<RaidPlugin> plugins)
    {
        // By the DLL a patch comes from: a plugin that patches in its own code chooses the name Harmony knows it by.
        Dictionary<Assembly, string> ids = plugins.ToDictionary(plugin => plugin.GetType().Assembly, plugin => plugin.Plugin.Id);
        return Harmony.GetAllPatchedMethods().SelectMany(method => PatchesOf(method).Select(patch =>
                (Plugin: ids.GetValueOrDefault(patch.PatchMethod.Module.Assembly, patch.owner), Method: $"{method.DeclaringType?.FullName}.{method.Name}")))
            .GroupBy(patched => patched.Plugin, patched => patched.Method)
            .Select(patched => (patched.Key, string.Join(", ", patched.Distinct().Order(StringComparer.Ordinal))));
    }

    private static IEnumerable<Patch> PatchesOf(MethodBase method) =>
        Harmony.GetPatchInfo(method) is { } patches ? [.. patches.Prefixes, .. patches.Postfixes, .. patches.Transpilers, .. patches.Finalizers] : [];
}
