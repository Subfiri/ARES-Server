using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using static Ares.Host.Tests.WorkshopScenarios;

namespace Ares.Host.Tests;

/// <summary>Real-data tier: what Scrappy gathers, eats, hands over and costs, with the default content.</summary>
public sealed class ScrappyTests : IDisposable
{
    private const double LongRaid = 16 * 60;

    private readonly Lazy<TestDatabase> _database = new();

    private static ScrappyContent Content => TestCatalog.Content.Scrappy;

    [RealDataFact]
    public void A_new_account_has_the_first_Scrappy_outside_the_workshop_slots()
    {
        InventoryStore store = Create();

        InventoryItem scrappy = Scrappy(store);

        Assert.Equal(Content.Levels[0], scrappy.GameAssetId);
        Assert.DoesNotContain(store.Snapshot.Items, item => item.Slots.Contains(scrappy.InstanceId));
        Assert.Empty(Transactions(store));
    }

    [RealDataFact]
    public void Every_upgrade_costs_its_price_and_keeps_his_identity_and_finds()
    {
        InventoryStore store = Create();
        Raid(store, LongRaid);
        PlayerScrappy before = store.Inventory.Scrappy!;
        string instance = Scrappy(store).InstanceId;
        foreach ((long level, long next) in Content.Levels.Zip(Content.Levels.Skip(1)))
        {
            Prepare(store, Cost(Assert.Single(Upgrades(level))), store.Inventory.Workshop!, []);

            ServiceReply reply = store.Commit(new InventoryOperationsRequest([new UpgradeItem(instance, null, 0)], ""), DateTimeOffset.UnixEpoch);

            InventoryItem upgraded = Assert.Single(Assert.IsType<InventoryOperationsResponse>(reply.Body).Changeset.Items.Updated, item => item.InstanceId == instance);
            Assert.Equal(next, upgraded.GameAssetId);
            Assert.Empty(store.Inventory.Stash.Items);
        }

        Assert.Equal(before.Finds, store.Inventory.Scrappy!.Finds);
        Assert.Equal("item_not_upgradable", Error(store.Commit(new InventoryOperationsRequest([new UpgradeItem(instance, null, 0)], ""), DateTimeOffset.UnixEpoch)));
    }

    [RealDataFact]
    public void After_each_upgrade_the_next_raid_gives_the_finds_of_his_new_level()
    {
        InventoryStore store = Create();
        string instance = Scrappy(store).InstanceId;
        List<long> collected = [];
        foreach ((long level, long next) in Content.Levels.Zip(Content.Levels.Skip(1)))
        {
            Prepare(store, Cost(Assert.Single(Upgrades(level))), store.Inventory.Workshop!, []);
            Assert.Equal(200, store.Commit(new InventoryOperationsRequest([new UpgradeItem(instance, null, 0)], ""), DateTimeOffset.UnixEpoch).StatusCode);

            Raid(store, LongRaid);

            OfferDescription offer = Content.Offer(Assert.Single(Transactions(store)).OfferId);
            Assert.Equal(next, offer.OwnerGameAssetId);
            Assert.Equal(200, store.CollectScrappy(DateTimeOffset.UnixEpoch).StatusCode);
            Assert.All(offer.RewardPackage.RewardedItems, reward => Assert.Equal(reward.Amount, Amount(store.Inventory, reward.GameAssetId)));
            collected.Add(store.Inventory.Stash.Items.Sum(item => item.Quantity));
        }

        // The first level's find is the smallest, and no upgrade makes one smaller.
        Assert.Equal(collected.Order(), collected);
        Assert.True(collected[^1] > collected[0]);
    }

    [RealDataTheory]
    [InlineData(59.9, false, null)]
    [InlineData(60, false, 1)]
    [InlineData(359.9, false, 1)]
    [InlineData(360, false, 6)]
    [InlineData(900, false, 15)]
    [InlineData(1800, true, 15)]
    public void A_raid_gives_the_one_find_of_its_length_and_outcome(double seconds, bool extracted, int? minutes)
    {
        InventoryStore store = Create();

        Raid(store, seconds, extracted ? RaidOutcomes.Extracted : RaidOutcomes.Lost);

        if (minutes is not { } threshold)
        {
            Assert.Empty(Transactions(store));
            return;
        }

        OfferTransaction found = Assert.Single(Transactions(store));
        OfferDescription offer = Content.Offer(found.OfferId);
        Assert.Equal((1L, threshold * 60L, Content.Levels[0]), (found.Amount, offer.DurationInSeconds, offer.OwnerGameAssetId));
        Assert.Equal(extracted, offer.Title.EndsWith("extracted", StringComparison.Ordinal));
        Assert.Equal(Scrappy(store).InstanceId, found.OwnerInstanceId);
    }

