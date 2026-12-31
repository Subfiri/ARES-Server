using System.Text.Json;
using Ares.Common.Game.Experience;
using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Content;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>A player's experience: settled with the raid, saved, and served as the experience item and the player level.</summary>
public sealed class ExperienceTests : IDisposable
{
    private static readonly DateTimeOffset s_now = DateTimeOffset.UnixEpoch.AddDays(1);

    private readonly TestDatabase _database = new();
    private readonly InventoryCatalog _catalog;

    public ExperienceTests()
    {
        _catalog = SyntheticHost.Catalog(Path.Combine(_database.Directory, "content"));
    }

    private static long ExperienceItem => SyntheticHost.Data.Experience.ItemAssetId;

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData(RaidOutcomes.Extracted)]
    [InlineData(RaidOutcomes.Lost)]
    public void Settling_a_raid_adds_its_experience_once_whatever_the_outcome(string outcome)
    {
        InventoryStore store = Create();
        store.SetExperience(1000);
        RaidResult result = Reserved(store, outcome, 4200);

        Assert.Equal(RaidSettlement.Saved, store.Settle(result, s_now));
        Assert.Equal(RaidSettlement.NotReserved, store.Settle(result, s_now));

        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, _catalog);
        Assert.Equal(RaidSettlement.NotReserved, restarted.Settle(result, s_now));
        Assert.Equal(5200, restarted.Inventory.Experience);
        Assert.Equal(5200, _database.Account["inventory"]["experience"].ToInt64());
    }

    [Fact]
    public void Experience_stops_at_the_largest_amount_the_item_can_have()
    {
        InventoryStore store = Create();
        store.SetExperience(LevelTracks.MaximumAmount - 10);

        Assert.Equal(RaidSettlement.Saved, store.Settle(Reserved(store, RaidOutcomes.Extracted, long.MaxValue), s_now));

        Assert.Equal(LevelTracks.MaximumAmount, store.Inventory.Experience);
    }

    [Fact]
    public void Experience_out_of_range_is_refused_and_not_saved()
    {
        InventoryStore store = Create();
        store.SetExperience(7);

        Assert.Throws<InvalidDataException>(() => store.SetExperience(-1));
        Assert.Throws<InvalidDataException>(() => store.SetExperience(LevelTracks.MaximumAmount + 1));

        Assert.Equal(7, store.Inventory.Experience);
    }

    [Fact]
    public void An_inventory_saved_without_experience_has_none_and_serves_no_experience_item()
    {
        InventoryStore store = Create();
        string saved = _database.InventoryJson;
        _database.ReplaceInventory(saved.Replace("\"experience\" : 0, ", "", StringComparison.Ordinal));
        Assert.False(_database.Account["inventory"].AsBsonDocument.Contains("experience"));

        Assert.Equal(0, store.Inventory.Experience);
        Assert.DoesNotContain(store.Snapshot.Items, item => item.GameAssetId == ExperienceItem);
    }

    [Fact]
    public void The_experience_item_holds_the_total_and_keeps_its_id_while_its_version_changes()
    {
        InventoryStore store = Create();
        store.SetExperience(100);
        InventoryItem before = Assert.Single(store.Snapshot.Items, item => item.GameAssetId == ExperienceItem);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        Assert.DoesNotContain(reserved.Items, item => item.GameAssetId == ExperienceItem);

        store.SetExperience(150);

        InventoryItem after = Assert.Single(store.Snapshot.Items, item => item.GameAssetId == ExperienceItem);
        Assert.Equal((100L, 150L), (before.Amount, after.Amount));
        Assert.Equal(before.InstanceId, after.InstanceId);
        Assert.NotEqual(before.ETag, after.ETag);
        Assert.Equal(RaidSettlement.Saved, store.Settle(new RaidResult(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Lost, []) { Experience = 50 }, s_now));
        Assert.Equal(200, store.Inventory.Experience);
    }

    [Fact]
    public void The_player_level_group_follows_the_level_curve_and_the_experience_item_has_one_definition()
    {
        GameDataResponse served = _catalog.GameData(DateTimeOffset.UnixEpoch);
        ExperienceLevels curve = ShippedLevels();

        LevelGroup group = Assert.Single(served.LevelGroups.Groups, candidate => candidate.TrackingItemId == ExperienceItem);
        Assert.Equal(ExperienceItem, group.XpItemGameAssetId);
        Assert.Equal(Enumerable.Range(1, curve.Totals.Length), group.Levels.Select(level => level.Level));
        Assert.Equal(curve.Totals, group.Levels.Select(level => level.AbsoluteAmountRequired));
        Assert.All(group.Levels, level => Assert.Equal(group.GroupId, level.GroupId));
        long total = 0;
        foreach (LevelDefinition level in group.Levels)
        {
            total += level.RelativeAmountRequired;
            Assert.Equal(level.AbsoluteAmountRequired, total);
        }

        Assert.Equal([group.GroupId], Assert.Single(served.ItemDescriptions.ItemDescriptions, item => item.GameAssetId == ExperienceItem).GroupIds);
        Assert.Contains(served.LevelGroups.Groups, candidate => candidate.TrackingItemId == SyncedLevelTrackingItems.RoundsPlayed);
    }

    [Fact]
    public async Task Each_account_gets_its_own_level_and_a_threshold_reaches_the_level()
    {
        await using HostHarness host = HostHarness.Synthetic();
        await host.InitializeAsync();
        (Account alice, string bearer) = await host.CreateAccount("Alice");
        InventoryStore other = host.Players.Find(alice.UserId)!.Inventory;
        int groupId = host.Catalog.Levels.Groups.Single(group => group.TrackingItemId == ExperienceItem).GroupId;
        long first = ShippedLevels().Totals[0];
        string tester = await host.SignIn();

        foreach ((long total, int level) in new[] { (0L, 0), (first - 1, 0), (first, 1), (ShippedLevels().Totals[^1] + 1, ShippedLevels().Totals.Length) })
        {
            other.SetExperience(total);

            Assert.Equal((level, total), await Level(await host.Get(ProgressionPaths.Levels, bearer)));
            Assert.Equal((level, total), await Level(await host.Post(ProgressionPaths.AutoClaimLevels, new { }, bearer)));
            Assert.Equal((0, 0L), await Level(await host.Get(ProgressionPaths.Levels, tester)));
        }

        return;

        async Task<(int Level, long Experience)> Level(HttpResponseMessage response)
        {
            JsonElement state = Assert.Single((await HostHarness.Json(response)).GetProperty("levels").EnumerateArray(),
                candidate => candidate.GetProperty("groupId").GetInt32() == groupId);
            Assert.Equal(0, state.GetProperty("unclaimedRewards").GetArrayLength());
            return (state.GetProperty("currentLevel").GetInt32(), state.GetProperty("currentXp").GetInt64());
        }
    }

    [Fact]
    public void Raids_played_are_an_item_of_the_inventory_and_old_players_count_as_past_their_first_ones()
    {
        PlayerInventory fresh = Create().Inventory;

        Assert.Equal(0, fresh.RaidsPlayed);
        Assert.Empty(Raids(fresh));
        Assert.Empty(Raids(fresh with { RaidsPlayed = null }));
        Assert.Equal(1, Assert.Single(Raids(fresh with { RaidsPlayed = 1, Experience = 500 })));
        Assert.Equal(4, Assert.Single(Raids(fresh with { RaidsPlayed = null, Experience = 500 })));
        Assert.Equal(7, _catalog.Levels.States(500, 7, 0)[0].CurrentXp);
        return;

        long[] Raids(PlayerInventory inventory) =>
            [.. InventoryProjection.Create(_catalog, TestDatabase.UserId, inventory).Snapshot.Items.Where(item => item.GameAssetId == SyncedLevelTrackingItems.RoundsPlayed).Select(item => item.Amount)];
    }

    [Fact]
    public void The_console_shows_and_replaces_a_players_experience()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        using PlayerRegistry players = new(_database.Store, accounts, _catalog, new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));
        long first = ShippedLevels().Totals[0];

        console.ExecuteCommand("experience tester", () => { });
        console.ExecuteCommand($"experience tester set {first}", () => { });
        console.ExecuteCommand("experience tester set -5", () => { });
        console.ExecuteCommand("experience tester set 99999999999", () => { });
        console.ExecuteCommand("experience nobody", () => { });

        string log = output.ToString();
        Assert.Contains($"tester has 0 experience, level 0 ({first} more for level 1).", log, StringComparison.Ordinal);
        Assert.Contains($"tester now has {first} experience, level 1 (", log, StringComparison.Ordinal);
        Assert.Contains("Use experience <account> [set <total>].", log, StringComparison.Ordinal);
        Assert.Contains($"Experience command failed: Experience must be 0 to {LevelTracks.MaximumAmount}", log, StringComparison.Ordinal);
        Assert.Contains("No account nobody.", log, StringComparison.Ordinal);
        Assert.Equal(first, players.Find(TestDatabase.UserId)!.Inventory.Inventory.Experience);
    }

    [Fact]
    public void The_console_shows_and_replaces_a_players_level()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        using PlayerRegistry players = new(_database.Store, accounts, _catalog, new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));
        IReadOnlyList<long> totals = ShippedLevels().Totals;
        InventoryStore inventory = players.Find(TestDatabase.UserId)!.Inventory;

        console.ExecuteCommand($"level tester set {totals.Count}", () => { });
        Assert.Equal(totals[^1], inventory.Inventory.Experience);
        console.ExecuteCommand($"level tester set {totals.Count + 1}", () => { });
        console.ExecuteCommand("level tester set -1", () => { });
        console.ExecuteCommand("level nobody", () => { });
        Assert.Equal(totals[^1], inventory.Inventory.Experience);

        // Back down again, to a level's first point and to nothing.
        console.ExecuteCommand("level tester set 2", () => { });
        Assert.Equal(totals[1], inventory.Inventory.Experience);
        console.ExecuteCommand("level tester", () => { });
        console.ExecuteCommand("level tester set 0", () => { });
        Assert.Equal(0, inventory.Inventory.Experience);

        string log = output.ToString();
        Assert.Contains($"tester now has {totals[^1]} experience, level {totals.Count} (the last).", log, StringComparison.Ordinal);
        Assert.Contains($"tester has {totals[1]} experience, level 2 ({totals[2] - totals[1]} more for level 3).", log, StringComparison.Ordinal);
        Assert.Contains($"Use level <account> [set <0 to {totals.Count}>].", log, StringComparison.Ordinal);
        Assert.Contains("No account nobody.", log, StringComparison.Ordinal);
    }

    private static ExperienceLevels ShippedLevels() => TestCatalog.Content.Experience.Levels;

    private InventoryStore Create()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, _catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private static RaidResult Reserved(InventoryStore store, string outcome, long experience)
    {
        string ticket = Guid.NewGuid().ToString("D");
        return new RaidResult(ticket, TestDatabase.UserId, store.Reserve(ticket).Revision, outcome, []) { Experience = experience };
    }
}
