using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;

namespace Ares.Raid.World.Plugins;

/// <summary>The code of the plugins in a raid: calls each hook on the plugins that override it.</summary>
public sealed class RaidPlugins
{
    private readonly IReadOnlyList<RaidPlugin> _plugins;
    private readonly JsonEventLog _log;
    private readonly PluginWatch _watch;
    private readonly PluginHook<RaidPlugin> _raidStarted;
    private readonly PluginHook<RaidPlugin> _tick;
    private readonly PluginHook<RaidPlugin> _canHurt;
    private readonly PluginHook<RaidPlugin> _canArcTarget;
    private readonly PluginHook<RaidPlugin> _canArcTargetArc;
    private readonly PluginHook<RaidPlugin> _shouldArcFlee;
    private readonly PluginHook<RaidPlugin> _damageMultiplier;
    private readonly PluginHook<RaidPlugin> _arcDamageMultiplier;
    private readonly PluginHook<RaidPlugin> _changeLootRules;
    private readonly PluginHook<RaidPlugin> _playerDied;
    private readonly PluginHook<RaidPlugin> _arcDamaged;
    private readonly PluginHook<RaidPlugin> _resultFor;

    // Whether a plugin uses Harmony.
    private bool _patches;

    /// <summary>Creates the hooks.</summary>
    /// <param name="plugins">The loaded plugins, in load order.</param>
    /// <param name="log">The server's log.</param>
    /// <param name="watch">Watches the calls into the plugins; null for one of its own.</param>
    public RaidPlugins(IReadOnlyList<RaidPlugin> plugins, JsonEventLog log, PluginWatch? watch = null)
    {
        _plugins = plugins;
        _log = log;
        _watch = watch ?? new PluginWatch(log);
        PluginFailures failures = new(log);
        _raidStarted = Hook(nameof(RaidPlugin.OnRaidStarted));
        _tick = Hook(nameof(RaidPlugin.OnTick));
        _canHurt = Hook(nameof(RaidPlugin.CanHurt));
        _canArcTarget = Hook(nameof(RaidPlugin.CanArcTarget));
        _canArcTargetArc = Hook(nameof(RaidPlugin.CanArcTargetArc));
        _shouldArcFlee = Hook(nameof(RaidPlugin.ShouldArcFlee));
        _damageMultiplier = Hook(nameof(RaidPlugin.DamageMultiplier));
        _arcDamageMultiplier = Hook(nameof(RaidPlugin.ArcDamageMultiplier));
        _changeLootRules = Hook(nameof(RaidPlugin.ChangeLootRules));
        _playerDied = Hook(nameof(RaidPlugin.OnPlayerDied));
        _arcDamaged = Hook(nameof(RaidPlugin.OnArcDamaged));
        _resultFor = Hook(nameof(RaidPlugin.ResultFor));
        return;

        PluginHook<RaidPlugin> Hook(string name) => new(name, plugins, failures, _watch);
    }

    /// <summary>The ids of the plugins with code for raids, in load order.</summary>
    public IEnumerable<string> Ids => _plugins.Select(plugin => plugin.Plugin.Id);

    /// <summary>Loads the Raid DLLs of the plugins.</summary>
    /// <param name="plugins">The plugins to run.</param>
    /// <param name="log">The server's log.</param>
    /// <exception cref="PluginException">A plugin cannot be loaded.</exception>
    public static RaidPlugins Load(InstalledPlugins plugins, JsonEventLog log)
    {
        PluginWatch watch = new(log);
        RaidPlugins loaded = new(PluginLoader.Load<RaidPlugin>(plugins, manifest => manifest.Raid, log, watch), log, watch) { _patches = plugins.On.Any(HarmonyUse.InRaids) };

        // Before a raid's code runs: what is compiled already can have the old method inside it.
        foreach (RaidPlugin plugin in loaded._plugins.Where(PluginPatches.Has))
        {
            int call = watch.Enter(plugin.Plugin.Id, "patches");
            try
            {
                PluginPatches.Apply(plugin);
            }
            finally
            {
                watch.Exit(call);
            }
        }

        return loaded;
    }

