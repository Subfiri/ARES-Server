using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Plugins;
using Ares.Structs.Backend.Progression;
using Microsoft.Extensions.DependencyInjection;

namespace Ares.Host.Tests;

/// <summary>The half in Host of the permadeath sample, installed as an operator would.</summary>
public sealed class PermadeathSampleTests : IDisposable
{
    private const string Sample = "permadeath";
    private static readonly DateTimeOffset s_now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-permadeath-" + Guid.NewGuid().ToString("N"));
    private readonly TestDatabase _database = new();
    private readonly StringWriter _log = new();

    public void Dispose()
    {
        _log.Dispose();
        _database.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_dead_raider_starts_over_like_a_new_account(bool freeLoadout, bool source)
    {
        HostPlugins plugins = Load(source);
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real, plugins: plugins);
        store.InitializeLayout(s_now);
        PlayerInventory fresh = store.Inventory;
        store.AddItem(ItemTechnicalNames.CombatMk1, s_now);
        store.SetExperience(5000);
        PlayerInventory before = store.Inventory;

        // One who comes home keeps everything.
        Assert.Equal(RaidSettlement.Saved, store.Settle(Reserve(store, RaidOutcomes.Extracted, freeLoadout), s_now));
        Assert.Equal(before.Stash.Items, store.Inventory.Stash.Items);
        Assert.Equal(5000, store.Inventory.Experience);
        Assert.Equal("tester has lost no raider yet.", Deaths(plugins));

        Assert.Null(store.SendMessage("Hello", "", [], s_now));
        Dictionary<string, JsonElement> sent = [];
        PluginResults.Add(sent, Sample, new JsonObject { ["Cause"] = "Damage" });
        RaidResult died = Reserve(store, RaidOutcomes.Lost, freeLoadout) with { Plugins = sent };
        Assert.Equal(RaidSettlement.Saved, store.Settle(died, s_now));
        Assert.Equal(RaidSettlement.NotReserved, store.Settle(died, s_now));

        PlayerInventory after = new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory;
        Assert.Equal([ItemTechnicalNames.RubberDuck], after.Stash.Items.Select(item => item.Type));
        Assert.Equal("Hello", Assert.Single(after.Messages).Title);
        Assert.Null(after.Loadout.Augment);
        Assert.Equal(fresh.Workshop!.Stations, after.Workshop!.Stations);
        Assert.Equal(fresh.Unlocks, after.Unlocks);
        Assert.Equal((0, null, died.Revision + 1), (after.Experience, after.RaidTicketId, after.Revision));
        Assert.Equal("tester has lost 1 raider(s), the last one to: Damage", Deaths(plugins));
        Assert.DoesNotContain("plugin_exception", _log.ToString(), StringComparison.Ordinal);

        // And their next raid works.
        store.Release(Reserve(store, RaidOutcomes.Lost, freeLoadout).TicketId);
    }

    private static RaidResult Reserve(InventoryStore store, string outcome, bool freeLoadout)
    {
        string ticket = Guid.NewGuid().ToString("D");
        PlayerItemContainer empty = new([]);
        PlayerLoadout reserved = freeLoadout ? store.Reserve(ticket, new PlayerLoadoutState(null, null, null, null, empty, empty, empty)) : store.Reserve(ticket);
        return new RaidResult(ticket, TestDatabase.UserId, reserved.Revision, outcome, []);
    }

    private static string Deaths(HostPlugins plugins)
    {
        List<string> replies = [];
        plugins.Commands.Single(command => command.Command.Name == "deaths").Command.Run(["deaths", TestDatabase.AccountName], "", replies.Add);
        return Assert.Single(replies);
    }

    // In a plugins folder, as its build leaves it or as source code.
    private HostPlugins Load(bool source)
    {
        if (source)
        {
            PluginCompilerTests.InstallSource(_directory, Sample);
        }
        else
        {
            string folder = Path.Combine(_directory, Sample);
            Directory.CreateDirectory(folder);
            foreach (string file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, Sample)))
            {
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
            }

            // Its half for raids, which Host does not load.
            File.WriteAllText(Path.Combine(folder, "Permadeath.Raid.dll"), "");
        }

        InstalledPlugins installed = InstalledPlugins.Load(_directory, []);
        HostPlugins plugins = HostPlugins.Load(source ? PluginCompiler.Compile(installed, raid: null) : installed, new JsonEventLog(_log));
        using ServiceProvider services = new ServiceCollection().AddSingleton(new AccountDirectory(_database.Store, TimeProvider.System)).BuildServiceProvider();
        plugins.Start(services, id => new PluginStore(id, _database.Store));
        return plugins;
    }
}