    [RealDataFact]
    public void A_full_Scrappy_gathers_and_eats_nothing_until_the_player_collects()
    {
        InventoryStore store = Create();
        for (int raid = 0; raid < Content.StoredRounds; raid++)
        {
            Raid(store, LongRaid);
        }

        OfferDescription food = Feed(store, 1);
        Raid(store, LongRaid);

        Assert.Equal(Content.StoredRounds, Assert.Single(store.Inventory.Scrappy!.Finds).Rounds);
        Assert.False(Assert.Single(store.Inventory.Scrappy.Food).Eaten);

        long find = store.Inventory.Scrappy.Finds[0].OfferId;
        Assert.Equal(200, store.CollectScrappy(DateTimeOffset.UnixEpoch).StatusCode);
        Assert.All(Content.Offer(find).RewardPackage.RewardedItems, reward => Assert.Equal(reward.Amount * Content.StoredRounds, Amount(store.Inventory, reward.GameAssetId)));
        Assert.Equal([(0L, food.OfferId)], Transactions(store).Select(transaction => (transaction.Amount, transaction.OfferId)));
    }

    [RealDataFact]
    public void Food_is_eaten_oldest_first_one_a_raid_and_only_in_a_raid_long_enough()
    {
        InventoryStore store = Create();
        OfferDescription food = Feed(store, 2);
        string first = store.Inventory.Scrappy!.Food[0].Id;
        Assert.Equal(0, Amount(store.Inventory, Cost(food)[0].GameAssetId));

        Raid(store, food.DurationInSeconds - 1);
        Assert.DoesNotContain(store.Inventory.Scrappy!.Food, piece => piece.Eaten);

        Raid(store, food.DurationInSeconds);
        Assert.Equal([(first, true), (store.Inventory.Scrappy!.Food[1].Id, false)], store.Inventory.Scrappy.Food.Select(piece => (piece.Id, piece.Eaten)));
        Assert.Equal([1L, 0L], Transactions(store).Where(transaction => transaction.OfferId == food.OfferId).Select(transaction => transaction.Amount));

        Dictionary<long, long> expected = store.Inventory.Scrappy.Finds.SelectMany(find => Content.Offer(find.OfferId).RewardPackage.RewardedItems.Select(item => (item.GameAssetId, Amount: item.Amount * find.Rounds)))
            .Concat(food.RewardPackage.RewardedItems.Select(item => (item.GameAssetId, item.Amount))).GroupBy(item => item.GameAssetId).ToDictionary(group => group.Key, group => group.Sum(item => item.Amount));
        store.CollectScrappy(DateTimeOffset.UnixEpoch);
        Assert.All(expected, item => Assert.Equal(item.Value, Amount(store.Inventory, item.Key)));
        Assert.Single(store.Inventory.Scrappy!.Food);
    }

    [RealDataFact]
    public void Food_past_the_queue_is_refused_without_charge()
    {
        InventoryStore store = Create();
        OfferDescription food = Feed(store, Content.FoodQueue);
        Prepare(store, Cost(food), store.Inventory.Workshop!, []);

        Assert.Equal("scrappy_not_hungry", Error(Buy(store, food.OfferId, 1)));

        Assert.Equal(1, Amount(store.Inventory, Cost(food)[0].GameAssetId));
        Assert.Equal(Content.FoodQueue, store.Inventory.Scrappy!.Food.Count);
    }

    [RealDataFact]
    public void Feeding_reports_each_piece_as_a_new_transaction()
    {
        InventoryStore store = Create();
        OfferDescription food = Food();
        Prepare(store, [Cost(food)[0] with { Amount = 2 }], store.Inventory.Workshop!, []);

        OfferChanges changes = Assert.IsType<InventoryOperationsResponse>(Buy(store, food.OfferId, 2).Body).Changeset.Offers;

        Assert.Equal([(food.OfferId, 0L), (food.OfferId, 0L)], changes.TransactionsCreated.Select(transaction => (transaction.OfferId, transaction.Amount)));
        Assert.Equal(2, changes.TransactionsCreated.Select(transaction => transaction.TransactionId).Distinct().Count());
        Assert.Empty(changes.TransactionsUpdated);
    }

