using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using static Ares.Host.Tests.WorkshopScenarios;

namespace Ares.Host.Tests;

/// <summary>Real-data tier: the amplified research, from the quest at the Research Station to the weapon it allows, and its console command.</summary>
public sealed class AmplifiedResearchTests : IDisposable
{
    private const int Researches = 15;
    private const long PointsPerResearch = 5000;

    private static readonly DateTimeOffset s_now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    /// <summary>The room the station is in makes no difference: the Outpost has it in another place than the Raider Den has its benches.</summary>
    [RealDataTheory]
    [InlineData(0)]
    [InlineData(11)]
    public void Every_research_goes_from_its_quest_to_the_item_that_upgrades_weapons(int slot)
    {
        InventoryStore store = Create(slot);
        IReadOnlyList<AmplifiedResearch> researches = TestCatalog.Real.Researches;
        Assert.Equal(Researches, researches.Count);
        Assert.All(store.ResearchLines(), line => Assert.Equal(ResearchStep.NotStarted, line.Step));

        Assert.All(researches, research =>
        {
            Assert.Equal(PointsPerResearch, Cost(research.Offer).Single(price => price.GameAssetId == TestCatalog.Real.AssetId(ItemTechnicalNames.ResearchPoints)).Amount);
            Prepare(store, Cost(research.Offer), store.Inventory.Workshop!, store.Inventory.Unlocks);
            Assert.Equal("offer_requirements_not_met", Error(Buy(store, research)));

            Assert.Equal(200, store.AcceptQuest(Instance(store, research), s_now).StatusCode);
            QuestProgress[] raid = Reached(research);
            if (raid.Length > 0)
            {
                Assert.Equal(ResearchStep.Quest, Step(store, research));
                Settle(store, raid);
            }

            Assert.Equal(ResearchStep.Craft, Step(store, research));
            Assert.Equal(200, Buy(store, research).StatusCode);
            Assert.Equal(ResearchStep.Completed, Step(store, research));
            Assert.Equal(0, store.ResearchPoints);
            Assert.Contains(store.Snapshot.Items, item => item.GameAssetId == research.Item);

            Prepare(store, Cost(research.Offer), store.Inventory.Workshop!, store.Inventory.Unlocks);
            Assert.Equal("already_owned", Error(Buy(store, research)));
        });

        Assert.Equal(store.ResearchLines(), Reload().ResearchLines());
    }

    [RealDataFact]
    public void Every_research_lets_a_weapon_become_an_amplified_one()
    {
        InventoryStore store = Create();

        Assert.All(TestCatalog.Real.Researches, research =>
        {
            (long weapon, ItemUpgradeDescription upgrade) = TestCatalog.Data.Items.All.SelectMany(item => Upgrades(item.AssetId).Select(upgrade => (item.AssetId, upgrade)))
                .First(pair => pair.upgrade.Requirements.ItemRequirements.Any(required => required.GameAssetId == research.Item));
            long[] others = [.. upgrade.Requirements.ItemRequirements.Select(required => required.GameAssetId).Where(required => required != research.Item)];
            PlayerWorkshop workshop = new([.. others.Where(TestCatalog.Real.Workshop.IsStation).Select((station, slot) => new PlayerStation(station, slot))]);
            Prepare(store, [.. Cost(upgrade), new ItemAssetAmount(weapon, 1)], workshop, others.Where(TestCatalog.Real.IsUnlock));
            string instance = store.Inventory.Stash.Items.First(item => item.Type == TestCatalog.Real.TechnicalName(weapon)).InstanceId;
            InventoryOperationsRequest request = new([new UpgradeItem(instance, null, upgrade.NextItemGameAssetId)], "");

            Assert.NotEqual(200, store.Commit(request, s_now).StatusCode);
            Assert.Null(store.FinishResearch(research, s_now));
            Assert.Equal(200, store.Commit(request, s_now).StatusCode);

            OwnedItem amplified = store.Inventory.Stash.Items.Single(item => item.InstanceId == instance);
            Assert.Equal(TestCatalog.Real.TechnicalName(upgrade.NextItemGameAssetId), amplified.Type);
        });
    }

    [RealDataFact]
    public void Studying_items_at_the_station_earns_research_points()
    {
        InventoryStore store = Create();
        long points = TestCatalog.Real.AssetId(ItemTechnicalNames.ResearchPoints);
        OfferDescription[] studies = [.. TestCatalog.Content.WorkshopOffers.Where(offer => offer.RewardPackage.RewardedItems is [{ } reward] && reward.GameAssetId == points)];
        Assert.Equal([50, 100, 150, 200, 1000], studies.Select(offer => offer.RewardPackage.RewardedItems[0].Amount).Order());

        long earned = 0;
        foreach (OfferDescription study in studies)
        {
            Prepare(store, [.. Cost(study), .. earned > 0 ? [new ItemAssetAmount(points, earned)] : (ItemAssetAmount[])[]], store.Inventory.Workshop!, []);
            Assert.Equal(200, store.Commit(store.OfferOperations(new AcceptOfferRequest(study.OfferId, [], 1)), s_now).StatusCode);
            earned += study.RewardPackage.RewardedItems[0].Amount;
            Assert.Equal(earned, store.ResearchPoints);
            Assert.Empty(store.Inventory.Stash.Items);
        }
    }

