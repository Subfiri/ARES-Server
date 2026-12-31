using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>A player's quests: which they have, and what raids do to them.</summary>
public sealed class QuestTests : IDisposable
{
    private const int First = 1;
    private const int Second = 2;
    private const int Third = 3;
    private const int PingGoal = 11;
    private const int DeliverGoal = 12;

    private static readonly DateTimeOffset s_now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_new_player_sees_the_quests_nothing_comes_before()
    {
        InventoryStore store = Create();

        QuestState quest = Assert.Single(store.QuestsResponse().Quests);
        Assert.Equal((First, QuestStatuses.Awaiting), (quest.GameAssetId, quest.State));
        Assert.Empty(quest.Objectives);
        Assert.True(Guid.TryParse(quest.InstanceId, out _));
        Assert.Equal(quest.InstanceId, Assert.Single(Create().QuestsResponse().Quests).InstanceId);
    }

    [Fact]
    public void Quests_open_once_every_quest_before_them_is_completed()
    {
        InventoryStore store = Create([Completed(First)]);
        Assert.Equal([(First, QuestStatuses.Completed), (Second, QuestStatuses.Awaiting)], store.QuestsResponse().Quests.Select(quest => (quest.GameAssetId, quest.State)));
        IReadOnlyList<QuestState> quests = store.QuestsResponse().Quests;
        Assert.Equal(new QuestInstanceEdge(quests[0].InstanceId, QuestStatuses.Completed), Assert.Single(quests[1].Edges));

        Assert.Equal([First, Second, Third], Create([Completed(First), Completed(Second)]).QuestsResponse().Quests.Select(quest => quest.GameAssetId));
    }

    [Fact]
    public void A_raid_gets_the_accepted_quests_and_the_items_for_them_in_the_stash()
    {
        InventoryStore store = Create([Accepted(First, 1), Completed(Second)]);
        long metal = store.Catalog.AssetId(ItemTechnicalNames.MetalParts);

        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);

