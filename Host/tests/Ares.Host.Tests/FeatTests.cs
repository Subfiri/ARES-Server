using System.Globalization;
using System.Net;
using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>The feats of a day and the milestones of a week: who has which, how raids move them on, what they pay and swapping them.</summary>
public sealed class FeatTests : IDisposable
{
    // Easy feats are 101 to 104 and hard ones 201 to 203, of which raids can't count 203. The goal of a feat is its id times ten.
    private const string Easy = "Easy";
    private const string Hard = "Hard";
    private const int Uncounted = 203;
    private const int FirstMilestone = 301;
    private const int SecondMilestone = 302;

    // A Wednesday.
    private static readonly DateTimeOffset s_now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_midnight = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_monday = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_player_gets_a_feat_of_each_tier_and_every_milestone_and_keeps_them_for_the_day()
    {
        InventoryStore store = Create();
        Assert.Null(store.Inventory.Feats);

        Changeset changes = store.RefreshFeats(s_now);

        IReadOnlyList<QuestState> feats = store.QuestsResponse().Quests;
        Assert.Equal([1, 2, 3, 3], feats.Select(feat => feat.GameAssetId / 100));
        Assert.All(feats, feat => Assert.Equal((QuestStatuses.Accepted, 0, 0), (feat.State, feat.Objectives.Count, feat.Edges.Count)));
        Assert.Equal([Unix(s_midnight), Unix(s_midnight), Unix(s_monday), Unix(s_monday)], feats.Select(feat => feat.ExpiresAt));
        Assert.Equal(feats.Select(feat => (feat.InstanceId, feat.GameAssetId, feat.ExpiresAt)),
            changes.Quests.Created.Select(feat => (feat.QuestInstanceId, feat.QuestGameAssetId, feat.ExpiresAt)));

        InventoryStore restarted = Reload(store.Catalog);
        Assert.Empty(restarted.RefreshFeats(s_midnight.AddSeconds(-1)).Quests.Created);
        Assert.Equal(feats.Select(feat => feat.InstanceId), restarted.QuestsResponse().Quests.Select(feat => feat.InstanceId));
    }

    [Fact]
    public void A_new_day_brings_new_feats_and_a_new_week_new_milestones_without_the_old_points()
    {
        InventoryStore store = Create(coins: 3);
        _ = store.RefreshFeats(s_now);
        IReadOnlyList<QuestState> before = store.QuestsResponse().Quests;

        Changeset day = store.RefreshFeats(s_midnight);

        IReadOnlyList<QuestState> after = store.QuestsResponse().Quests;
        Assert.Equal(2, day.Quests.Created.Count);
        Assert.Empty(day.Items.Deleted);
        Assert.Empty(before.Take(2).Select(feat => feat.InstanceId).Intersect(after.Select(feat => feat.InstanceId)));
        Assert.Equal(before.Skip(2).Select(feat => feat.InstanceId), after.Skip(2).Select(feat => feat.InstanceId));
        Assert.Equal(3, Coins(store));

        // The list of items leaves the points out before anything asks for the feats.
        long coins = store.Catalog.CoinsAssetId;
        Assert.Contains(store.Items(s_monday.AddSeconds(-1)), item => item.GameAssetId == coins);
        Assert.DoesNotContain(store.Items(s_monday), item => item.GameAssetId == coins);
        Changeset week = store.RefreshFeats(s_monday);
        Assert.Equal(4, week.Quests.Created.Count);
        Assert.Single(week.Items.Deleted);
        Assert.Equal(0, Coins(store));
    }