    [RealDataFact]
    public void The_console_sets_research_points()
    {
        InventoryStore store = Create();

        Assert.Equal("alice now has 5000 research points. The client shows them from its next return to the menu.", Assert.Single(Run(store, "points", "5000")));
        Assert.Equal(5000, store.ResearchPoints);
        string instance = Points(store)!.InstanceId;
        _ = Run(store, "POINTS", "70");
        Assert.Equal((instance, 70), (Points(Reload())!.InstanceId, Reload().ResearchPoints));
        _ = Run(store, "points", "0");
        Assert.Null(Points(store));

        Assert.StartsWith("The research points stay as they are: the amount must be from 0 to ", Assert.Single(Run(store, "points", "9999999999999")), StringComparison.Ordinal);
        Assert.StartsWith("Use research <account>", Assert.Single(Run(store, "points", "-1")), StringComparison.Ordinal);
        Assert.StartsWith("Use research <account>", Assert.Single(Run(store, "points")), StringComparison.Ordinal);

        _ = store.Reserve(Guid.NewGuid().ToString("D"));
        Assert.StartsWith("The research points stay as they are: ", Assert.Single(Run(store, "points", "5")), StringComparison.Ordinal);
        Assert.Equal(0, store.ResearchPoints);
    }

    [RealDataFact]
    public void The_console_completes_researches_and_shows_how_far_they_are()
    {
        InventoryStore store = Create();
        AmplifiedResearch research = TestCatalog.Real.Researches[0];

        List<string> before = Run(store);
        Assert.Equal($"alice has 0 research points and has completed 0 of {Researches} amplified researches.", before[0]);
        Assert.Equal(Researches, before.Count(line => line.EndsWith(": not started", StringComparison.Ordinal)));

        // Its name has several words.
        Assert.Equal($"{research.Name} is completed for alice. The client shows it from its next return to the menu.",
            Assert.Single(Run(store, ["complete", .. research.Name.ToUpperInvariant().Split(' ')])));
        Assert.Contains($"  {research.Name}: completed", Run(store));
        Assert.Equal(QuestStatuses.Completed, store.QuestsResponse().Quests.Single(quest => quest.GameAssetId == research.Quest.Id).State);
        Assert.Equal($"{research.Name} is not completed: the player has completed it already.", Assert.Single(Run(store, ["complete", .. research.Name.Split(' ')])));
        Assert.Equal("No research nothing. research <account> shows them.", Assert.Single(Run(store, "complete", "nothing")));

        Assert.Equal(Researches - 1, Run(store, "complete", "all").Count);
        Assert.All(Reload().ResearchLines(), line => Assert.Equal(ResearchStep.Completed, line.Step));
        Assert.Equal("alice has completed every amplified research already.", Assert.Single(Run(store, "complete", "all")));
    }

    /// <summary>Accounts from before the quests own every unlock item: their research still starts with the quest, and that gives nothing twice.</summary>
    [RealDataFact]
    public void An_account_that_owns_the_unlock_items_already_can_do_the_research_too()
    {
        InventoryStore store = Create();
        AmplifiedResearch research = TestCatalog.Real.Researches[0];
        long unlock = research.Offer.RequiredItems[0].ItemGameAssetId;
        Prepare(store, [], store.Inventory.Workshop!, [unlock]);
        Assert.Equal(ResearchStep.NotStarted, Step(store, research));

        Assert.Equal(200, store.AcceptQuest(Instance(store, research), s_now).StatusCode);
        Assert.Equal(ResearchStep.Quest, Step(store, research));
        Settle(store, Reached(research));

        Assert.Equal(ResearchStep.Craft, Step(store, research));
        Assert.Single(store.Inventory.Unlocks, owned => owned == unlock);
    }

    private static List<string> Run(InventoryStore store, params string[] args)
    {
        List<string> replies = [];
        HostCommands.ResearchForPlayer("alice", store, args, s_now, replies.Add);
        return replies;
    }

    private static OwnedItem? Points(InventoryStore store) => store.Inventory.Wallet.SingleOrDefault(stack => stack.Type == ItemTechnicalNames.ResearchPoints);

    private static IEnumerable<QuestGoal> Goals(AmplifiedResearch research) => research.Quest.Goals.Values.Where(goal => goal.Kind == QuestGoalKind.Atomic);

    // What a raid in which all its goals are reached reports.
    private static QuestProgress[] Reached(AmplifiedResearch research) =>
        [.. Goals(research).Where(goal => !goal.NotCounted).Select(goal => new QuestProgress(research.Quest.Id, goal.Id, goal.Action!.Amount))];

    private static ResearchStep Step(InventoryStore store, AmplifiedResearch research) => store.ResearchLines().Single(line => line.Research == research).Step;

    private static string Instance(InventoryStore store, AmplifiedResearch research) => store.QuestsResponse().Quests.Single(quest => quest.GameAssetId == research.Quest.Id).InstanceId;

    private static ServiceReply Buy(InventoryStore store, AmplifiedResearch research) =>
        store.Commit(new InventoryOperationsRequest([new AcceptOffer(research.Offer.OfferId, 1, null, [])], ""), s_now);

    private static void Settle(InventoryStore store, IReadOnlyList<QuestProgress> progress)
    {
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);
        Assert.NotEqual(RaidSettlement.NotReserved,
            store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []) { Quests = progress }, s_now));
    }

    // A player with nothing but the last level of the Research Station, in this place of the workshop.
    private InventoryStore Create(int slot = 0)
    {
        InventoryStore store = Reload();
        long station = TestCatalog.Real.Researches[0].Offer.OwnerGameAssetId;
        Prepare(store, [], new PlayerWorkshop([new PlayerStation(station, slot)]), []);
        return store;
    }

    private InventoryStore Reload()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