    /// <summary>Tells the plugins that the server is ready for its raid (<see cref="RaidPlugin.OnStarted"/>).</summary>
    /// <param name="gameData">What the raid reads.</param>
    /// <exception cref="PluginException">A plugin threw.</exception>
    public void Start(RaidGameData gameData)
    {
        foreach (RaidPlugin plugin in _plugins)
        {
            int call = _watch.Enter(plugin.Plugin.Id, nameof(RaidPlugin.OnStarted));
            try
            {
                plugin.OnStarted(gameData);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                throw PluginLoader.Threw(plugin.Plugin.Id, nameof(RaidPlugin.OnStarted), error);
            }
            finally
            {
                _watch.Exit(call);
            }
        }

        foreach ((string plugin, string methods) in _patches ? PluginPatches.List(_plugins) : [])
        {
            _log.Write(new JsonObject { ["plugin"] = plugin, ["patched_methods"] = methods });
        }
    }

    /// <summary>Whether <see cref="Unload"/> has been called; after unloading, no plugin hooks are invoked.</summary>
    public bool IsUnloaded { get; private set; }

    /// <summary>
    /// Stops all future plugin callbacks and disposes any plugin implementing <see cref="IDisposable"/>.
    /// Idempotent and isolates disposal exceptions by logging them.
    /// </summary>
    public void Unload()
    {
        if (IsUnloaded)
        {
            return;
        }

        IsUnloaded = true;
        foreach (RaidPlugin plugin in _plugins.Reverse())
        {
            if (plugin is not IDisposable disposable)
            {
                continue;
            }

            try
            {
                disposable.Dispose();
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                _log.Write(new JsonObject { ["plugin"] = plugin.Plugin.Id, ["error"] = error.Message });
            }
        }
    }

    /// <summary>The raid's game loop begins (<see cref="RaidPlugin.OnRaidStarted"/>).</summary>
    internal void RaidStarted(RaidWorld raid)
    {
        if (!IsUnloaded)
        {
            _raidStarted.Tell(raid, static (plugin, raid) => plugin.OnRaidStarted(raid));
        }
    }

    /// <summary>A server tick (<see cref="RaidPlugin.OnTick"/>).</summary>
    internal void Tick(RaidWorld raid, double now)
    {
        if (!IsUnloaded)
        {
            _tick.Tell((raid, now), static (plugin, on) => plugin.OnTick(on.raid, on.now));
        }
    }

    /// <summary>Whether one player may hurt another, or null when no plugin says (<see cref="RaidPlugin.CanHurt"/>).</summary>
    internal bool? CanHurt(RaidWorld raid, RaidPlayer attacker, RaidPlayer victim) =>
        IsUnloaded ? null : _canHurt.Ask((raid, attacker, victim), static (plugin, on) => plugin.CanHurt(on.raid, on.attacker, on.victim));

    /// <summary>Whether a plugin overrides which players ARCs may target (<see cref="RaidPlugin.CanArcTarget"/>).</summary>
    internal bool OverridesArcTargets => !_canArcTarget.IsUnused;

    /// <summary>Whether an ARC may sense, target, or be provoked by a player, or null when no plugin says (<see cref="RaidPlugin.CanArcTarget"/>).</summary>
    internal bool? CanArcTarget(RaidWorld raid, WorldArc arc, RaidPlayer player) =>
        _canArcTarget.Ask((raid, arc, player), static (plugin, on) => plugin.CanArcTarget(on.raid, on.arc, on.player));

    /// <summary>Whether a plugin overrides which other ARCs an ARC may target (<see cref="RaidPlugin.CanArcTargetArc"/>).</summary>
    internal bool OverridesArcArcTargets => !_canArcTargetArc.IsUnused;

    /// <summary>Whether an ARC may sense and target another ARC, or null when no plugin says (<see cref="RaidPlugin.CanArcTargetArc"/>).</summary>
    internal bool? CanArcTargetArc(RaidWorld raid, WorldArc attacker, WorldArc target) =>
        _canArcTargetArc.Ask((raid, attacker, target), static (plugin, on) => plugin.CanArcTargetArc(on.raid, on.attacker, on.target));