    [Theory]
    [InlineData(RaidOutcomes.Extracted)]
    [InlineData(RaidOutcomes.Lost)]
    public void A_raid_moves_feats_on_and_pays_them_and_the_milestones_they_reach_once(string outcome)
    {
        InventoryStore store = Create();
        _ = store.RefreshFeats(s_now);
        (int easy, int hard) = Daily(store);

        Settle(store, outcome, new QuestProgress(easy, easy * 10, 3), new QuestProgress(hard, hard * 10, 9));

        Assert.Equal([(QuestStatuses.Accepted, 3), (QuestStatuses.Completed, 5), (QuestStatuses.Completed, 3), (QuestStatuses.Accepted, 0)], Progress(store));
        Assert.Equal((3, 50 + 250), (Coins(store), Wires(store)));

        InventoryStore restarted = Reload(store.Catalog);
        Settle(restarted, outcome, new QuestProgress(easy, easy * 10, 5), new QuestProgress(hard, hard * 10, 5));

        Assert.Equal([(QuestStatuses.Completed, 5), (QuestStatuses.Completed, 5), (QuestStatuses.Completed, 3), (QuestStatuses.Completed, 4)], Progress(restarted));
        Assert.Equal((4, 50 + 250 + 15 + 250), (Coins(restarted), Wires(restarted)));
    }

    [Fact]
    public void The_feats_a_player_took_into_a_raid_count_when_it_ends_after_their_day()
    {
        InventoryStore store = Create(coins: 2);
        _ = store.RefreshFeats(s_now);
        int easy = Daily(store).Easy;
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);

