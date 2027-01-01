using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host.Services.Plugins;

/// <summary>A console command of a plugin.</summary>
/// <param name="Plugin">The plugin's id.</param>
/// <param name="Command">The command. What it throws is logged and does not reach the console.</param>
public sealed record PluginCommand(string Plugin, ConsoleCommand Command);

/// <summary>The code of the plugins in Host: calls each hook on the plugins that override it.</summary>
public sealed class HostPlugins
{
    private readonly IReadOnlyList<HostPlugin> _plugins;
    private readonly PluginFailures _failures;
    private readonly PluginWatch _watch;
    private readonly PluginHook<HostPlugin> _changeFreeLoadout;
    private readonly PluginHook<HostPlugin> _changeSettledInventory;
    private readonly PluginHook<HostPlugin> _changeTrialRank;

    /// <summary>Creates the hooks.</summary>
    /// <param name="plugins">The loaded plugins, in load order.</param>
    /// <param name="log">Host's log.</param>
    /// <param name="watch">Watches the calls into the plugins; null for one of its own.</param>
    public HostPlugins(IReadOnlyList<HostPlugin> plugins, JsonEventLog log, PluginWatch? watch = null)
    {
        _plugins = plugins;
        _failures = new PluginFailures(log);
        _watch = watch ?? new PluginWatch(log);
        _changeFreeLoadout = new PluginHook<HostPlugin>(nameof(HostPlugin.ChangeFreeLoadout), plugins, _failures, _watch);
        _changeSettledInventory = new PluginHook<HostPlugin>(nameof(HostPlugin.ChangeSettledInventory), plugins, _failures, _watch);
        _changeTrialRank = new PluginHook<HostPlugin>(nameof(HostPlugin.ChangeTrialRank), plugins, _failures, _watch);
    }

    /// <summary>The commands of the plugins, once they are started.</summary>
    public IReadOnlyList<PluginCommand> Commands { get; private set; } = [];

    /// <summary>The methods each plugin patches in raids, by its id. The check of the plugins for raids finds them out.</summary>
    public IReadOnlyDictionary<string, string> RaidPatches { get; set; } = ReadOnlyDictionary<string, string>.Empty;

    /// <summary>Loads the Host DLLs of the plugins.</summary>
    /// <param name="plugins">The plugins to run.</param>
    /// <param name="log">Host's log.</param>
    /// <exception cref="PluginException">A plugin cannot be loaded.</exception>
    public static HostPlugins Load(InstalledPlugins plugins, JsonEventLog log)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        if (plugins.On.FirstOrDefault(plugin => plugin.Manifest.Host is { } dll && HarmonyUse.In(Path.Combine(plugin.Directory, dll))) is { } patches)
        {
            throw new PluginException($"plugin {patches.Manifest.Id}: {patches.Manifest.Host} uses Harmony, which works only in the DLL for raids. In Host, patches would stop working while it runs.");
        }

        PluginWatch watch = new(log);
        return new HostPlugins(PluginLoader.Load<HostPlugin>(plugins, manifest => manifest.Host, log, watch), log, watch);
    }

    /// <summary>Tells the plugins that Host is ready, and reads their commands.</summary>
    /// <param name="services">Host's services.</param>
    /// <param name="store">Gives the plugin with an id its place in Host's database.</param>
    /// <exception cref="PluginException">A plugin threw.</exception>
    public void Start(IServiceProvider services, Func<string, IPluginStore> store)
    {
        ArgumentNullException.ThrowIfNull(store);
        List<PluginCommand> commands = [];
        foreach (HostPlugin plugin in _plugins)
        {
            plugin.Store = store(plugin.Plugin.Id);
            string at = nameof(HostPlugin.OnStarted);
            int call = _watch.Enter(plugin.Plugin.Id, at);
            try
            {
                plugin.OnStarted(services);
                at = nameof(HostPlugin.Commands);
                commands.AddRange(plugin.Commands.Select(command => new PluginCommand(plugin.Plugin.Id, Guarded(plugin, command))));
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                throw PluginLoader.Threw(plugin.Plugin.Id, at, error);
            }
            finally
            {
                _watch.Exit(call);
            }
        }

        Commands = commands;
    }

    /// <summary>Has the plugins change a free loadout (<see cref="HostPlugin.ChangeFreeLoadout"/>).</summary>
    public PlayerLoadoutState ChangeFreeLoadout(PlayerLoadoutState loadout, DateTimeOffset now) =>
        _changeFreeLoadout.Change(loadout, now, static (plugin, loadout, now) => plugin.ChangeFreeLoadout(loadout, now));

    /// <summary>Has the plugins change a rank in the Trials (<see cref="HostPlugin.ChangeTrialRank"/>).</summary>
    public TrialRankState ChangeTrialRank(TrialRankState rank, TrialRankChange change) =>
        _changeTrialRank.Change(rank, change, static (plugin, rank, change) => plugin.ChangeTrialRank(rank, change));

    /// <summary>Has the plugins change what a player owns after a raid (<see cref="HostPlugin.ChangeSettledInventory"/>).</summary>
    /// <param name="inventory">The inventory with the raid's result in it.</param>
    /// <param name="result">The result.</param>
    /// <param name="complete">
    /// Makes an inventory that Host can save of the one a plugin returned. When it throws, the plugin's change is left out like one of a plugin
    /// that threw.
    /// </param>
    /// <returns>The inventory to save.</returns>
    public PlayerInventory ChangeSettledInventory(PlayerInventory inventory, RaidResult result, Func<PlayerInventory, PlayerInventory> complete)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (_changeSettledInventory.IsUnused)
        {
            return inventory;
        }

        // Each plugin gets only what its own half sent.
        return _changeSettledInventory.Change(inventory, (Result: result with { Plugins = null }, FromRaid: result.Plugins, Complete: complete), static (plugin, inventory, with) =>
        {
            JsonNode? fromRaid = with.FromRaid is { } values && values.TryGetValue(plugin.Plugin.Id, out JsonElement value) ? value.Deserialize<JsonNode>() : null;
            PlayerInventory changed = plugin.ChangeSettledInventory(inventory, with.Result, fromRaid);

            // Plugins may be compiled without null checks.
            ArgumentNullException.ThrowIfNull(changed);
            return ReferenceEquals(changed, inventory) ? changed : with.Complete(changed);
        });
    }

    // The console runs a command, and completes one, under its lock: an exception there would end the console.
    private ConsoleCommand Guarded(HostPlugin plugin, ConsoleCommand command)
    {
        return command with
        {
            Run = (words, line, reply) => Try(() =>
            {
                command.Run(words, line, reply);
                return true;
            }, () =>
            {
                reply($"The command of the plugin {plugin.Plugin.Id} failed. Host's log says why.");
                return false;
            }),
            Complete = command.Complete is { } complete ? preceding => Try(() => [.. complete(preceding)], () => (IReadOnlyList<string>)[]) : null,
            Describe = command.Describe is { } describe ? (preceding, name) => Try(() => describe(preceding, name), () => null) : null,
        };

        T Try<T>(Func<T> run, Func<T> failed)
        {
            int call = _watch.Enter(plugin.Plugin.Id, command.Name);
            try
            {
                return run();
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                _failures.Add(plugin, command.Name, error);
                return failed();
            }
            finally
            {
                _watch.Exit(call);
            }
        }
    }
}
