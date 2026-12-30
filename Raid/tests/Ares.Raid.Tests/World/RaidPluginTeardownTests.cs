using System.Text.Json.Nodes;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Raid.World;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;

namespace Ares.Raid.Tests.World;

/// <summary>Verifies that unloading raid plugins stops all future callbacks and disposes plugin resources.</summary>
public sealed class RaidPluginTeardownTests : IDisposable
{
    private readonly StringWriter _log = new();

    public void Dispose() => _log.Dispose();

    [Fact]
    public void Unload_disposes_plugins_in_reverse_order_and_is_idempotent()
    {
        List<string> disposed = [];
        DisposablePlugin first = new("first", disposed);
        DisposablePlugin second = new("second", disposed);
        RaidPlugins plugins = Plugins(first, second);

        Assert.False(plugins.IsUnloaded);
        Assert.True(plugins.GiveResults);

        plugins.Unload();
        plugins.Unload();

        Assert.True(plugins.IsUnloaded);
        Assert.False(plugins.GiveResults);
        Assert.Equal(["second", "first"], disposed);
        Assert.Empty(_log.ToString());
    }

    [Fact]
    public void Unload_isolates_disposal_exceptions_and_logs_them()
    {
        List<string> disposed = [];
        DisposablePlugin first = new("first", disposed);
        ThrowingDisposablePlugin throwing = new();
        RaidPlugins plugins = Plugins(first, throwing);

        plugins.Unload();

        Assert.True(plugins.IsUnloaded);
        Assert.Equal(["first"], disposed);
        string log = _log.ToString();
        Assert.Contains("\"plugin\":\"throwing\"", log, StringComparison.Ordinal);
        Assert.Contains("unload_error", log, StringComparison.Ordinal);
        Assert.Contains("boom", log, StringComparison.Ordinal);
    }

    [Fact]
    public void No_hooks_fire_after_unload()
    {
        List<string> disposed = [];
        DisposablePlugin plugin = new("tracked", disposed);
        RaidPlugins plugins = Plugins(plugin);
        plugins.Unload();

        // Safe to pass null after Unload: every hook must short-circuit before invoking plugins or inspecting args.
        plugins.RaidStarted(null!);
        plugins.Tick(null!, 0);
        Assert.Null(plugins.CanHurt(null!, null!, null!));
        plugins.PlayerDied(null!, null!, new PlayerDeath(0, PlayerDeathCause.Damage));
        plugins.ArcDamaged(null!, new ArcDamageTaken(null!, default, 0, 10, false, 0));
        Assert.False(plugins.GiveResults);
        Assert.Null(plugins.ResultFor(null!, null!));

        Assert.Equal(0, plugin.Callbacks);
    }

    private RaidPlugins Plugins(params RaidPlugin[] plugins)
    {
        for (int index = 0; index < plugins.Length; index++)
        {
            string id = plugins[index] is DisposablePlugin tracked ? tracked.Name : "throwing";
            plugins[index].Plugin = new NamedContext(id);
        }

        return new RaidPlugins(plugins, new JsonEventLog(_log));
    }

    private sealed class DisposablePlugin(string name, List<string> disposed) : RaidPlugin, IDisposable
    {
        public string Name => name;

        public int Callbacks { get; private set; }

        public void Dispose() => disposed.Add(name);

        public override void OnRaidStarted(RaidWorld raid) => Callbacks++;

        public override void OnTick(RaidWorld raid, double now) => Callbacks++;

        public override bool? CanHurt(RaidWorld raid, RaidPlayer attacker, RaidPlayer victim)
        {
            Callbacks++;
            return true;
        }

        public override void OnPlayerDied(RaidWorld raid, RaidPlayer player, PlayerDeath death) => Callbacks++;

        public override void OnArcDamaged(RaidWorld raid, ArcDamageTaken damage) => Callbacks++;

        public override JsonNode? ResultFor(RaidWorld raid, RaidPlayer player)
        {
            Callbacks++;
            return new JsonObject { ["ok"] = true };
        }
    }

    private sealed class ThrowingDisposablePlugin : RaidPlugin, IDisposable
    {
        public void Dispose() => throw new InvalidOperationException("boom");
    }

    private sealed class NamedContext(string id) : IPluginContext
    {
        public string Id => id;

        public void Log(string message)
        {
        }

        public T Settings<T>()
            where T : class => throw new NotSupportedException();
    }
}