        Assert.Equal([easy, Daily(store).Hard, FirstMilestone, SecondMilestone], loadout.Quests.Select(quest => quest.QuestId));
        Assert.Equal([new ItemAssetAmount(store.Catalog.CoinsAssetId, 2)], loadout.QuestItemsInStash);
        Assert.Same(Changeset.Empty, store.RefreshFeats(s_midnight));
        Refused("inventory_reserved_for_raid", store.RerollFeat(store.QuestsResponse().Quests[0].InstanceId, s_now));
        _ = store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Extracted, []) { Quests = [new QuestProgress(easy, easy * 10, 5)] }, s_midnight);

        Assert.Equal((3, 15 + 250), (Coins(store), Wires(store)));
        Assert.Equal(2, store.RefreshFeats(s_midnight).Quests.Created.Count);
    }

    [Fact]
    public void A_feat_whose_reward_has_no_room_stays_open_until_there_is()
    {
        InventoryStore store = Create();
        _ = store.RefreshFeats(s_now);
        int easy = Daily(store).Easy;
        IReadOnlyList<OwnedItem> full = [.. Enumerable.Range(0, store.Catalog.StashCapacity(store.Inventory.Stash)).Select(_ => Item(ItemTechnicalNames.MetalParts, 1000))];
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = full } }, store.Inventory.Revision);

        Settle(store, RaidOutcomes.Extracted, new QuestProgress(easy, easy * 10, 5));
        Assert.Equal((QuestStatuses.Accepted, 5), Progress(store).First());

        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);
        Settle(store, RaidOutcomes.Lost);
        Assert.Equal((QuestStatuses.Completed, 5), Progress(store).First());
    }

    [Fact]
    public void Swapping_a_feat_gives_another_of_its_tier_as_often_as_a_day_allows()
    {
        InventoryStore store = Create();
        _ = store.RefreshFeats(s_now);
        List<int> had = [Daily(store).Easy];
        int hard = Daily(store).Hard;
        for (int left = 1; left >= 0; left--)
        {
            Assert.Equal(new QuestRerollCost(left + 1, 0, 0), store.RerollCost(s_now));
            RerollQuestResponse reply = Assert.IsType<RerollQuestResponse>(store.RerollFeat(store.QuestsResponse().Quests[0].InstanceId, s_now).Body);

            CreatedQuest created = Assert.Single(reply.Changeset.Quests.Created);
            Assert.Equal((Daily(store).Easy, Unix(s_midnight), QuestStatuses.Accepted), (created.QuestGameAssetId, created.ExpiresAt, created.QuestState));
            Assert.Equal(left, reply.NextCost.RerollsRemainingToday);
            had.Add(created.QuestGameAssetId);
        }

        Assert.Equal(3, had.Distinct().Count());
        Assert.All(had, feat => Assert.Equal(1, feat / 100));
        Assert.Equal(hard, Daily(store).Hard);
        Refused("no_rerolls_left", store.RerollFeat(store.QuestsResponse().Quests[0].InstanceId, s_now));
        Refused("unknown_quest", store.RerollFeat(store.QuestsResponse().Quests[2].InstanceId, s_now));
        Refused("unknown_quest", store.RerollFeat(store.QuestsResponse().Quests[0].InstanceId, s_midnight));
        Assert.Equal(2, store.RerollCost(s_midnight).RerollsRemainingToday);
    }

    [Fact]
    public void A_finished_feat_cannot_be_swapped()
    {
        InventoryStore store = Create();
        _ = store.RefreshFeats(s_now);
        Assert.Null(store.FinishFeats(null, s_now));

        Refused("quest_already_completed", store.RerollFeat(store.QuestsResponse().Quests[0].InstanceId, s_now));
        Assert.Equal((4, 15 + 50 + 250 + 250), (Coins(store), Wires(store)));
    }

    [Fact]
    public void Players_get_different_feats_and_never_one_raids_cannot_count()
    {
        FeatContent feats = Create().Catalog.Feats;
        FeatBook book = new(feats);

        PlayerFeats[] players = [.. Enumerable.Range(1, 60).Select(player => book.At(player, null, s_now, "tag")!)];

        Assert.Equal([101, 102, 103, 104], players.Select(player => player.Daily[0].QuestId).Distinct().Order());
        Assert.Equal([201, 202], players.Select(player => player.Daily[1].QuestId).Distinct().Order());
        Assert.Contains(feats.All, feat => feat.Id == Uncounted);
    }

    [Fact]
    public void Without_feats_the_menu_gets_none()
    {
        InventoryStore store = Create(enabled: false);

        Assert.Same(Changeset.Empty, store.RefreshFeats(s_now));
        Assert.Empty(store.QuestsResponse().Quests);
        Assert.Equal(0, store.RerollCost(s_now).RerollsRemainingToday);
        Assert.Null(store.Inventory.Feats);

        // Turned off later, a player's feats rest.
        InventoryStore had = Create();
        _ = had.RefreshFeats(s_now);
        InventoryStore off = Create(enabled: false);
        Assert.NotNull(off.Inventory.Feats);
        Assert.Empty(off.QuestsResponse().Quests);
        Assert.Empty(off.Reserve(Guid.NewGuid().ToString("D")).Quests);
    }

    [Fact]
    public void Feats_the_content_no_longer_has_are_replaced()
    {
        InventoryStore store = Create();
        _ = store.RefreshFeats(s_now);
        PlayerFeats feats = store.Inventory.Feats!;
        store.Import(store.Inventory with { Feats = feats with { Daily = [feats.Daily[0] with { QuestId = 999 }, feats.Daily[1]] } }, store.Inventory.Revision);

        Assert.Equal(3, store.QuestsResponse().Quests.Count);
        _ = store.RefreshFeats(s_now);
        Assert.Equal(4, store.QuestsResponse().Quests.Count);
    }

    [Fact]
    public void Content_that_changes_within_the_day_pays_nothing_twice()
    {
        InventoryStore store = Create();
        _ = store.RefreshFeats(s_now);
        Assert.Null(store.FinishFeats(null, s_now));
        long paid = Wires(store);
        PlayerFeats feats = store.Inventory.Feats!;
        store.Import(store.Inventory with
        {
            Feats = feats with { Daily = [feats.Daily[0] with { QuestId = 999 }, feats.Daily[1]], Milestones = [feats.Milestones[0] with { QuestId = 998 }, feats.Milestones[1]], Rerolls = 1 },
        }, store.Inventory.Revision);

        _ = store.RefreshFeats(s_now);

        Assert.Equal([QuestStatuses.Accepted, QuestStatuses.Completed, QuestStatuses.Accepted, QuestStatuses.Completed], Progress(store).Select(feat => feat.State));
        Assert.Equal((feats.Daily[1].QuestId, paid), (Daily(store).Hard, Wires(store)));
        Assert.Equal([999], store.Inventory.Feats!.Seen);
        Assert.Equal(1, store.RerollCost(s_now).RerollsRemainingToday);
    }

    [Fact]
    public void Swapping_never_gives_the_same_feat_back()
    {
        InventoryStore store = Create();
        _ = store.RefreshFeats(s_now);

        // The hard tier has two feats raids can count.
        for (int swap = 0; swap < 2; swap++)
        {
            int had = Daily(store).Hard;
            RerollQuestResponse reply = Assert.IsType<RerollQuestResponse>(store.RerollFeat(store.QuestsResponse().Quests[1].InstanceId, s_now).Body);
            Assert.Equal(201 + 202 - had, Assert.Single(reply.Changeset.Quests.Created).QuestGameAssetId);
        }
    }

    [Fact]
    public async Task The_menu_gets_and_swaps_feats()
    {
        await using HostHarness host = new();
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        JsonElement listed = await HostHarness.Json(await host.Get(ProgressionPaths.Quests, bearer));
        FeatContent feats = host.Catalog.Feats;
        HashSet<int> daily = [.. feats.Daily.Select(feat => feat.Id)];
        string[] instances = [.. listed.GetProperty("quests").EnumerateArray().Where(quest => daily.Contains(quest.GetProperty("gameAssetId").GetInt32())).Select(quest => quest.GetProperty("instanceId").GetString()!)];
        Assert.Equal(3, instances.Length);

        JsonElement cost = await HostHarness.Json(await host.Get(ProgressionPaths.QuestRerollCost, bearer));
        Assert.Equal((feats.Rerolls, 0, 0), (cost.GetProperty("rerollsRemainingToday").GetInt32(), cost.GetProperty("costGameAssetId").GetInt32(), cost.GetProperty("costAmount").GetInt32()));
        Assert.Equal(HttpStatusCode.OK, (await host.Post(ProgressionPaths.ReconcileQuests, new { }, bearer)).StatusCode);

        JsonElement swapped = await HostHarness.Json(await host.Post(ProgressionPaths.RerollQuest, new RerollQuestRequest(instances[0]), bearer));
        Assert.Equal(feats.Rerolls - 1, swapped.GetProperty("nextCost").GetProperty("rerollsRemainingToday").GetInt32());
        Assert.Equal(1, swapped.GetProperty("changeset").GetProperty("quests").GetProperty("created").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await host.Post($"{ProgressionPaths.Quests}/{instances[1]}/reroll", new { }, bearer)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Post(ProgressionPaths.RerollQuest, new RerollQuestRequest(instances[0]), bearer)).StatusCode);
        Assert.Contains("\"refused_quest_change\":\"reroll\"", host.Log, StringComparison.Ordinal);
    }

    [RealDataFact]
    public void Every_shipped_feat_and_milestone_pays_into_the_wallet()
    {
        InventoryStore store = Reload(TestCatalog.Real);
        FeatContent feats = store.Catalog.Feats;
        _ = store.RefreshFeats(s_now);
        PlayerFeats all = store.Inventory.Feats! with { Daily = [.. feats.Daily.Select(feat => new PlayerQuestState(feat.Id, QuestStatuses.Accepted, [], "tag", 1))] };

        PlayerInventory paid = all.Daily.Aggregate(store.Inventory with { Feats = all },
            (inventory, feat) => new InventoryRules(store.Catalog).CompleteFeats(inventory, feat, "tag", 1));

        Assert.All([.. paid.Feats!.Daily, .. paid.Feats.Milestones], feat => Assert.Equal(QuestStatuses.Completed, feat.State));
        Assert.Equal((13 * 15) + (13 * 25) + (10 * 50) + (3 * 250), paid.Wallet.Single(item => item.Type == feats.Currencies[0]).Quantity);
        Assert.Equal(13 + (13 * 2) + (10 * 3), paid.Wallet.Single(item => item.Type == feats.Currencies[1]).Quantity);
        store.Import(paid, store.Inventory.Revision);
    }

    [Fact]
    public void The_console_shows_and_moves_a_players_feats()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        InventoryCatalog catalog = Create().Catalog;
        using PlayerRegistry players = new(_database.Store, accounts, catalog, new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));
        InventoryStore store = players.Find(TestDatabase.UserId)!.Inventory;
        Run("list");
        (int easy, int hard) = Daily(store);

        Run($"complete {hard}");
        Assert.Equal([QuestStatuses.Accepted, QuestStatuses.Completed, QuestStatuses.Completed, QuestStatuses.Accepted], Progress(store).Select(feat => feat.State));
        Run($"reset quest {hard}");
        Assert.Equal([QuestStatuses.Accepted, QuestStatuses.Accepted, QuestStatuses.Completed, QuestStatuses.Accepted], Progress(store).Select(feat => feat.State));
        Run("roll all");
        Assert.NotEqual(easy, Daily(store).Easy);
        Assert.NotEqual(hard, Daily(store).Hard);
        Run("complete 301");
        Run("complete");

        string log = output.ToString();
        Assert.Contains($"Quest {easy} ({easy}, Easy): 0 of 5, open, until ", log, StringComparison.Ordinal);
        Assert.Contains("tester can swap 2 more feats today.", log, StringComparison.Ordinal);
        Assert.Contains($"Quest {hard} is completed for tester.", log, StringComparison.Ordinal);
        Assert.Contains($"Quest {hard} is reset for tester.", log, StringComparison.Ordinal);
        Assert.Contains("Every feat is swapped for another one for tester.", log, StringComparison.Ordinal);
        Assert.Contains("tester has no feat 301 today.", log, StringComparison.Ordinal);
        Assert.Contains("Use feat <account> list", log, StringComparison.Ordinal);
        return;

        void Run(string command) => console.ExecuteCommand("feat tester " + command, () => { });
    }

    private static long Unix(DateTimeOffset time) => time.ToUnixTimeSeconds();

    private static (int Easy, int Hard) Daily(InventoryStore store) => store.Inventory.Feats!.Daily is [var easy, var hard] ? (easy.QuestId, hard.QuestId) : default;

    private static IEnumerable<(string State, int Amount)> Progress(InventoryStore store) =>
        store.QuestsResponse().Quests.Select(feat => (feat.State, feat.Objectives.Sum(goal => goal.Amount)));

    private static long Coins(InventoryStore store) => store.Inventory.Wallet.Sum(item => item.Quantity);

    private static long Wires(InventoryStore store) => store.Inventory.Stash.Items.Where(item => item.Type == ItemTechnicalNames.Wires).Sum(item => item.Quantity);

    private static OwnedItem Item(string type, long quantity) =>
        new(Guid.NewGuid().ToString("D"), type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    private static void Refused(string error, ServiceReply reply) => Assert.Equal(error, Assert.IsType<ErrorResponse>(reply.Body).Error);

    private static void Settle(InventoryStore store, string outcome, params IReadOnlyList<QuestProgress> progress)
    {
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);
        Assert.NotEqual(RaidSettlement.NotReserved, store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, outcome, []) { Quests = progress }, s_now));
    }

    // Two tiers and two milestones for 3 and 4 points, which are coins here. Feats ask for 5 pings, and pay wires and points.
    private InventoryStore Create(long coins = 0, bool enabled = true)
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        long points = SyntheticHost.Data.Names.Coins.AssetId;
        long wires = SyntheticHost.Asset(ItemTechnicalNames.Wires);
        TestQuests.Write(directory);
        TestQuests.WriteFeats(directory,
            [
                .. Enumerable.Range(101, 4).Select(id => TestQuests.Feat(id, Easy, TestQuests.Goal(id * 10, QuestActionTypes.Ping, 5), TestQuests.Reward((wires, 15), (points, 1)))),
                .. Enumerable.Range(201, 3).Select(id => TestQuests.Feat(id, Hard, TestQuests.Goal(id * 10, QuestActionTypes.Ping, 5) with { NotCounted = id == Uncounted },
                    TestQuests.Reward((wires, 50), (points, 3)))),
            ],
            [Milestone(FirstMilestone, 3), Milestone(SecondMilestone, 4)], enabled, rerolls: 2);
        InventoryStore store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
        store.Import(store.Inventory with
        {
            Stash = store.Inventory.Stash with { Items = [] },
            Wallet = coins == 0 ? [] : [Item(store.Catalog.TechnicalName(points), coins)],
        }, store.Inventory.Revision);
        return store;

        QuestDescription Milestone(int id, int amount) => TestQuests.Feat(id, "Milestone",
            TestQuests.Goal(id * 10, QuestActionTypes.Obtain, amount, (QuestParameters.Item, points.ToString(CultureInfo.InvariantCulture))), TestQuests.Reward((wires, 250))) with
        {
            Cadence = QuestCadences.Weekly,
        };
    }

    private InventoryStore Reload(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
