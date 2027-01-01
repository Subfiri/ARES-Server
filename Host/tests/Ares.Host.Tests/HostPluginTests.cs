using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using Ares.Common.Archives;
using Ares.Common.Game.Content;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Common.Terminal;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Plugins;
using ExtendedFreeLoadout;
using Microsoft.Extensions.DependencyInjection;

namespace Ares.Host.Tests;

/// <summary>What the code of plugins can do in Host, with the sample plugin installed as an operator would.</summary>
public sealed class HostPluginTests : IDisposable
{
    private const string Sample = "extended-free-loadout";
    private static readonly DateTimeOffset s_now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-host-plugins-" + Guid.NewGuid().ToString("N"));
    private readonly StringWriter _output = new();

    public void Dispose()
    {
        _output.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_sample_gives_free_loadouts_a_raid_accepts()
    {
        InventoryCatalog catalog = TestCatalog.Real;
        using ServiceProvider services = new ServiceCollection().AddSingleton(catalog.Items).BuildServiceProvider();
        HostPlugins plugins = HostPlugins.Load(InstallSample(), new JsonEventLog(_output));
        plugins.Start(services, _ => null!);
        FreeLoadoutRules rules = ShippedContent.Value.FreeLoadout;
        FreeLoadoutConfig config = new(rules, plugins);
        using TestDatabase database = new();
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(s_now);

        PlayerLoadoutState[] loadouts = [.. Enumerable.Range(0, 60).Select(_ => config.BuildLoadoutState(s_now))];

        Assert.All(loadouts, loadout =>
        {
            string ticket = Guid.NewGuid().ToString("D");
            store.Reserve(ticket, loadout);
            store.Release(ticket);
            Assert.Equal((rules.Augment, rules.Shield), (loadout.Augment!.Type, loadout.Shield!.Type));
            Assert.InRange(loadout.Backpack.Items.Count, 1, 3);
            Assert.InRange(loadout.QuickUse.Items.Count, 2, 3);
        });
        Assert.True(loadouts.Select(loadout => loadout.MainWeapon!.Type).Distinct().Count() > rules.Kits.Select(kit => kit.Weapon).Distinct().Count());
        Assert.Empty(_output.ToString());
    }

    [Fact]
    public void Copies_of_ARES_dlls_in_a_plugins_folder_are_not_used()
    {
        InstalledPlugins installed = InstallSample();
        foreach (string dll in Directory.EnumerateFiles(AppContext.BaseDirectory, "Ares.*.dll").Where(dll => !dll.EndsWith(".Tests.dll", StringComparison.Ordinal)))
        {
            File.Copy(dll, Path.Combine(installed.On[0].Directory, Path.GetFileName(dll)));
        }

        HostPlugins plugins = HostPlugins.Load(installed, new JsonEventLog(_output));

        // The plugin asks for the item definitions by type: with a second copy of that type it would find none.
        using ServiceProvider services = new ServiceCollection().AddSingleton(SyntheticHost.Catalog(Path.Combine(_directory, "content")).Items).BuildServiceProvider();
        Assert.Contains("is no item of this version of the game", Assert.Throws<PluginException>(() => plugins.Start(services, _ => null!)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Harmony_is_refused_in_Host()
    {
        string folder = Path.Combine(_directory, "plugins", "patches");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), """{"id": "patches", "name": "Patches", "version": "1.0", "hooks": 1, "host": "Patches.dll"}""");
        PersistedAssemblyBuilder harmony = new(new AssemblyName(HarmonyUse.AssemblyName), typeof(object).Assembly);
        Type used = harmony.DefineDynamicModule("harmony").DefineType("Harmony", TypeAttributes.Public).CreateType();
        PersistedAssemblyBuilder plugin = new(new AssemblyName("Patches"), typeof(object).Assembly);
        plugin.DefineDynamicModule("patches").DefineType("Uses", TypeAttributes.Public, used).CreateType();
        plugin.Save(Path.Combine(folder, "Patches.dll"));

        InstalledPlugins installed = InstalledPlugins.Load(Path.Combine(_directory, "plugins"), []);

        Assert.StartsWith("plugin patches: Patches.dll uses Harmony, which works only in the DLL for raids",
            Assert.Throws<PluginException>(() => HostPlugins.Load(installed, new JsonEventLog(_output))).Message, StringComparison.Ordinal);
        Assert.False(HarmonyUse.InRaids(installed.On[0]));
    }

    [Fact]
    public void A_plugin_that_refuses_to_start_stops_Host_with_its_name()
    {
        AresContent content = SyntheticHost.Content(Path.Combine(_directory, "content"));
        using TestDatabase database = new();
        _ = database.Store;
        HostConfiguration configuration = new()
        {
            Settings = new HostSettings
            {
                PublicOrigin = "http://127.0.0.1:18080",
                ArchiveKeys = ArchiveKeys.Parse(ArchiveKeysTests.DummyFile),
                MongoDbUri = TestDatabase.ConnectionUri,
                MongoDbDatabase = database.Name,
                StashUpgrades = StashUpgradePrices.Of(content.Stash),
            },
            Content = content,
            Plugins = InstallSample(),
            Bind = IPAddress.Loopback,
            Port = 18080,
        };

        // The synthetic game data has none of the sample's items.
        PluginException error = Assert.Throws<PluginException>(() => HostApplication.Build(configuration, new JsonEventLog(_output), SyntheticHost.Data));

        Assert.StartsWith($"plugin {Sample}: the settings name DA_Item_", error.Message, StringComparison.Ordinal);
        Assert.Contains($"\"plugins_with_code\":\"{Sample}\"", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void What_a_plugin_throws_while_it_starts_names_it_and_says_where()
    {
        string started = Assert.Throws<PluginException>(() => Started(new Tested { OnStart = () => throw new InvalidOperationException("on purpose") })).Message;
        string commands = Assert.Throws<PluginException>(() => Started(new Tested { MakeCommands = () => throw new InvalidOperationException("on purpose") })).Message;

        Assert.StartsWith("plugin tested: OnStarted threw InvalidOperationException: on purpose", started, StringComparison.Ordinal);
        Assert.StartsWith("plugin tested: Commands threw InvalidOperationException: on purpose", commands, StringComparison.Ordinal);
    }

    [Fact]
    public void A_free_loadout_stays_when_a_plugin_throws()
    {
        FreeLoadoutRules rules = ShippedContent.Value.FreeLoadout;
        FreeLoadoutConfig config = new(rules, Started(new Tested { Loadout = _ => throw new InvalidOperationException("on purpose") }));

        Assert.Equal(rules.Kits[0].Weapon, config.BuildLoadoutState(s_now, _ => 0).MainWeapon!.Type);
        Assert.Contains("\"hook\":\"ChangeFreeLoadout\"", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_rank_in_the_Trials_stays_when_a_plugin_throws()
    {
        TrialRankChange change = new(TestDatabase.UserId, Rank: 2, Highest: 5, Points: 40, WeekIsOver: true);
        TrialRankState rank = new(3, 10);

        Assert.Equal(new TrialRankState(4, 0), Started(new Tested { Rank = given => new TrialRankState(given.Rank + 1, 0) }).ChangeTrialRank(rank, change));
        Assert.Empty(_output.ToString());
        Assert.Equal(rank, Started(new Tested { Rank = _ => throw new InvalidOperationException("on purpose") }).ChangeTrialRank(rank, change));
        Assert.Contains("\"hook\":\"ChangeTrialRank\"", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_console_runs_the_commands_of_plugins()
    {
        using HostConsole console = new("plain", _output);
        console.Attach(Services(Started(new Tested
        {
            MakeCommands = () =>
            [
                new ConsoleCommand("greet", ["greet <name>  Say hello"], (words, _, reply) => reply($"Hello {words[1]}!"), MinimumWords: 2),
                new ConsoleCommand("fail", ["fail  Throw"], (_, _, _) => throw new InvalidOperationException("on purpose")),
            ],
        })));

        console.ExecuteCommand("greet Raider", () => { });
        console.ExecuteCommand("fail", () => { });
        console.ExecuteCommand("help", () => { });

        string output = _output.ToString();
        Assert.Contains("Hello Raider!", output, StringComparison.Ordinal);
        Assert.Contains("The command of the plugin tested failed.", output, StringComparison.Ordinal);
        Assert.Contains("on purpose", output, StringComparison.Ordinal);
        Assert.Contains("greet <name>  Say hello", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("STOP", "exists already")]
    [InlineData("greet", null)]
    [InlineData("quest", "exists already")]
    [InlineData("account", "exists already")]
    [InlineData("two words", "must be one word")]
    [InlineData("", "must be one word")]
    public void A_command_needs_a_name_of_its_own(string name, string? problem)
    {
        using HostConsole console = new("plain", _output);
        HostServices services = Services(Started(new Tested { MakeCommands = () => [new ConsoleCommand(name, [], (_, _, _) => { })] }));

        if (problem is null)
        {
            console.Attach(services);
        }
        else
        {
            string message = Assert.Throws<PluginException>(() => console.Attach(services)).Message;
            Assert.StartsWith("plugin tested: ", message, StringComparison.Ordinal);
            Assert.Contains(problem, message, StringComparison.Ordinal);
        }
    }

    private static HostServices Services(HostPlugins plugins) => new(null!, null!, null, PluginCommands: plugins.Commands);

    private HostPlugins Started(HostPlugin plugin)
    {
        plugin.Plugin = new TestedContext();
        HostPlugins plugins = new([plugin], new JsonEventLog(_output));
        using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        plugins.Start(services, _ => null!);
        return plugins;
    }

    // The sample as its build leaves it, in a plugins folder.
    private InstalledPlugins InstallSample()
    {
        string folder = Path.Combine(_directory, "plugins", Sample);
        Directory.CreateDirectory(folder);
        string dll = Path.GetFileName(typeof(Settings).Assembly.Location);
        foreach (string file in new[] { dll, PluginManifest.FileName, InstalledPlugin.SettingsFile })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(folder, file));
        }

        return InstalledPlugins.Load(Path.Combine(_directory, "plugins"), []);
    }

    private sealed class Tested : HostPlugin
    {
        public Action OnStart { get; init; } = () => { };

        public Func<IReadOnlyList<ConsoleCommand>> MakeCommands { get; init; } = () => [];

        public Func<PlayerLoadoutState, PlayerLoadoutState> Loadout { get; init; } = loadout => loadout;

        public Func<TrialRankState, TrialRankState> Rank { get; init; } = rank => rank;

        public override IReadOnlyList<ConsoleCommand> Commands => MakeCommands();

        public override void OnStarted(IServiceProvider services) => OnStart();

        public override PlayerLoadoutState ChangeFreeLoadout(PlayerLoadoutState loadout, DateTimeOffset now) => Loadout(loadout);

        public override TrialRankState ChangeTrialRank(TrialRankState rank, TrialRankChange change) => Rank(rank);
    }

    private sealed class TestedContext : IPluginContext
    {
        public string Id => "tested";

        public void Log(string message)
        {
        }

        public T Settings<T>()
            where T : class => throw new NotSupportedException();
    }
}
