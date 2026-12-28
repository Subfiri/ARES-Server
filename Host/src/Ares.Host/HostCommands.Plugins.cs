using Ares.Common.Game.Plugins;
using Ares.Common.Terminal;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    // The plugins command: lists what is loaded, in load order.
    private ConsoleCommand Plugins => new("plugins",
    [
        "plugins  List the plugins in load order (a later one wins), and the ones that are off",
    ], (_, _, reply) =>
    {
        if (Services?.Plugins is not { } plugins || (plugins.On.Count == 0 && plugins.Off.Count == 0))
        {
            reply("No plugins are installed.");
            return;
        }

        reply($"{plugins.On.Count} plugin(s) loaded, {plugins.Off.Count} off:");
        foreach (PluginManifest manifest in plugins.On.Select(plugin => plugin.Manifest))
        {
            reply($"  {manifest.Id}: {manifest.Name} {manifest.Version}{(manifest.HasCode ? " (runs code)" : "")}");
            if (Services.RaidPatches?.GetValueOrDefault(manifest.Id) is { } methods)
            {
                reply($"    changes in raids: {methods}");
            }
        }

        foreach (string id in plugins.Off)
        {
            reply($"  {id}: off (plugins-off)");
        }
    }, MaximumWords: 1);
}