    [RealDataFact]
    public void Finds_cannot_be_bought()
    {
        InventoryStore store = Create();

        Assert.All(Content.Offers.Where(offer => !Content.IsFood(offer.OfferId)), find => Assert.Equal("offer_not_available", Error(Buy(store, find.OfferId, 1))));

        Assert.Empty(Transactions(store));
    }

    [RealDataFact]
    public void Collecting_into_a_full_stash_changes_nothing()
    {
        InventoryStore store = Create();
        Raid(store, LongRaid);
        long weapon = TestCatalog.Content.ItemRepairs.Values.First().GameAssetId;
        PlayerInventory held = store.Inventory;
        store.Import(held with { Stash = held.Stash with { Items = [.. Enumerable.Range(0, TestCatalog.Real.Capacities(held).Stash).Select(_ => Owned(weapon, 1))] } }, held.Revision);
        string saved = _database.Value.InventoryJson;

        Assert.Equal("stash_full", Error(store.CollectScrappy(DateTimeOffset.UnixEpoch)));

        Assert.Equal(saved, _database.Value.InventoryJson);
    }

    [RealDataFact]
    public void Finds_survive_a_restart_and_are_collected_once()
    {
        Raid(Create(), LongRaid);
        InventoryStore store = Create();

        ItemChanges first = Assert.IsType<ClaimRoundCraftingOffersResponse>(store.CollectScrappy(DateTimeOffset.UnixEpoch).Body).Changeset.Items;
        PlayerInventory collected = store.Inventory;
        ServiceReply again = store.CollectScrappy(DateTimeOffset.UnixEpoch);

        Assert.NotEmpty(first.Created);
        Assert.Empty(Assert.IsType<ClaimRoundCraftingOffersResponse>(again.Body).Changeset.Items.Created);
        Assert.Equal(collected.Revision, store.Inventory.Revision);
        Assert.Empty(Transactions(store));
    }

    [RealDataFact]
    public void A_raids_find_and_the_eaten_food_are_collected_together_and_waiting_food_stays()
    {
        InventoryStore store = Create();
        OfferDescription fruitMix = Content.Offers.Single(offer => offer.Title == "ScrappyFruitMix");
        PlayerInventory held = store.Inventory;
        ScrappyFood[] fed = [.. Enumerable.Range(0, 2).Select(_ => new ScrappyFood(Guid.NewGuid().ToString("D"), fruitMix.OfferId, 0, Eaten: false))];
        store.Import(held with { Stash = held.Stash with { Items = [] }, Scrappy = held.Scrappy! with { Food = fed } }, held.Revision);
        Raid(store, 740, RaidOutcomes.Extracted);

        ServiceReply first = store.CollectScrappy(DateTimeOffset.UnixEpoch);
        PlayerInventory collected = store.Inventory;
        ServiceReply again = store.CollectScrappy(DateTimeOffset.UnixEpoch);

        Assert.Equal(200, first.StatusCode);
        ItemAssetAmount extra = Content.Extra(fruitMix.OfferId, fed[0].Id)!;
        Assert.Equal(fruitMix.RewardPackage.RewardedItems.Select(item => (item.GameAssetId, 9L)).Append((extra.GameAssetId, extra.Amount)).Order(),
            collected.Stash.Items.GroupBy(item => TestCatalog.Real.AssetId(item.Type)).Select(stacks => (stacks.Key, stacks.Sum(item => item.Quantity))).Order());
        Assert.Equal([fed[1]], collected.Scrappy!.Food);
        Assert.Empty(Assert.IsType<ClaimRoundCraftingOffersResponse>(again.Body).Changeset.Items.Created);
        Assert.Equal(collected.Revision, store.Inventory.Revision);
    }

    [RealDataFact]
    public void Nothing_is_collected_while_a_raid_holds_the_inventory()
    {
        InventoryStore store = Create();
        Raid(store, LongRaid);
        store.Reserve(Guid.NewGuid().ToString("D"));

        Assert.Equal("inventory_reserved_for_raid", Error(store.CollectScrappy(DateTimeOffset.UnixEpoch)));
    }