    /// <summary>Whether a plugin overrides when ARCs flee from players (<see cref="RaidPlugin.ShouldArcFlee"/>).</summary>
    internal bool OverridesArcFlee => !_shouldArcFlee.IsUnused;

    /// <summary>Whether an ARC in combat should flee from a player, or null when no plugin says (<see cref="RaidPlugin.ShouldArcFlee"/>).</summary>
    internal bool? ShouldArcFlee(RaidWorld raid, WorldArc arc, RaidPlayer threat) =>
        _shouldArcFlee.Ask((raid, arc, threat), static (plugin, on) => plugin.ShouldArcFlee(on.raid, on.arc, on.threat));

    /// <summary>Whether a plugin scales incoming damage to players (<see cref="RaidPlugin.DamageMultiplier"/>).</summary>
    internal bool ScalesDamage => !_damageMultiplier.IsUnused;

    /// <summary>The incoming damage multiplier for a player hit, or null when no plugin says (<see cref="RaidPlugin.DamageMultiplier"/>).</summary>
    internal double? DamageMultiplier(RaidWorld raid, RaidPlayer? attacker, RaidPlayer victim) =>
        _damageMultiplier.Ask((raid, attacker, victim), static (plugin, on) => plugin.DamageMultiplier(on.raid, on.attacker, on.victim));

    /// <summary>Whether a plugin scales incoming bullet damage to ARCs (<see cref="RaidPlugin.ArcDamageMultiplier"/>).</summary>
    internal bool ScalesArcDamage => !_arcDamageMultiplier.IsUnused;

    /// <summary>The incoming bullet damage multiplier for an ARC hit, or null when no plugin says (<see cref="RaidPlugin.ArcDamageMultiplier"/>).</summary>
    internal double? ArcDamageMultiplier(RaidWorld raid, WorldArc arc, RaidPlayer? attacker) =>
        _arcDamageMultiplier.Ask((raid, arc, attacker), static (plugin, on) => plugin.ArcDamageMultiplier(on.raid, on.arc, on.attacker));

    /// <summary>The raid's loot spawn rules after the plugins changed them (<see cref="RaidPlugin.ChangeLootRules"/>).</summary>
    internal LootSpawnRules ChangeLootRules(RaidWorld raid, LootSpawnRules rules) =>
        _changeLootRules.Change(rules, raid, static (plugin, current, raid) => plugin.ChangeLootRules(raid, current));

    /// <summary>A player's character died (<see cref="RaidPlugin.OnPlayerDied"/>).</summary>
    internal void PlayerDied(RaidWorld raid, RaidPlayer player, PlayerDeath death)
    {
        if (!IsUnloaded)
        {
            _playerDied.Tell((raid, player, death), static (plugin, on) => plugin.OnPlayerDied(on.raid, on.player, on.death));
        }
    }

    /// <summary>An ARC took damage (<see cref="RaidPlugin.OnArcDamaged"/>).</summary>
    internal void ArcDamaged(RaidWorld raid, ArcDamageTaken damage)
    {
        if (!IsUnloaded)
        {
            _arcDamaged.Tell((raid, damage), static (plugin, on) => plugin.OnArcDamaged(on.raid, on.damage));
        }
    }

    /// <summary>Whether a plugin adds to the results of players (<see cref="RaidPlugin.ResultFor"/>).</summary>
    internal bool GiveResults => !IsUnloaded && !_resultFor.IsUnused;

    /// <summary>What the plugins add to a player's result, by plugin id; null for nothing (<see cref="RaidPlugin.ResultFor"/>).</summary>
    internal IReadOnlyDictionary<string, JsonElement>? ResultFor(RaidWorld raid, RaidPlayer player)
    {
        if (IsUnloaded)
        {
            return null;
        }

        Dictionary<string, JsonElement> results = new(StringComparer.Ordinal);
        _resultFor.Tell((raid, player, results), static (plugin, on) =>
        {
            if (plugin.ResultFor(on.raid, on.player) is { } value)
            {
                PluginResults.Add(on.results, plugin.Plugin.Id, value);
            }
        });
        return results.Count == 0 ? null : results;
    }
}
