using Ares.Common.Game.Content;
using Ares.Common.Game.Events;
using Ares.Common.Game.Expeditions;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Projects;
using Ares.Common.Game.Quests;
using Ares.Common.Game.Skills;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Persistence;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

/// <summary>The Expeditions: signing up, what a departure takes, keeps and gives, and the copies of the account.</summary>
public sealed class ExpeditionTests : IDisposable
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    // Two windows: one that runs now for another day, and one in ten days.
    private static readonly ExpeditionSeason s_window = Window(7, -1, 1);
    private static readonly ExpeditionSeason s_later = Window(8, 10, 12);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Signing_up_needs_a_built_caravan_and_an_open_window_and_leaving_its_end()
    {
        InventoryStore store = Create(LiveEventStates.Dates, windows: [s_window, s_later]);
        Assert.Equal(ExpeditionStates.NotStarted, State(store, s_now));
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = TestCaravans.First }, s_now)).Project!.ProjectId;
        Refused("project_goals_not_met", TestCaravans.SignUp(store, TestCaravans.First, project, s_now));
        Assert.Equal(ExpeditionStates.InProgress, State(store, s_now));

        Assert.Equal(project, TestCaravans.Build(store, TestCaravans.First, s_now));
        Assert.Equal(ExpeditionStates.Ready, State(store, s_now));
        DateTimeOffset between = s_now.AddDays(5);
        Refused("no_departure_window", TestCaravans.SignUp(store, TestCaravans.First, project, between));
        Refused("expedition_not_departing", store.Depart(false, s_now));

        _ = Done(TestCaravans.SignUp(store, TestCaravans.First, project, s_now));
        long revision = store.Inventory.Revision;
        _ = Done(TestCaravans.SignUp(store, TestCaravans.First, project, s_now));
        Assert.Equal(revision, store.Inventory.Revision);
        Assert.Equal(ExpeditionStates.Committed, State(store, s_now));
        Refused("expedition_not_departing", store.Depart(false, s_now));
        Assert.Equal(0, store.Expeditions(s_now).Status.LastChanceWindowId);

        ExpeditionStatus leaving = store.Expeditions(between).Status;
        Assert.Equal((ExpeditionStates.Depart, s_window.Id, 0, 0, 1), (leaving.State, leaving.LastChanceWindowId, leaving.CompletedExpeditions, leaving.CurrentTier, leaving.NextTier));
        Left(store.Depart(false, between));
        Assert.Equal((ExpeditionStates.NotStarted, s_window.EndAt), (State(store, between), store.Inventory.Expeditions!.DepartedAt));
    }

    [Fact]
    public void An_Expedition_waits_for_its_level_and_its_turn()
    {
        InventoryStore store = Create(LiveEventStates.On, level: 5);
        Refused("project_not_open", store.StartProject(new ProjectRequest { ProjectAssetId = TestCaravans.First }, s_now));
        Assert.DoesNotContain(store.Snapshot.Items, item => item.GameAssetId == TestExpeditions.UnlockItem);

        store.SetExperience(store.Catalog.Levels.ExperienceAt(5));

        Assert.Contains(store.Snapshot.Items, item => item.GameAssetId == TestExpeditions.UnlockItem);
        Refused("project_not_open", store.StartProject(new ProjectRequest { ProjectAssetId = TestCaravans.Second }, s_now));
        _ = Done(store.StartProject(new ProjectRequest { ProjectAssetId = TestCaravans.First }, s_now));

        // Off, there is nothing to see of it, and the caravan waits.
        store.Catalog.Events.Switch(store.Catalog.Events.All[0], LiveEventStates.Off);
        Assert.Empty(store.ProjectsResponse(s_now).Projects);
        Assert.Equal(ExpeditionStates.Unspecified, State(store, s_now));
        ProjectTable table = store.GameData(s_now).Projects;
        Assert.Equal((3000, true), (Assert.Single(table.Projects).Id, table.ExpeditionWindows is null));
        store.Catalog.Events.Switch(store.Catalog.Events.All[0], LiveEventStates.On);
        Assert.Equal(ExpeditionStates.InProgress, State(store, s_now));
        Assert.Equal(2, store.GameData(s_now).Projects.ExpeditionWindows!.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_departure_takes_what_it_should_and_keeps_the_rest(bool resetQuests)
    {
        InventoryStore store = Ready(LiveEventStates.On);
        PlayerInventory before = Full(store);

        Left(store.Depart(resetQuests, s_now));

        PlayerInventory after = Reload(store.Catalog).Inventory;
        // Gone: what was in the stash and worn, the coins, the level, the skills, the stations and Scrappy, each back at what every account has.
        Assert.Equal([ItemTechnicalNames.RubberDuck], after.Stash.Items.Where(item => item.Type != ItemTechnicalNames.Oil).Select(item => item.Type));
        Assert.Equal(store.Catalog.FirstStashContainerAssetId, after.Stash.ContainerAssetId);
        Assert.Empty(after.Loadout.Backpack.Items);
        Assert.Null(after.Loadout.Shield);
        Assert.Equal([(SyntheticHost.PassCurrencies[0], 40L)], after.Wallet.Select(item => (item.Type, item.Quantity)));
        Assert.Equal((0, 0), (after.Experience, after.Skills.Count));
        Assert.Equal(store.Catalog.Workshop.StartingStations, after.Workshop!.Stations.Select(station => station.AssetId));
        Assert.Empty(after.Scrappy!.Finds);
        Assert.Empty(after.Scrappy.Food);
        Assert.Equal(resetQuests ? [] : before.Quests.Select(quest => quest.QuestId), after.Quests.Select(quest => quest.QuestId));

        // Kept.
        Assert.Equal(before.Stash.BonusContainerAssetId, after.Stash.BonusContainerAssetId);
        Assert.Equal(before.Cosmetics!.Owned, after.Cosmetics!.Owned);
        Assert.Equal(before.Cosmetics.Equipped, after.Cosmetics.Equipped);
        Assert.Equal(before.Unlocks.Order(), after.Unlocks.Order());
        Assert.Equal([null, 78], after.EmoteWheel!);
        PlayerMessage message = Assert.Single(after.Messages);
        Assert.Equal((1, 7), (message.Id, Assert.Single(message.Items).Amount));
        Assert.Equal(before.Stats, after.Stats);
        Assert.Equal([before.Stats, []], store.PlayerStats().ScopedPlayerStats.Select(scope => scope.PlayerStats));
        Assert.Equal(before.Rounds.Select(round => round.Id), after.Rounds.Select(round => round.Id));
        Assert.Equal((before.KnownRaidsPlayed, before.KnownRaidsExtracted), (after.KnownRaidsPlayed, after.KnownRaidsExtracted));
        Assert.Equal(before.CodexTexts.Append(1).Order(), after.CodexTexts.Append(1).Distinct().Order());
        Assert.Equal(resetQuests, after.CodexTexts.Contains(1));
        Assert.Equal(before.OfferTransactions, after.OfferTransactions);
        Assert.Equal(before.SetAside!.Items, after.SetAside!.Items);
        Assert.Equal(before.Projects!.Of(3000)!.Goals, after.Projects!.Of(3000)!.Goals);

        // Gained: three oil for the one part of the challenge that is done, a skill point for every 100 that the 250 coins and the items are worth, up
        // to three, the first buff, and the first container.
        Assert.Equal(3, Count(after, ItemTechnicalNames.Oil));
        Assert.Equal(new PlayerExpeditions(1, 1, 3, s_now.ToUnixTimeSeconds()), after.Expeditions);
        Assert.Equal(TestCaravans.Containers[0], after.Stash.ExpeditionContainerAssetId);
        PlayerProjectState departed = after.Projects.Of(TestCaravans.First)!;
        Assert.Equal((true, true, 0), (departed.Departed, departed.Completed, departed.Goals.Count));
        Assert.Empty(after.Projects.Quests);
        Assert.Equal(ProjectStates.Departed, store.ProjectsResponse(s_now).Projects.Single(project => project.ProjectAssetId == TestCaravans.First).State);
        Assert.Equal(before.Revision + 1, after.Revision);
    }

    [Fact]
    public void A_departure_takes_more_when_the_content_says_so()
    {
        InventoryStore store = Ready(LiveEventStates.On, takes: true);
        _ = Full(store);

        Left(store.Depart(false, s_now));

        Assert.Equal(store.Catalog.FirstBonusContainerAssetId, store.Inventory.Stash.BonusContainerAssetId);
        Assert.Empty(store.Inventory.OfferTransactions);
    }

    [Fact]
    public void Nobody_leaves_twice_or_from_a_raid()
    {
        InventoryStore store = Ready(LiveEventStates.On);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket, now: s_now);
        Refused("inventory_reserved_for_raid", store.Depart(false, s_now));
        _ = store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []), s_now);

        // The same request again, and another one after the answer got lost.
        RequestKey key = new("a", new string('0', 64));
        Left(store.Once(key, () => store.Depart(false, s_now)));
        PlayerInventory after = store.Inventory;
        store.AddItem(ItemTechnicalNames.MetalParts, s_now, 5);
        ServiceReply again = store.Once(key, () => store.Depart(false, s_now));
        Assert.Equal((200, "{}"), (again.StatusCode, again.Body.ToString()));
        Left(store.Depart(true, s_now));

        Assert.Equal((after.Expeditions, 5L), (store.Inventory.Expeditions, Count(store.Inventory, ItemTechnicalNames.MetalParts)));
        ExpeditionCopyLine copy = Assert.Single(store.ExpeditionCopies());
        Assert.Equal((s_now.ToUnixTimeMilliseconds(), ExpeditionCopy.Departure), (copy.Time, copy.Reason));
    }

    [Fact]
    public void A_departure_that_cannot_be_saved_leaves_everything_as_it_was()
    {
        InventoryStore store = Ready(LiveEventStates.On);
        PlayerInventory before = Full(store);
        string saved = _database.InventoryJson;

        // Another Host changed the account after the last look at it.
        Assert.Throws<PersistenceConflictException>(() => store.Once(new RequestKey("a", new string('0', 64)), () =>
        {
            ServiceReply reply = store.Depart(false, s_now);
            _database.Accounts.UpdateOne(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Inc("inventoryVersion", 1L), cancellationToken: TestContext.Current.CancellationToken);
            return reply;
        }));

        Assert.Equal(saved, _database.InventoryJson);
        Assert.Empty(store.ExpeditionCopies());
        Assert.Equal(before.Revision, store.Inventory.Revision);
        Left(store.Depart(false, s_now));
        Assert.Single(store.ExpeditionCopies());
    }

    [Fact]
    public void An_operator_puts_the_account_back_and_forth()
    {
        InventoryStore store = Ready(LiveEventStates.On);
        PlayerInventory before = Full(store);
        Left(store.Depart(true, s_now));
        PlayerInventory after = store.Inventory;

        Assert.Null(store.RestoreExpeditionCopy(Assert.Single(store.ExpeditionCopies()), s_now.AddHours(1)));

        PlayerInventory restored = Reload(store.Catalog).Inventory;
        Assert.Null(restored.Expeditions!.SignedUp);
        Assert.Equal(Comparable(before), Comparable(restored));
        Assert.Equal(after.Revision + 1, restored.Revision);
        Assert.Equal(ExpeditionStates.Ready, State(store, s_now));

        IReadOnlyList<ExpeditionCopyLine> copies = store.ExpeditionCopies();
        Assert.Equal([ExpeditionCopy.Departure, ExpeditionCopy.Restore], copies.Select(copy => copy.Reason));
        Assert.Null(store.RestoreExpeditionCopy(copies[1], s_now.AddHours(2)));
        Assert.Equal(Comparable(after), Comparable(store.Inventory));

        _ = store.Reserve(Guid.NewGuid().ToString("D"), now: s_now);
        Assert.Equal("the player is in a raid, try again once it is over", store.RestoreExpeditionCopy(copies[0], s_now));
        Assert.Equal(3, store.ExpeditionCopies().Count);
        Assert.True(_database.Store.DeleteAccount(TestDatabase.UserId));
        Assert.Empty(_database.Store.ExpeditionCopies(TestDatabase.UserId));
        return;

        // Everything but what changes with every save.
        static string Comparable(PlayerInventory inventory) => System.Text.Json.JsonSerializer.Serialize(inventory with
        {
            Revision = 0,
            OperationReceipts = [],
            Expeditions = inventory.Expeditions is { } expeditions ? expeditions with { SignedUp = null } : null,
        }, InventoryStore.SerializationOptions);
    }

    [Fact]
    public void Skill_points_have_a_limit_for_each_departure_and_for_all()
    {
        InventoryStore store = Ready(LiveEventStates.On, coins: 1000);
        Left(store.Depart(false, s_now));
        Assert.Equal(3, store.Inventory.Expeditions!.SkillPoints);
        Assert.Equal(3, store.Catalog.SkillPointsEarned(store.Inventory));
        Assert.Equal(200, store.UpgradeSkill(SyntheticSkills.StrengthNode).StatusCode);

        Again(store, TestCaravans.Second, coins: 1000);

        Assert.Equal(new PlayerExpeditions(2, 2, 4, s_now.ToUnixTimeSeconds()), store.Inventory.Expeditions);
        Assert.Empty(store.Inventory.Skills);
    }

    [Fact]
    public void On_by_hand_the_first_Expedition_follows_the_last()
    {
        InventoryStore store = Ready(LiveEventStates.On);
        Left(store.Depart(false, s_now));
        Again(store, TestCaravans.Second);
        Assert.Equal(ExpeditionStates.NotStarted, State(store, s_now));

        Again(store, TestCaravans.First);

        Assert.Equal((3, 2), (store.Inventory.Expeditions!.Departed, store.Inventory.Expeditions.Tier));
        Assert.Equal([TestCaravans.First], store.Inventory.Projects!.Projects.Where(project => project.Departed).Select(project => project.ProjectId));
        Assert.Equal(3, Assert.Single(store.DepartedCounts(new DepartedCountsRequest([TestDatabase.UserId, TestDatabase.UserId])).Counts).Count);
        Assert.Equal([0, 3], store.DepartedCounts(new DepartedCountsRequest([5, TestDatabase.UserId])).Counts.Select(count => count.Count));
        Assert.Empty(store.DepartedCounts(new DepartedCountsRequest()).Counts);
    }

    [Fact]
    public void The_stash_grows_with_every_departure()
    {
        InventoryStore store = Ready(LiveEventStates.On);
        Left(store.Depart(false, s_now));
        int slots = store.Catalog.StashCapacity(store.Inventory.Stash);
        Assert.Equal(store.Catalog.BoughtStashCapacity(store.Inventory.Stash) + 1, slots);

        // The last slot is the Expedition stash's, and an item can go there.
        InventoryItem container = store.Snapshot.Items.Single(item => item.GameAssetId == TestCaravans.Containers[0]);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [.. Enumerable.Range(0, slots).Select(_ => Item(ItemTechnicalNames.RubberDuck, 1))] } }, store.Inventory.Revision);
        Assert.Single(store.Snapshot.Items.Single(item => item.InstanceId == container.Slots[0]).Slots);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);

        Again(store, TestCaravans.Second);
        Again(store, TestCaravans.First);

        Assert.Equal(TestCaravans.Containers[1], store.Inventory.Stash.ExpeditionContainerAssetId);
        Assert.Equal(slots + 1, store.Catalog.StashCapacity(store.Inventory.Stash));
    }

    [Fact]
    public void A_buff_lasts_until_an_Expedition_departs_without_the_player()
    {
        InventoryStore store = Ready(LiveEventStates.Dates, windows: [s_window, s_later, Window(9, 20, 22)]);
        DateTimeOffset left = s_now.AddDays(2);
        Left(store.Depart(false, left));
        Assert.Equal([1.5, 1.25, 1.1], store.Bonuses(left).Effects.Select(effect => effect.Amount));
        Assert.Equal((1, 2), (store.Expeditions(left).Status.CurrentTier, store.Expeditions(left).Status.NextTier));

        // The next one departs without them.
        DateTimeOffset missed = s_now.AddDays(13);
        Assert.Empty(store.Bonuses(missed).Effects);
        Assert.Equal((0, 1), (store.Expeditions(missed).Status.CurrentTier, store.Expeditions(missed).Status.NextTier));
        DateTimeOffset third = s_now.AddDays(21);
        string project = TestCaravans.Build(store, TestCaravans.Second, third);
        _ = Done(TestCaravans.SignUp(store, TestCaravans.Second, project, third));
        Left(store.Depart(false, s_now.AddDays(30)));
        Assert.Equal((2, 1), (store.Inventory.Expeditions!.Departed, store.Inventory.Expeditions.Tier));
    }

    [Fact]
    public void A_sign_up_counts_only_for_what_it_was_for()
    {
        InventoryStore store = Ready(LiveEventStates.Dates, windows: [s_window, s_later]);
        LiveEvent live = store.Catalog.Events.All[0];
        DateTimeOffset between = s_now.AddDays(5);
        Assert.Equal(ExpeditionStates.Depart, State(store, between));

        // Always open now: it is another departure, which the player has to sign up for.
        store.Catalog.Events.Switch(live, LiveEventStates.On);
        Assert.Equal(ExpeditionStates.Ready, State(store, between));
        Refused("expedition_not_departing", store.Depart(false, between));
        Assert.Null(store.SignUpForExpedition(between));
        Assert.Equal(ExpeditionStates.Depart, State(store, between));
        store.Catalog.Events.Switch(live, LiveEventStates.Dates);
        Assert.Equal(ExpeditionStates.Ready, State(store, between));

        // Who played on while it was off does not lose what they got.
        Assert.Equal("no window to sign up is open now", store.SignUpForExpedition(between));
        Assert.Null(store.SignUpForExpedition(s_now));
        store.Catalog.Events.Switch(live, LiveEventStates.Off);
        TestCaravans.Raid(store, TestCaravans.FirstChallenge, 1, s_now);
        store.Catalog.Events.Switch(live, LiveEventStates.Dates);
        Assert.Equal(ExpeditionStates.Ready, State(store, between));
        Assert.Equal("the player is not signed up", store.CancelExpedition());
    }

    [Fact]
    public void A_window_that_ends_later_than_it_did_takes_nobody_twice()
    {
        InventoryStore store = Ready(LiveEventStates.Dates, windows: [s_window]);
        Left(store.Depart(false, s_now.AddDays(2)));
        DateTimeOffset now = s_now.AddDays(3);

        InventoryStore longer = Reload(SyntheticHost.CatalogOf(TestCaravans.Write(Path.Combine(_database.Directory, "content"), LiveEventStates.Dates, windows: [s_window with { EndAt = now.AddDays(1).ToUnixTimeSeconds() }])));

        string project = TestCaravans.Build(longer, TestCaravans.Second, now);
        Refused("no_departure_window", TestCaravans.SignUp(longer, TestCaravans.Second, project, now));
        Assert.Equal(1, longer.Expeditions(now.AddDays(5)).Status.CurrentTier);
    }

    [Fact]
    public void What_was_set_aside_goes_the_way_of_what_it_is()
    {
        InventoryStore store = Ready(LiveEventStates.On, coins: 50);
        OwnedItem[] aside = [Item(ItemTechnicalNames.Coins, 100), Item(SyntheticHost.PassCurrencies[0], 3), Item("DA_Item_From_Another_Mod", 1), Item(ItemTechnicalNames.MetalParts, 4)];
        store.Import(store.Inventory with
        {
            SetAside = new PlayerSetAside { Items = aside, Unlocks = [77], Stations = [new PlayerStation(78, 0)], OfferTransactions = [new PlayerOfferTransaction(79, 0, 1)], ScrappyFinds = [new ScrappyFind(80, 1, 0)] },
        }, store.Inventory.Revision);

        Left(store.Depart(false, s_now));

        PlayerSetAside left = store.Inventory.SetAside!;
        Assert.Equal(aside[1..3], left.Items);
        Assert.Equal((1, 0, 1, 0), (left.Unlocks.Count, left.Stations.Count, left.OfferTransactions.Count, left.ScrappyFinds.Count));
        // The coins count for the skill points all the same.
        Assert.Equal(1, store.Inventory.Expeditions!.SkillPoints);
    }

    [Fact]
    public void A_buff_goes_into_the_raid_the_repairs_and_what_Scrappy_found()
    {
        InventoryStore store = Ready(LiveEventStates.On);
        Assert.Equal(RaidBonuses.None, Settled());
        Left(store.Depart(false, s_now));

        Assert.Equal(new RaidBonuses(0.5, 0.25), Settled());

        store.Import(store.Inventory with
        {
            Stash = store.Inventory.Stash with { Items = [] },
            Scrappy = store.Inventory.Scrappy! with { Finds = [new ScrappyFind(SyntheticHost.ScrappyFindId, 2, 0)] },
        }, store.Inventory.Revision);
        Assert.Equal(200, store.CollectScrappy(s_now).StatusCode);
        // Ten, and a tenth of them.
        Assert.Equal(11, Count(store.Inventory, ItemTechnicalNames.MetalParts));
        return;

        // What a raid hears, and that the reservation keeps it.
        RaidBonuses Settled()
        {
            string ticket = Guid.NewGuid().ToString("D");
            PlayerLoadout loadout = store.Reserve(ticket, now: s_now);
            Assert.Equal(loadout.Bonuses, Reload(store.Catalog).Reserve(ticket, now: s_now).Bonuses);
            _ = store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []), s_now);
            return loadout.Bonuses;
        }
    }

    [Fact]
    public void An_account_from_before_the_Expeditions_loads_as_it_is()
    {
        InventoryStore store = Create(LiveEventStates.Off);
        _ = Full(store);
        string saved = _database.InventoryJson;
        Assert.DoesNotContain("xpedition", saved, StringComparison.Ordinal);

        InventoryStore reloaded = Reload(store.Catalog);

        Assert.Null(reloaded.Inventory.Expeditions);
        Assert.Equal(saved, _database.InventoryJson);
        Assert.Equal(ExpeditionStates.Unspecified, State(reloaded, s_now));
    }

    [Fact]
    public void A_signed_up_player_whose_Expedition_is_gone_just_goes_on()
    {
        InventoryStore store = Ready(LiveEventStates.On);
        string directory = Path.Combine(_database.Directory, "content");
        TestProjects.Write(directory, [TestProjects.Project(3000, TestProjects.Step(3001, TestQuests.Reward(), TestProjects.Items(3002, SyntheticHost.Asset(ItemTechnicalNames.Wires), 2)))], []);
        TestEvents.Write(directory);
        InventoryStore without = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));

        Assert.Equal(ExpeditionStates.Unspecified, State(without, s_now));
        Refused("expedition_not_departing", without.Depart(false, s_now));
        without.AddItem(ItemTechnicalNames.MetalParts, s_now);

        // Back in the content, the caravan is as it was.
        Left(Reload(store.Catalog).Depart(false, s_now));
    }

    [RealDataFact]
    public void Every_shipped_caravan_can_be_built_and_left_with()
    {
        InventoryCatalog catalog = new(RealGameData.Data, ShippedContent.Value, StashUpgradePrices.Of(ShippedContent.Value.Stash));
        catalog.Events.Switch(catalog.Events.All.Single(live => live.Name == "Expeditions"), LiveEventStates.On);
        InventoryStore store = Reload(catalog);
        store.SetExperience(catalog.Levels.ExperienceAt(20));
        ProjectDefinition[] caravans = [.. catalog.Projects.All.Where(project => project.IsExpedition)];
        foreach (ProjectDefinition caravan in caravans)
        {
            Assert.Equal(caravan, catalog.ExpeditionBook.Current(store.Inventory.Projects, s_now.ToUnixTimeSeconds()));
            string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = caravan.Id }, s_now)).Project!.ProjectId;
            foreach (ProjectStep step in caravan.Steps.SkipLast(1))
            {
                foreach (ProjectGoal goal in step.Goals)
                {
                    // Each goal with one item it takes, the dearest there is, as many as it needs.
                    long asset = goal.TargetIds.Count > 0 ? goal.TargetIds[^1]
                        : catalog.Items.AssetIds.Values.Where(id => catalog.Accepts(new ItemScrapValueOfferCost([], goal.TargetTags!, 1), id) && catalog.StashAccepts(catalog.TechnicalName(id)))
                            .MaxBy(id => catalog.ScrapValue(id, 1, catalog.StackLimit(catalog.TechnicalName(id))));
                    long value = goal.GoalType == ProjectGoalTypes.ContributeValue ? catalog.ScrapValue(asset, 1, 1) : 1;
                    long amount = (goal.Amount + value - 1) / value;
                    long stack = catalog.StackLimit(catalog.TechnicalName(asset));
                    for (long given = 0; given < amount;)
                    {
                        long part = Math.Min(stack, amount - given);
                        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [Item(catalog.TechnicalName(asset), part)] } }, store.Inventory.Revision);
                        _ = Done(store.GiveToProject(new ProjectRequest { ProjectId = project, GoalAssetId = goal.Id, StashOnly = true, ItemsToCommit = [new CommittedItem(new CommittedAsset(asset), part)] }, s_now));
                        given += part;
                    }
                }

                _ = Done(store.FinishProjectStep(new ProjectRequest { ProjectId = project, StepAssetId = step.Id }, s_now));
            }

            QuestDefinition challenge = catalog.ProjectBook.Quest((int)caravan.Steps[^1].Goals[0].TargetIds[0])!;
            string ticket = Guid.NewGuid().ToString("D");
            PlayerLoadout loadout = store.Reserve(ticket, now: s_now);
            _ = store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, [])
            {
                Quests = [.. challenge.Goals.Values.Where(goal => goal.Action is not null).Select(goal => new QuestProgress(challenge.Id, goal.Id, goal.Action!.Amount))],
            }, s_now);
            _ = Done(store.FinishProjectStep(new ProjectRequest { ProjectId = project, StepAssetId = caravan.Steps[^1].Id }, s_now));
            Left(store.Depart(true, s_now));
        }

        PlayerInventory last = store.Inventory;
        Assert.Equal((5, 3), (last.Expeditions!.Departed, last.Expeditions.Tier));
        Assert.Equal(20, last.Wallet.Where(item => item.Type == Assert.Single(catalog.Expeditions.Currencies)).Sum(item => item.Quantity));
        Assert.All(caravans.SelectMany(caravan => caravan.Description.Rewards.RewardedItems ?? []), reward => Assert.Contains(reward.GameAssetId, last.Cosmetics!.Owned));
        Assert.Equal(60, catalog.StashCapacity(last.Stash) - catalog.BoughtStashCapacity(last.Stash));

        // A Raider Token bundle and one blueprint for each reward.
        ServiceReply bought = store.Commit(store.OfferOperations(new AcceptOfferRequest(367139156, [], 2)), s_now);
        Assert.Equal(200, bought.StatusCode);
        Assert.Equal((18, 300), (Wallet(-265967374), Wallet(941631263)));
        long[] pool = [.. ShippedContent.Value.TraderOffers.Single(offer => offer.OfferId == 367139156).RewardPackage.RandomRewards!.Pools![0].Items.Select(item => item.GameAssetId)];
        Assert.Equal(2, store.Inventory.Stash.Items.Where(item => pool.Contains(catalog.AssetId(item.Type))).Sum(item => item.Quantity));
        return;

        long Wallet(long asset) => store.Inventory.Wallet.Where(item => catalog.AssetId(item.Type) == asset).Sum(item => item.Quantity);
    }

    [RealDataFact]
    public void The_Load_Stage_takes_items_by_their_worth()
    {
        InventoryCatalog catalog = new(RealGameData.Data, ShippedContent.Value, StashUpgradePrices.Of(ShippedContent.Value.Stash));
        catalog.Events.Switch(catalog.Events.All.Single(live => live.Name == "Expeditions"), LiveEventStates.On);
        ProjectDefinition caravan = catalog.Projects.All.First(project => project.IsExpedition);
        ProjectStep load = caravan.Steps[^2];
        ProjectGoal weapons = load.Goals[0];
        ProjectGoal materials = load.Goals[3];
        InventoryStore store = Reload(catalog);
        store.SetExperience(catalog.Levels.ExperienceAt(20));
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = caravan.Id }, s_now)).Project!.ProjectId;

        string weapon = catalog.Items.AssetIds.First(item => catalog.Accepts(new ItemScrapValueOfferCost([], weapons.TargetTags!, 1), item.Value) && catalog.ScrapValue(item.Value, 1, 1) > 100).Key;
        long worth = catalog.ScrapValue(catalog.AssetId(weapon), 1, 1);
        OwnedItem worn = Item(weapon, 1) with { Durability = 0.5 };
        long half = catalog.ScrapValue(catalog.AssetId(weapon), 0.5, 1);
        long unit = catalog.ScrapValue(catalog.AssetId(ItemTechnicalNames.MetalParts), 1, 1);
        Assert.InRange(half, 1, worth - 1);
        With([Item(weapon, 1), worn, Item(ItemTechnicalNames.MetalParts, 50)], 0, 0);

        // A material is no weapon, and nobody gives more than they have.
        Refused("cost_not_met", Give(weapons, new CommittedAsset(catalog.AssetId(ItemTechnicalNames.MetalParts)), 1));
        Refused("cost_not_met", Give(weapons, new CommittedAsset(catalog.AssetId(weapon)), 3));
        Refused("cost_not_met", Give(weapons, new CommittedStack("none"), 1));
        Assert.Equal(3, store.Inventory.Stash.Items.Count);

        // A worn one counts for less, and the same one only once.
        _ = Done(Give(weapons, new CommittedStack(worn.InstanceId), 1));
        Assert.Equal(half, Given(weapons));
        Refused("cost_not_met", Give(weapons, new CommittedStack(worn.InstanceId), 1));
        _ = Done(Give(weapons, new CommittedAsset(catalog.AssetId(weapon)), 1));
        Assert.Equal(half + worth, Given(weapons));
        Assert.Equal(50, Count(store.Inventory, ItemTechnicalNames.MetalParts));

        // No more go than it takes, and the goal is not overfilled.
        With(store.Inventory.Stash.Items, weapons.Amount, materials.Amount - unit - 1);
        _ = Done(Give(materials, new CommittedAsset(catalog.AssetId(ItemTechnicalNames.MetalParts)), 50));
        Assert.Equal((materials.Amount, 48L), (Given(materials), Count(store.Inventory, ItemTechnicalNames.MetalParts)));
        Refused("project_goal_not_open", Give(materials, new CommittedAsset(catalog.AssetId(ItemTechnicalNames.MetalParts)), 1));
        return;

        // The caravan at its Load Stage, with so much given for two of its goals.
        void With(IReadOnlyList<OwnedItem> stash, long forWeapons, long forMaterials) => store.Import(store.Inventory with
        {
            Stash = store.Inventory.Stash with { Items = stash },
            Projects = new PlayerProjects([new PlayerProjectState(caravan.Id, [.. new[] { new ProjectGoalAmount(weapons.Id, forWeapons), new ProjectGoalAmount(materials.Id, forMaterials) }.Where(goal => goal.Amount > 0)],
                [.. caravan.Steps.SkipLast(2).Select(step => step.Id)], Completed: false)], []),
        }, store.Inventory.Revision);

        ServiceReply Give(ProjectGoal goal, CommittedItemIdentity item, long amount) => store.GiveToProject(
            new ProjectRequest { ProjectId = project, GoalAssetId = goal.Id, StashOnly = true, ItemsToCommit = [new CommittedItem(item, amount)] }, s_now);

        long Given(ProjectGoal goal) => store.Inventory.Projects!.Of(caravan.Id)!.Amount(goal.Id);
    }

    [RealDataFact]
    public void A_departure_takes_the_blueprints_but_no_other_unlock()
    {
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = Reload(catalog);

        Assert.NotEmpty(catalog.Blueprints);
        Assert.Empty(catalog.Blueprints.Intersect(catalog.UnlockItems));
        Assert.NotEmpty(catalog.Researches);
        Assert.Empty(catalog.Blueprints.Intersect(catalog.Researches.Select(research => research.Item)));
        Assert.Empty(catalog.Blueprints.Intersect(catalog.Emotes.Select(emote => emote.AssetId)));
        store.Import(store.Inventory with { Unlocks = [.. store.Inventory.Unlocks, .. catalog.RecipeUnlocks.Except(store.Inventory.Unlocks)] }, store.Inventory.Revision);
        InventoryRules rules = new(catalog);

        Assert.Equal(store.Inventory.Unlocks.Except(catalog.Blueprints), rules.NextRaider(store.Inventory, false).Unlocks);
    }

    // A player at the first level, which opens the Expeditions unless the test asks for another one.
    private InventoryStore Create(string state, bool takes = false, int level = 1, params IReadOnlyList<ExpeditionSeason> windows)
    {
        InventoryStore store = Reload(SyntheticHost.CatalogOf(TestCaravans.Write(Path.Combine(_database.Directory, "content"), state, takes, level, windows)));
        store.SetExperience(store.Catalog.Levels.ExperienceAt(1));
        return store;
    }

    // A player who signed up for the first Expedition, with one part of its challenge done and some coins.
    private InventoryStore Ready(string state, bool takes = false, long coins = 250, params IReadOnlyList<ExpeditionSeason> windows)
    {
        InventoryStore store = Create(state, takes, windows: windows);
        string project = TestCaravans.Build(store, TestCaravans.First, s_now);
        TestCaravans.Raid(store, TestCaravans.FirstChallenge, 1, s_now);
        store.AddItem(ItemTechnicalNames.Coins, s_now, coins);
        _ = Done(TestCaravans.SignUp(store, TestCaravans.First, project, s_now));
        return store;
    }

    // Builds the next Expedition and leaves with it at once.
    private static void Again(InventoryStore store, int caravan, long coins = 0)
    {
        string project = TestCaravans.Build(store, caravan, s_now);
        if (coins > 0)
        {
            store.AddItem(ItemTechnicalNames.Coins, s_now, coins);
        }

        _ = Done(TestCaravans.SignUp(store, caravan, project, s_now));
        Left(store.Depart(false, s_now));
    }

    // Gives the player something of every kind.
    private static PlayerInventory Full(InventoryStore store)
    {
        InventoryCatalog catalog = store.Catalog;
        PlayerInventory inventory = store.Inventory;
        store.Import(inventory with
        {
            Stash = inventory.Stash with
            {
                Items = [Item(ItemTechnicalNames.MetalParts, 20), Item(ItemTechnicalNames.Wires, 7)],
                ContainerAssetId = ((SingleItemSlot)catalog.ByAsset[catalog.StashSlotAssetId].SlotConfig!).AllowedSlotAssetIds[^1],
                BonusContainerAssetId = ((SingleItemSlot)catalog.ByAsset[catalog.BonusStashSlotAssetId].SlotConfig!).AllowedSlotAssetIds[^1],
            },
            Loadout = inventory.Loadout with { Backpack = new PlayerItemContainer([Item(ItemTechnicalNames.MetalParts, 3) with { Slot = 0 }]) },
            Wallet = [.. inventory.Wallet, Item(SyntheticHost.PassCurrencies[0], 40)],
            Experience = catalog.Levels.ExperienceAt(10),
            RaidsPlayed = 12,
            RaidsExtracted = 9,
            Skills = [new SkillRank(SyntheticSkills.Strength.AssetId, 1)],
            Workshop = new PlayerWorkshop([.. inventory.Workshop!.Stations, new PlayerStation(SyntheticHost.OfferedStation, 1)]),
            Scrappy = inventory.Scrappy! with
            {
                Finds = [new ScrappyFind(SyntheticHost.ScrappyFindId, 1, 0)],
                Food = [new ScrappyFood(Guid.NewGuid().ToString("D"), SyntheticHost.ScrappyFoodId, 0, Eaten: false)],
            },
            OfferTransactions = [new PlayerOfferTransaction(SyntheticHost.OfferId, 0, 2)],
            // Its completion shows the first text of the Codex.
            Quests = [new PlayerQuestState(1, QuestStatuses.Completed, [], "tag", 0)],
            CodexTexts = [2],
            Messages = [new PlayerMessage(1, 5, "Hello", "Some parts", [new PlayerMessageItem(SyntheticHost.Asset(ItemTechnicalNames.MetalParts), 7)])],
            EmoteWheel = [null, 78],
            Stats = [new PlayerStat(PlayerStatEvents.RoundPlayed, 4, 11)],
            Rounds = [new PlayerRound(Guid.NewGuid().ToString("D"), 5, [new PlayerStat(PlayerStatEvents.RoundPlayed, 4, 1)])],
            SetAside = new PlayerSetAside { Items = [Item("DA_Item_From_Another_Mod", 1)] },
            Projects = (inventory.Projects ?? PlayerProjects.None).With(new PlayerProjectState(3000, [new ProjectGoalAmount(3002, 1)], [], Completed: false)),
        }, inventory.Revision);
        return store.Inventory;
    }

    private InventoryStore Reload(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private static string State(InventoryStore store, DateTimeOffset now) => store.Expeditions(now).Status.State;

    private static long Count(PlayerInventory inventory, string type) => inventory.Stash.Items.Where(item => item.Type == type).Sum(item => item.Quantity);

    private static OwnedItem Item(string type, long quantity) =>
        new(Guid.NewGuid().ToString("D"), type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    private static ExpeditionSeason Window(long id, int from, int to) => new(id, s_now.AddDays(from).ToUnixTimeSeconds(), s_now.AddDays(to).ToUnixTimeSeconds());

    private static void Left(ServiceReply reply) => Assert.IsType<EmptyResponse>(reply.Body);

    private static ProjectChangeResponse Done(ServiceReply reply) => Assert.IsType<ProjectChangeResponse>(reply.Body);

    private static void Refused(string error, ServiceReply reply) => Assert.Equal(error, Assert.IsType<ErrorResponse>(reply.Body).Error);
}