    [RealDataFact]
    public void An_operator_sets_his_level_by_name()
    {
        InventoryStore store = Create();
        string name = TestCatalog.Data.Items.All.Single(item => item.AssetId == Content.Levels[^1]).TechnicalName;
        Assert.Contains(name, TestCatalog.Real.ScrappyNames);

        store.AddItem(name, DateTimeOffset.UnixEpoch);

        Assert.Equal(Content.Levels[^1], Scrappy(store).GameAssetId);
    }

    [Theory]
    [InlineData(59.9, false, null)]
    [InlineData(60, false, 1)]
    [InlineData(359.9, false, 1)]
    [InlineData(360, false, 6)]
    [InlineData(900, false, 15)]
    [InlineData(1800, true, 15)]
    public static void Synthetic_scrappy_find_selects_longest_threshold_matching_outcome(double seconds, bool extracted, int? minutes)
    {
        long? offerId = Content.Find(Content.Levels[0], seconds, extracted);

        if (minutes is not { } threshold)
        {
            Assert.Null(offerId);
            return;
        }

        Assert.NotNull(offerId);
        OfferDescription offer = Content.Offer(offerId.Value);
        Assert.Equal((threshold * 60L, Content.Levels[0]), (offer.DurationInSeconds, offer.OwnerGameAssetId));
        Assert.Equal(extracted, offer.Title.EndsWith("extracted", StringComparison.Ordinal));
        Assert.True(Content.IsFind(offerId.Value));
        Assert.False(Content.IsFood(offerId.Value));
    }

    [Fact]
    public void Synthetic_scrappy_extra_draw_is_deterministic_per_piece()
    {
        OfferDescription food = Food();
        ItemAssetAmount? first = Content.Extra(food.OfferId, "piece-alpha");
        ItemAssetAmount? repeat = Content.Extra(food.OfferId, "piece-alpha");

        Assert.Equal(first, repeat);
        if (first is not null)
        {
            Assert.Contains(first.GameAssetId, Content.Extras(food.OfferId));
            Assert.True(first.Amount > 0);
        }
    }

    [Fact]
    public static void Synthetic_scrappy_levels_and_offers_are_consistent()
    {
        Assert.True(Content.StoredRounds > 0);
        Assert.True(Content.Levels.Count >= 2);
        Assert.Equal(Content.Levels.Count, Content.Definitions.Count);
        Assert.All(Content.Definitions.SkipLast(1).Zip(Content.Levels.Skip(1)), pair =>
            Assert.Equal(pair.Second, pair.First.Upgrade?.NextItemGameAssetId));
        Assert.Null(Content.Definitions[^1].Upgrade);
    }

    public void Dispose()
    {
        if (_database.IsValueCreated)
        {
            _database.Value.Dispose();
        }
    }

    private InventoryStore Create()
    {
        InventoryStore store = new(_database.Value.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private static InventoryItem Scrappy(InventoryStore store) => Assert.Single(store.Snapshot.Items, item => Content.Levels.Contains(item.GameAssetId));

    private static IReadOnlyList<OfferTransaction> Transactions(InventoryStore store) => store.TimedOfferTransactions(DateTimeOffset.UnixEpoch).TimedOfferTransactions;

    // A raid of the given length that brings no items home.
    private static void Raid(InventoryStore store, double seconds, string outcome = RaidOutcomes.Lost)
    {
        string ticket = Guid.NewGuid().ToString("D");
        long revision = store.Reserve(ticket).Revision;
        Assert.Equal(RaidSettlement.Saved, store.Settle(new RaidResult(ticket, TestDatabase.UserId, revision, outcome, []) { Seconds = seconds }, DateTimeOffset.UnixEpoch));
    }

    private static OfferDescription Food() => Content.Offers.First(offer => Content.IsFood(offer.OfferId));

    // Gives Scrappy pieces of his first food, and nothing else in the stash.
    private static OfferDescription Feed(InventoryStore store, int pieces)
    {
        OfferDescription food = Food();
        Prepare(store, [Cost(food)[0] with { Amount = pieces }], store.Inventory.Workshop!, []);
        Assert.Equal(200, Buy(store, food.OfferId, pieces).StatusCode);
        return food;
    }

    private static ServiceReply Buy(InventoryStore store, long offerId, long times) =>
        store.Commit(new InventoryOperationsRequest([new AcceptOffer(offerId, times, null, [])], ""), DateTimeOffset.UnixEpoch);

    private static long Amount(PlayerInventory inventory, long asset) =>
        inventory.Stash.Items.Where(item => TestCatalog.Real.AssetId(item.Type) == asset).Sum(item => item.Quantity);
}