        AcceptedQuest quest = Assert.Single(loadout.Quests);
        Assert.Equal(First, quest.QuestId);
        Assert.Equal([new QuestGoalAmount(PingGoal, 1)], quest.Goals);
        Assert.Equal([new ItemAssetAmount(metal, 7)], loadout.QuestItemsInStash);
        // The reservation comes back whole from the database after a restart.
        Assert.True(InventorySnapshots.Same(loadout, Reload(store.Catalog).Reserve(ticket)));
    }

    [Theory]
    [InlineData(RaidOutcomes.Extracted)]
    [InlineData(RaidOutcomes.Lost)]
    [InlineData(RaidOutcomes.Returned)]
    public void A_raid_moves_its_goals_on_whatever_its_end(string outcome)
    {
        InventoryStore store = Create([Accepted(First, 1)]);

        Settle(store, outcome, new QuestProgress(First, PingGoal, 2));

        Assert.Equal([new QuestObjectiveState(2, PingGoal)], Quest(store, First).Objectives);
        Assert.Equal([new QuestObjectiveState(2, PingGoal)], Quest(Reload(store.Catalog), First).Objectives);
    }

    [Fact]
    public void Progress_never_goes_back_or_beyond_the_goal()
    {
        InventoryStore store = Create([Accepted(First, 2)]);

        Settle(store, RaidOutcomes.Lost, new QuestProgress(First, PingGoal, 1));
        Assert.Equal(2, Assert.Single(Quest(store, First).Objectives).Amount);

        Settle(store, RaidOutcomes.Lost, new QuestProgress(First, PingGoal, 50));
        Assert.Equal(3, Assert.Single(Quest(store, First).Objectives).Amount);
    }

    [Fact]
    public void Progress_a_raid_does_not_count_is_left_out()
    {
        InventoryStore store = Create([Accepted(First, 1), Completed(Second)]);

        Settle(store, RaidOutcomes.Extracted, new QuestProgress(First, DeliverGoal, 2), new QuestProgress(First, 999, 1), new QuestProgress(Second, 21, 1),
            new QuestProgress(Third, 31, 1), new QuestProgress(999, 9991, 1));

        Assert.Equal([new QuestObjectiveState(1, PingGoal)], Quest(store, First).Objectives);
        Assert.Empty(Quest(store, Second).Objectives);
    }

    [Theory]
    [InlineData(RaidOutcomes.Extracted)]
    [InlineData(RaidOutcomes.Lost)]
    public void A_quest_behind_a_hidden_one_opens_once_a_raid_did_what_that_asks_for(string outcome)
    {
        InventoryStore store = CreateHidden();
        Assert.Equal([(First, QuestStatuses.Accepted)], States(store));

        // Another raid without it changes nothing.
        Settle(store, outcome);
        Assert.Empty(store.Inventory.Quests);

        string ticket = Guid.NewGuid().ToString("D");
        AcceptedQuest taken = Assert.Single(store.Reserve(ticket).Quests);
        Assert.Equal(First, taken.QuestId);
        Assert.Empty(taken.Goals);
        store.Release(ticket);
        Settle(store, outcome, new QuestProgress(First, PingGoal, 1));

        Assert.Equal([(First, QuestStatuses.Completed), (Second, QuestStatuses.Awaiting)], States(store));
        Assert.Equal(States(store), States(Reload(store.Catalog)));
        Assert.Empty(store.Reserve(Guid.NewGuid().ToString("D")).Quests);
    }

    [Fact]
    public void A_hidden_quest_done_in_part_goes_on_in_the_next_raid()
    {
        InventoryStore store = CreateHidden(visits: 2);

        Settle(store, RaidOutcomes.Lost, new QuestProgress(First, PingGoal, 1));
        Assert.Equal([(First, QuestStatuses.Accepted)], States(store));

        Settle(store, RaidOutcomes.Lost, new QuestProgress(First, PingGoal, 2));
        Assert.Equal([(First, QuestStatuses.Completed), (Second, QuestStatuses.Awaiting)], States(store));
    }

    [Theory]
    [InlineData(QuestStatuses.Accepted)]
    [InlineData(QuestStatuses.Completed)]
    public void A_player_who_has_the_quest_behind_a_hidden_one_keeps_it(string state)
    {
        InventoryStore store = CreateHidden();
        store.Import(store.Inventory with { Quests = [new PlayerQuestState(Second, state, [], "tag", 1)] }, store.Inventory.Revision);

        Assert.Equal([(First, QuestStatuses.Accepted), (Second, state)], States(Reload(store.Catalog)));
    }

    [Fact]
    public void Players_cannot_change_a_hidden_quest_but_an_operator_can_accept_the_one_behind_it()
    {
        InventoryStore store = CreateHidden();
        string hidden = Quest(store, First).InstanceId;

        Assert.Equal(404, store.AcceptQuest(hidden, s_now).StatusCode);
        Assert.Equal(404, store.CompleteQuest(hidden, s_now).StatusCode);
        Assert.Null(store.StartQuest(store.Catalog.Quests.Single(quest => quest.Id == Second), s_now));

        Assert.Equal([(First, QuestStatuses.Accepted), (Second, QuestStatuses.Accepted)], States(store));
    }

    [Theory]
    [InlineData(RaidOutcomes.Extracted)]
    [InlineData(RaidOutcomes.Lost)]
    public void A_quest_that_completes_itself_gives_its_reward_after_the_raid(string outcome)
    {
        InventoryStore store = CreateSelfCompleting();
        Assert.Equal(200, store.AcceptQuest(Quest(store, First).InstanceId, s_now).StatusCode);

        Settle(store, outcome, new QuestProgress(First, PingGoal, 2));
        Assert.Equal((QuestStatuses.Accepted, 0), (Quest(store, First).State, Ducks(store)));
        Settle(store, outcome, new QuestProgress(First, PingGoal, 3));
        Assert.Equal((QuestStatuses.Completed, 1), (Quest(store, First).State, Ducks(store)));

        // Once.
        Settle(store, outcome);
        Assert.Equal(1, Ducks(Reload(store.Catalog)));
    }

    [Fact]
    public void A_quest_that_completes_itself_waits_for_room_in_the_stash()
    {
        InventoryStore store = CreateSelfCompleting();
        Assert.Equal(200, store.AcceptQuest(Quest(store, First).InstanceId, s_now).StatusCode);
        OwnedItem[] full = [.. Enumerable.Range(0, store.Catalog.StashCapacity(store.Inventory.Stash))
            .Select(_ => new OwnedItem(Guid.NewGuid().ToString("D"), ItemTechnicalNames.MetalParts, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0))];
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = full } }, store.Inventory.Revision);

        Settle(store, RaidOutcomes.Lost, new QuestProgress(First, PingGoal, 3));
        Assert.Equal((QuestStatuses.Accepted, 0), (Quest(store, First).State, Ducks(store)));

        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = full[1..] } }, store.Inventory.Revision);
        Settle(store, RaidOutcomes.Lost);
        Assert.Equal((QuestStatuses.Completed, 1), (Quest(store, First).State, Ducks(store)));
    }

    [Fact]
    public void A_quest_that_completes_itself_and_that_no_raid_can_count_is_done_when_accepted()
    {
        InventoryStore store = CreateSelfCompleting(counted: false);

        Assert.Equal(200, store.AcceptQuest(Quest(store, First).InstanceId, s_now).StatusCode);

        Assert.Equal((QuestStatuses.Completed, 1), (Quest(store, First).State, Ducks(store)));
        Assert.Equal([new QuestObjectiveState(3, PingGoal)], Quest(store, First).Objectives);
    }

    private static long Ducks(InventoryStore store) => store.Inventory.Stash.Items.Where(item => item.Type == ItemTechnicalNames.RubberDuck).Sum(item => item.Quantity);

    private static IEnumerable<(int, string)> States(InventoryStore store) => store.QuestsResponse().Quests.Select(quest => (quest.GameAssetId, quest.State));

    private static PlayerQuestState Accepted(int quest, int pings) => new(quest, QuestStatuses.Accepted, [new QuestGoalAmount(PingGoal, pings)], "tag", 1);

    private static PlayerQuestState Completed(int quest) => new(quest, QuestStatuses.Completed, [], "tag", 1);

    private static QuestState Quest(InventoryStore store, int id) => store.QuestsResponse().Quests.Single(quest => quest.GameAssetId == id);

    private static void Settle(InventoryStore store, string outcome, params IReadOnlyList<QuestProgress> progress)
    {
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);
        Assert.NotEqual(RaidSettlement.NotReserved, store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, outcome, []) { Quests = progress }, s_now));
    }

    // A hidden quest that asks for visits, and one that waits for it.
    private InventoryStore CreateHidden(int visits = 1)
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        TestQuests.Write(directory,
            TestQuests.HiddenQuest(First, [], TestQuests.Goal(PingGoal, QuestActionTypes.VisitPoi, visits, (QuestParameters.Area, "5"))),
            TestQuests.Quest(Second, [First], TestQuests.Goal(21, QuestActionTypes.Photo)));
        return Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
    }

    // A quest for pings that gives a duck as soon as they are done, and an empty stash.
    private InventoryStore CreateSelfCompleting(bool counted = true)
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        TestQuests.Write(directory, TestQuests.Quest(First, [], TestQuests.Goal(PingGoal, QuestActionTypes.Ping, 3) with { NotCounted = !counted }) with
        {
            AutoComplete = true,
            CompleteRewardPackage = TestQuests.Reward((SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), 1)),
        });
        InventoryStore store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);
        return store;
    }

    // Three quests, one after the other; the first asks for pings and metal parts.
    private InventoryStore Create(IReadOnlyList<PlayerQuestState>? quests = null)
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        TestQuests.Write(directory,
            TestQuests.Quest(First, [],
                TestQuests.Group(10, QuestObjectiveNodeKinds.AllOf, PingGoal, DeliverGoal),
                TestQuests.Goal(PingGoal, QuestActionTypes.Ping, 3),
                TestQuests.Goal(DeliverGoal, QuestActionTypes.Deliver, 5, (QuestParameters.Item, SyntheticHost.Asset(ItemTechnicalNames.MetalParts).ToString(System.Globalization.CultureInfo.InvariantCulture)))),
            TestQuests.Quest(Second, [First], TestQuests.Goal(21, QuestActionTypes.Photo)),
            TestQuests.Quest(Third, [First, Second], TestQuests.Goal(31, QuestActionTypes.Photo)));
        InventoryCatalog catalog = SyntheticHost.CatalogOf(AresContent.Load(directory));
        InventoryStore store = Reload(catalog);
        if (quests is null)
        {
            return store;
        }

        OwnedItem metal = new(Guid.NewGuid().ToString("D"), ItemTechnicalNames.MetalParts, 7, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);
        store.Import(store.Inventory with { Quests = quests, Stash = store.Inventory.Stash with { Items = [metal] } }, store.Inventory.Revision);
        return Reload(catalog);
    }

    private InventoryStore Reload(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
