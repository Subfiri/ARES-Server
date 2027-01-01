using System.Net;
using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Common.Game.Quests;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Plugins;
using Ares.Structs.Backend.Progression;
using Microsoft.Extensions.DependencyInjection;

namespace Ares.Host.Tests;

/// <summary>The Trials: what raids count of them, stars, ranks and seasons.</summary>
public sealed class TrialTests : IDisposable
{
    // Of the synthetic weeks each has one Trial, whose stars take 10, 20 and 30 points at 2 points for one of what it counts.
    private const string Reward = ItemTechnicalNames.MetalParts;
    private const int Level = 2;

    private readonly TestDatabase _database = new();
    private readonly StringWriter _log = new();

    public void Dispose()
    {
        _log.Dispose();
        _database.Dispose();
    }

    [Fact]
    public void The_best_raid_of_the_week_counts_and_every_star_pays_once()
    {
        InventoryStore store = Create();
        Assert.Equal([TestTrials.Trial], store.Reserve(Guid.NewGuid().ToString("D"), now: Day(1)).Quests.Select(quest => quest.QuestId));
        store.Release(store.ReservedTicketId!);

        // Whoever does not get out keeps nothing of it.
        Raid(store, 15, Day(1), RaidOutcomes.Lost);
        Assert.Equal((0, 0), (Points(store, Day(1)), Parts(store)));

        Raid(store, 11, Day(1));
        Assert.Equal((22, 2), (Points(store, Day(1)), Parts(store)));
        Assert.Equal([TrialRewardStates.Claimed, TrialRewardStates.Claimed, TrialRewardStates.Locked], store.Trials(Day(1))!.Objectives[0].MilestoneRewardStates);

        Raid(store, 6, Day(2));
        Assert.Equal((22, 2), (Points(store, Day(2)), Parts(store)));
        Raid(store, 40, Day(2));
        Assert.Equal((80, 3), (Points(store, Day(2)), Parts(store)));
        Assert.Equal(80, Points(Reload(store.Catalog), Day(2)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_full_stash_takes_every_reward_of_a_round_once(int moreThanSlots)
    {
        InventoryStore store = Create();
        OwnedItem[] full = [.. Enumerable.Range(0, store.Catalog.StashCapacity(store.Inventory.Stash) + moreThanSlots).Select(_ => Item(ItemTechnicalNames.Wires, 1000))];
        _database.ReplaceInventory(JsonSerializer.Serialize(store.Inventory with { Stash = store.Inventory.Stash with { Items = full } }, InventoryStore.SerializationOptions));
        store = Reload(store.Catalog);

        // Three stars every week, and seven parts for the highest rank at the end of both seasons.
        foreach ((int day, int before, int after) in new[] { (1, 0, 3), (8, 3, 6), (15, 13, 16), (22, 16, 19) })
        {
            AssertParts(before, day);
            Raid(store, 15, Day(day));
            AssertParts(after, day);
        }

        AssertParts(26, 29);
        Assert.Equal(0, Points(store, Day(29)));
        Assert.Equal(full.Select(item => item.InstanceId), store.Inventory.Stash.Items.Take(full.Length).Select(item => item.InstanceId));
        Assert.Null(store.Inventory.SetAside);
        return;

        // However often the menu asks, and after Host was restarted.
        void AssertParts(int parts, int day)
        {
            InventoryStore opened = store;
            Parallel.For(0, 4, _ => opened.Trials(Day(day)));
            Assert.Equal(parts, Parts(store));
            store = Reload(store.Catalog);
            _ = store.Trials(Day(day));
            Assert.Equal(parts, Parts(store));
        }
    }

    [Fact]
    public void Coins_a_full_wallet_has_no_room_for_wait_past_the_end_of_a_round()
    {
        InventoryStore store = Create(reward: ItemTechnicalNames.Coins);
        long limit = store.Catalog.StackLimit(ItemTechnicalNames.Coins);
        SetCoins(limit);
        Raid(store, 5, Day(1));
        Assert.Equal(TrialRewardStates.Claimed, store.Trials(Day(1))!.Objectives[0].MilestoneRewardStates[0]);
        Assert.Equal((limit, 1), Coins());

        SetCoins(limit - 1);
        _ = store.Trials(Day(1));
        Assert.Equal((limit, 0), Coins());

        // Two stars of the second week, and seven coins for the season.
        Raid(store, 10, Day(8));
        Assert.Equal([(TestTrials.Season, TrialRewardStates.Claimed), (TestTrials.Season + 1, TrialRewardStates.Locked)], Seasons(store, Day(15)));
        for (int time = 0; time < 2; time++)
        {
            Assert.Equal(0, Points(store, Day(29)));
            Assert.Equal((limit, 9), Coins());
            store = Reload(store.Catalog);
        }

        SetCoins(limit - 4);
        string version = Stack().ETag;
        _ = store.Trials(Day(29));
        Assert.Equal((limit, 5), Coins());
        Assert.NotEqual(version, Stack().ETag);

        // Nothing changes while a raid has the inventory.
        SetCoins(0);
        _ = store.Reserve(Guid.NewGuid().ToString("D"), now: Day(29));
        _ = store.Trials(Day(29));
        Assert.Equal((0, 5), Coins());
        store.Release(store.ReservedTicketId!);

        store = Reload(store.Catalog);
        Assert.Equal((5, 0), Coins());
        _ = store.Trials(Day(29));
        Assert.Equal((5, 0), Coins());
        return;

        OwnedItem Stack() => Assert.Single(store.Inventory.Wallet, stack => stack.Type == ItemTechnicalNames.Coins);

        (long Owned, long Aside) Coins() => (store.Inventory.Wallet.Where(stack => stack.Type == ItemTechnicalNames.Coins).Sum(stack => stack.Quantity),
            (store.Inventory.SetAside?.Items ?? []).Sum(item => item.Quantity));

        void SetCoins(long amount) => store.Import(store.Inventory with { Wallet = amount == 0 ? [] : [Item(ItemTechnicalNames.Coins, amount)] }, store.Inventory.Revision);
    }

    [Fact]
    public void Coins_that_wait_stay_when_an_operator_ends_the_week()
    {
        InventoryStore store = Create(reward: ItemTechnicalNames.Coins);
        store.Import(store.Inventory with { Wallet = [Item(ItemTechnicalNames.Coins, store.Catalog.StackLimit(ItemTechnicalNames.Coins))] }, store.Inventory.Revision);
        Assert.Null(store.AddTrialPoints(store.Catalog.Trials.All[0], 10, Day(1)));

        Assert.Null(store.EndTrialWeek(Day(1)));

        Assert.Equal(0, Points(store, Day(1)));
        Assert.Equal(1, Assert.Single(store.Inventory.SetAside!.Items).Quantity);
    }

    [Fact]
    public void The_end_of_a_week_moves_the_rank_by_its_table_and_an_idle_one_takes_it_down()
    {
        InventoryStore store = Create();
        Assert.Null(store.League(Day(1)));
        Raid(store, 10, Day(1));

        LeagueResponse league = store.League(Day(1))!;
        Assert.Equal((TestTrials.Window, 10 * TestTrials.Season), (league.RankWindowId, league.RankId));
        Assert.Equal(new LeagueMember(TestDatabase.UserId, 20, 1, 1), Assert.Single(league.Members));
        Assert.Equal(0, Rank(store, Day(1)));

        // The table stays that of the last week with points.
        Assert.Equal(1, Rank(store, Day(8)));
        Assert.Equal(TestTrials.Window, store.League(Day(8))!.RankWindowId);
        Raid(store, 1, Day(8));
        Assert.Equal((TestTrials.Window + 1, (10 * TestTrials.Season) + 1), (store.League(Day(8))!.RankWindowId, store.League(Day(8))!.RankId));
    }

    [Fact]
    public void The_end_of_a_season_gives_what_the_rank_is_worth_and_the_next_begins_lower()
    {
        InventoryStore store = Create();
        Raid(store, 1, Day(1));
        Raid(store, 1, Day(8));
        Assert.Equal([(TestTrials.Season, TrialRewardStates.Locked)], Seasons(store, Day(8)));

        // Two weeks as the first: the highest rank, whose reward is seven parts, and one down for the new season.
        Assert.Equal([(TestTrials.Season, TrialRewardStates.Claimed), (TestTrials.Season + 1, TrialRewardStates.Locked)], Seasons(store, Day(15)));
        Assert.Equal((1, 7), (Rank(store, Day(15)), Parts(store)));

        // A season without points gives nothing.
        Assert.Equal((0, 7), (Rank(store, Day(29)), Parts(store)));
    }

    [Fact]
    public void After_the_last_week_the_first_comes_again()
    {
        InventoryStore store = Create();
        Raid(store, 15, Day(1));

        Assert.NotEqual(store.DefinitionHash(Day(1)), store.DefinitionHash(Day(29)));
        Assert.Equal(TestTrials.Start + (4 * TestTrials.Week), store.GameData(Day(29)).Seasons!.Seasons[0].StartDate);
        Assert.Equal(0, Points(store, Day(29)));
        Raid(store, 15, Day(29));
        Assert.Equal((30, 6), (Points(store, Day(29)), Parts(store)));
    }

    [Fact]
    public void Everybody_with_the_same_rank_is_in_one_table()
    {
        InventoryStore store = Create();
        InventoryStore[] others = [.. Enumerable.Range(1, 3).Select(index => Other(store.Catalog, index))];
        Raid(others[0], 30, Day(1));
        Raid(others[1], 10, Day(1));
        Raid(store, 10, Day(1));

        LeagueResponse league = store.League(Day(1))!;
        Assert.Equal([(60L, 1, 1), (20L, 2, 1), (20L, 2, 1)], league.Members.Select(member => (member.Points, member.Position, member.Transition)));
        Assert.Equal(["other1", "other2", TestDatabase.AccountName], store.LeagueProfiles(Day(1))!.Profiles.Select(profile => profile.DisplayName).Order());

        // Whoever looks first still finds the others there, and is there for those who come later.
        Assert.Equal(1, Rank(others[0], Day(8)));
        Assert.Equal(3, store.League(Day(8))!.Members.Count);
        Assert.Equal([(TestDatabase.UserId + 3, 10 * TestTrials.Season)], store.Ranks(new RanksRequest([TestDatabase.UserId + 3, 5]), Day(1))!.UserRanks.Select(rank => (rank.TenancyUserExternalId, rank.RankId)));
    }

    [Fact]
    public void A_raid_counts_for_the_week_it_began_in()
    {
        InventoryStore store = Create();
        string ticket = Guid.NewGuid().ToString("D");
        long revision = store.Reserve(ticket, now: Day(6)).Revision;

        // Nothing is settled while the raid has the inventory.
        Assert.NotNull(store.Trials(Day(8)));
        _ = store.Settle(Result(ticket, revision, TestTrials.Trial, 10, RaidOutcomes.Extracted), Day(8));

        Assert.Equal((1, TestTrials.Window), (Rank(store, Day(8)), store.League(Day(8))!.RankWindowId));
    }

    [Fact]
    public void A_level_opens_them()
    {
        InventoryStore store = Create();
        Assert.Contains(store.Snapshot.Items, item => item.GameAssetId == TestTrials.UnlockItem);
        store.SetExperience(store.Catalog.Levels.ExperienceAt(Level) - 1);

        Assert.DoesNotContain(store.Snapshot.Items, item => item.GameAssetId == TestTrials.UnlockItem);
        Assert.Empty(store.Reserve(Guid.NewGuid().ToString("D"), now: Day(1)).Quests);
        LevelDefinition opening = Assert.Single(store.GameData(Day(1)).LevelGroups.Groups.SelectMany(group => group.Levels), level => level.Reward.RewardedItems.Any(item => item.GameAssetId == TestTrials.UnlockItem));
        Assert.Equal(Level, opening.Level);
    }

    [Fact]
    public void Without_them_the_client_is_told_nothing()
    {
        InventoryStore store = Reload(SyntheticHost.CatalogOf(SyntheticHost.Content(Path.Combine(_database.Directory, "content"))));
        store.SetExperience(1_000_000);

        Assert.Null(store.Trials(Day(1)) ?? store.League(Day(1)) ?? store.LeagueProfiles(Day(1)) ?? store.SeasonalRewards(Day(1)) ?? store.Ranks(new RanksRequest([TestDatabase.UserId]), Day(1)) ?? (object?)store.GameData(Day(1)).Trials);
        Assert.Empty(store.Reserve(Guid.NewGuid().ToString("D"), now: Day(1)).Quests);
    }

    [Fact]
    public void An_operator_adds_points_and_ends_the_week()
    {
        InventoryStore store = Create();

        Assert.Equal(["1. Trial 1: 0 points, 0 of 3 stars (8100010)", "Rank: Rank 1. The client shows changes from its next sign-in or raid."], Run("list"));
        Assert.Equal("1. Trial 1: 20 points, 2 of 3 stars (8100010)", Run("add", "1", "19")[0]);
        Assert.Equal("1. Trial 1: 30 points, 3 of 3 stars (8100010)", Run("add", "8100010", "10")[0]);
        Assert.Equal(3, Parts(store));
        Assert.StartsWith("Rank: Rank 2.", Run("end-week")[1], StringComparison.Ordinal);
        Assert.Equal((0, 1), (Points(store, Day(8)), Rank(store, Day(8)) + 1));

        Assert.StartsWith("No Trial 2", Assert.Single(Run("add", "2", "10")), StringComparison.Ordinal);
        Assert.StartsWith("Use trial", Assert.Single(Run("add", "1", "-5")), StringComparison.Ordinal);
        _ = store.Reserve(Guid.NewGuid().ToString("D"));
        Assert.StartsWith("Nothing changed", Assert.Single(Run("add", "1", "10")), StringComparison.Ordinal);
        return;

        IReadOnlyList<string> Run(params string[] words)
        {
            List<string> replies = [];
            HostCommands.TrialsForPlayer(store, words, replies.Add, Day(1));
            return replies;
        }
    }

    [Fact]
    public void The_sample_raises_ranks_by_points_at_once()
    {
        string plugins = Path.Combine(_database.Directory, "plugins");
        PluginCompilerTests.InstallSource(plugins, "ranks-by-points");
        File.WriteAllText(Path.Combine(plugins, "ranks-by-points", InstalledPlugin.SettingsFile), """{ "pointsForNextRank": [20, 30] }""");
        HostPlugins loaded = HostPlugins.Load(PluginCompiler.Compile(InstalledPlugins.Load(plugins, []), raid: null), new JsonEventLog(_log));
        using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        loaded.Start(services, _ => null!);
        InventoryStore store = Create(loaded);

        Raid(store, 15, Day(1));
        Assert.Equal((1, 10L), (Rank(store, Day(1)), store.Inventory.Trials!.KeptPoints));

        // No arrow for what the end of the week will not do, and it does nothing.
        Assert.Equal(0, Assert.Single(store.League(Day(1))!.Members).Transition);
        Assert.Equal((1, 10L), (Rank(store, Day(8)), store.Inventory.Trials!.KeptPoints));
        Raid(store, 60, Day(8));
        Assert.Equal((2, 0L), (Rank(store, Day(8)), store.Inventory.Trials!.KeptPoints));
        Assert.DoesNotContain("plugin_exception", _log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Content_that_cannot_work_is_refused()
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        TestTrials.Write(directory, 12345);
        Assert.Contains("12345", Assert.Throws<AresContentException>(() => SyntheticHost.CatalogOf(AresContent.Load(directory))).Message, StringComparison.Ordinal);
        TestTrials.Write(directory, SyntheticHost.Asset(Reward), level: 1000);
        Assert.Contains("level 1000", Assert.Throws<AresContentException>(() => SyntheticHost.CatalogOf(AresContent.Load(directory))).Message, StringComparison.Ordinal);
    }

    [RealDataFact]
    public async Task The_menu_shows_the_Trials()
    {
        await using HostHarness host = new();
        await host.InitializeAsync();
        string bearer = await host.SignIn();

        // Before the first points there is no table.
        Assert.Equal("{}", (await HostHarness.Json(await host.Get(ProgressionPaths.League, bearer))).ToString());
        InventoryStore store = host.HostInventory();
        PlayerTrialLine[] week = [.. store.TrialLines(TimeProvider.System.GetUtcNow())];
        Assert.Equal(5, week.Length);
        Assert.All(week, line => Assert.Null(store.AddTrialPoints(line.Trial, 3000, TimeProvider.System.GetUtcNow())));

        JsonElement objectives = (await HostHarness.Json(await host.Get(ProgressionPaths.MasteryObjectives, bearer))).GetProperty("objectives");
        Assert.Equal((295, 15), (objectives.GetArrayLength(), objectives.EnumerateArray().Sum(trial => trial.GetProperty("milestoneRewardStates").EnumerateArray().Count(state => state.GetString() == "CLAIMED"))));
        JsonElement league = await HostHarness.Json(await host.Get(ProgressionPaths.League, bearer));
        JsonElement member = Assert.Single(league.GetProperty("members").EnumerateArray());
        Assert.True(member.GetProperty("points").GetInt64() >= 15000);
        Assert.Equal((1, 3), (member.GetProperty("position").GetInt32(), member.GetProperty("transition").GetInt32()));
        HttpResponseMessage ranks = await host.Post(ProgressionPaths.Ranks, new { tenancyUserExternalIds = new[] { TestDatabase.UserId } }, bearer);
        Assert.Equal(HttpStatusCode.OK, ranks.StatusCode);
        Assert.Equal(league.GetProperty("rankId").GetInt64(), (await HostHarness.Json(ranks)).GetProperty("userRanks")[0].GetProperty("rankId").GetInt64());
        Assert.Equal(TestDatabase.AccountName, (await HostHarness.Json(await host.Get(ProgressionPaths.LeagueProfiles, bearer))).GetProperty("profiles")[0].GetProperty("displayName").GetString());
        Assert.NotEqual(0, (await HostHarness.Json(await host.Get(ProgressionPaths.SeasonalRewards, bearer))).GetProperty("states").GetArrayLength());
    }

    [RealDataFact]
    public void Every_shipped_rank_gives_its_rewards()
    {
        InventoryStore store = Reload(TestCatalog.Real);
        foreach (long rank in store.Catalog.Trials.Ranks.Where(rank => rank.Rewards is not null).Select(rank => rank.Id))
        {
            TrialWeek week = store.Catalog.TrialBook.Week(Day(1).ToUnixTimeSeconds())!;
            store.Import(store.Inventory with
            {
                Stash = store.Inventory.Stash with { Items = [] },
                Trials = new PlayerTrials(week.Round, week.StartAt, 0, [], [], [new PlayerTrialSeason(1, rank, Given: false)]),
            }, store.Inventory.Revision);

            _ = store.SeasonalRewards(Day(1));

            Assert.True(store.Inventory.Trials!.Seasons[0].Given, $"rank {rank}");
        }

        HashSet<long> owned = [.. store.Inventory.Unlocks, .. store.Inventory.Cosmetics!.Owned];
        Assert.All(store.Catalog.Trials.Ranks.SelectMany(rank => rank.Rewards ?? []).SelectMany(item => item.All).Select(item => item.Item)
            .Where(asset => store.Catalog.IsUnlock(asset) || store.Catalog.CosmeticReward(asset) is not null), asset => Assert.Contains(asset, owned));
    }

    // Noon of a day since the first week began, 0 for its first.
    private static DateTimeOffset Day(int day) => DateTimeOffset.FromUnixTimeSeconds(TestTrials.Start).AddDays(day).AddHours(12);

    private static void Raid(InventoryStore store, int amount, DateTimeOffset now, string outcome = RaidOutcomes.Extracted)
    {
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket, now: now);
        Assert.Equal(RaidSettlement.Saved, store.Settle(Result(ticket, loadout.Revision, Assert.Single(loadout.Quests).QuestId, amount, outcome) with { UserId = UserOf(store) }, now));
    }

    private static RaidResult Result(string ticket, long revision, int trial, int amount, string outcome) =>
        new(ticket, TestDatabase.UserId, revision, outcome, []) { Quests = [new QuestProgress(trial, trial, amount)] };

    private static long UserOf(InventoryStore store) => store.Snapshot.UserId;

    private static long Points(InventoryStore store, DateTimeOffset now) => store.TrialLines(now).Sum(line => line.Points);

    private static int Rank(InventoryStore store, DateTimeOffset now)
    {
        _ = store.Trials(now);
        return store.Inventory.Trials!.Rank;
    }

    private static IEnumerable<(long, string)> Seasons(InventoryStore store, DateTimeOffset now) => store.SeasonalRewards(now)!.States.Select(state => (state.RankSeasonId, state.State));

    private static long Parts(InventoryStore store) => store.Inventory.Stash.Items.Where(item => item.Type == Reward).Sum(item => item.Quantity);

    private static OwnedItem Item(string type, long quantity) =>
        new(Guid.NewGuid().ToString("D"), type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    private InventoryStore Create(HostPlugins? plugins = null, string reward = Reward)
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        TestTrials.Write(directory, SyntheticHost.Asset(reward), Level);
        InventoryStore store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)), plugins);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] }, Experience = store.Catalog.Levels.ExperienceAt(Level) }, store.Inventory.Revision);
        return store;
    }

    private InventoryStore Other(InventoryCatalog catalog, int index)
    {
        _database.Store.InsertAccount(TestDatabase.UserId + index, new AccountRecord($"other{index}", $"other{index}", 5_000_000_000_000_000_000 + index, 0, Banned: false,
            new SrpVerifierRecord("AA==", "AA==", 1), LaunchKey: null));
        InventoryStore store = new(_database.Store, TestDatabase.UserId + index, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        store.SetExperience(catalog.Levels.ExperienceAt(Level));
        return store;
    }

    private InventoryStore Reload(InventoryCatalog catalog, HostPlugins? plugins = null)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog, plugins: plugins);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
