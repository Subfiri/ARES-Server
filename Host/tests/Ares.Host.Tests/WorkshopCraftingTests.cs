using System.Collections.Concurrent;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using static Ares.Host.Tests.WorkshopScenarios;

namespace Ares.Host.Tests;

/// <summary>Real-data tier: crafting several at once, with a full stash, from several requests, and across stations.</summary>
public sealed class WorkshopCraftingTests : IDisposable
{
    private const string Crafting = "Crafting";

    private readonly Lazy<TestDatabase> _database = new();

    [RealDataTheory]
    [InlineData("DA_Item_Smelter_01", new[] { 23 })]
    [InlineData("DA_Item_WeaponBench_01", new[] { 20, 16, 25, 0 })]
    [InlineData("DA_Item_ArmorBench_01", new[] { 5, 4, 9 })]
    [InlineData("DA_Item_AssemblyStation_01", new[] { 4, 10, 3 })]
    [InlineData("DA_Item_PotionStation_01", new[] { 5, 3, 2 })]
    [InlineData("DA_Item_ExplosiveBench_01", new[] { 5, 6, 8 })]
    [InlineData("DA_Item_ItemBench_01", new[] { 11, 7, 4 })]
    [InlineData("DA_Item_ChamberStation_ResearchStation_01", new[] { 19, 32, 14, 15 })]
    public void Every_station_level_brings_its_recipes(string firstLevel, int[] recipes)
    {
        List<int> counts = [];
        for (long level = TestCatalog.Data.Items.All.Single(item => item.TechnicalName == firstLevel).AssetId; level != 0;
             level = Upgrades(level) is [{ } next, ..] ? next.NextItemGameAssetId : 0)
        {
            counts.Add(TestCatalog.Content.WorkshopOffers.Count(offer => offer.OfferType == Crafting && offer.OwnerGameAssetId == level));
        }

        Assert.Equal(recipes, counts);
    }

    [RealDataFact]
    public void Crafting_three_at_once_charges_and_gives_three_times_as_much()
    {
        PlayerInventory start = Create().Inventory;
        OfferDescription[] recipes = [.. TestCatalog.Content.WorkshopOffers.Where(offer => offer.OfferType == Crafting && TestCatalog.Real.CosmeticReward(Reward(offer).GameAssetId) is null
            && !TestCatalog.Real.IsUnlock(Reward(offer).GameAssetId))];
        foreach (OfferDescription recipe in recipes)
        {
            ItemAssetAmount[] four = [.. Cost(recipe).Select(price => price with { Amount = price.Amount * 4 })];
            PlayerInventory before = Holding(start, four, start.Workshop!, Unlocks(recipe));

            PlayerInventory after = Apply(before, new AcceptOffer(recipe.OfferId, 3, null, []), recipe.Title);

            Assert.Equal(Reward(recipe).Amount * 3, Amount(after, Reward(recipe).GameAssetId));
            Assert.All(Cost(recipe), price => Assert.Equal(price.Amount, Amount(after, price.GameAssetId)));
        }
    }

    [RealDataFact]
    public void Crafting_into_a_full_stash_is_refused_without_charge()
    {
        InventoryStore store = Create();
        OfferDescription recipe = Recipe();
        Fill(store, [.. Cost(recipe).Select(price => price with { Amount = price.Amount + 1 })]);
        string saved = _database.Value.InventoryJson;

        Assert.Equal("stash_full", Error(Craft(store, recipe)));

        Assert.Equal(saved, _database.Value.InventoryJson);
    }

    [RealDataFact]
    public void Crafting_into_a_full_stash_works_when_the_payment_frees_the_room()
    {
        InventoryStore store = Create();
        OfferDescription recipe = Recipe();
        Fill(store, Cost(recipe));

        Assert.Equal(200, Craft(store, recipe).StatusCode);

        PlayerInventory after = store.Inventory;
        Assert.Equal(Reward(recipe).Amount, Amount(after, Reward(recipe).GameAssetId));
        Assert.All(Cost(recipe), price => Assert.Equal(0, Amount(after, price.GameAssetId)));
    }

    [RealDataFact]
    public void Requests_at_the_same_time_never_spend_the_same_items_twice()
    {
        InventoryStore store = Create();
        OfferDescription recipe = Recipe();
        Prepare(store, [.. Cost(recipe).Select(price => price with { Amount = price.Amount * 3 })], store.Inventory.Workshop!, []);
        ConcurrentBag<string?> errors = [];

        Parallel.For(0, 8, _ =>
        {
            ServiceReply reply = Craft(store, recipe);
            errors.Add(reply.StatusCode == 200 ? null : Error(reply));
        });

        Assert.Equal(3, errors.Count(error => error is null));
        Assert.Equal(5, errors.Count(error => error == "offer_cost_not_met"));
        PlayerInventory after = store.Inventory;
        Assert.Equal(Reward(recipe).Amount * 3, Amount(after, Reward(recipe).GameAssetId));
        Assert.All(Cost(recipe), price => Assert.Equal(0, Amount(after, price.GameAssetId)));
    }

    [RealDataFact]
    public void What_one_station_makes_pays_for_a_recipe_of_another_and_survives_a_restart()
    {
        InventoryStore store = Create();
        (OfferDescription part, OfferDescription whole) = TestCatalog.Content.WorkshopOffers.Where(offer => offer is { OfferType: Crafting, RequiredItems.Count: 0 })
            .SelectMany(offer => TestCatalog.Content.WorkshopOffers.Where(other => other is { OfferType: Crafting, RequiredItems.Count: 0 }
                && !SameStation(other, offer) && Cost(other).Any(price => price.GameAssetId == Reward(offer).GameAssetId)).Select(other => (offer, other))).First();
        long made = Reward(part).GameAssetId;
        long needed = Cost(whole).Single(price => price.GameAssetId == made).Amount;
        long times = (needed + Reward(part).Amount - 1) / Reward(part).Amount;
        Prepare(store, [.. Cost(part).Select(price => price with { Amount = price.Amount * times }), .. Cost(whole).Where(price => price.GameAssetId != made)],
            store.Inventory.Workshop!, []);

        ServiceReply reply = store.Commit(new InventoryOperationsRequest([new AcceptOffer(part.OfferId, times, null, []), new AcceptOffer(whole.OfferId, 1, null, [])], "chain"),
            DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        PlayerInventory restarted = new InventoryStore(_database.Value.Store, TestDatabase.UserId, TestCatalog.Real).Inventory;
        Assert.Equal(Reward(whole).Amount, Amount(restarted, Reward(whole).GameAssetId));
        Assert.Equal((Reward(part).Amount * times) - needed, Amount(restarted, made));
    }

    [RealDataFact]
    public void A_station_upgrade_the_player_cannot_pay_changes_nothing()
    {
        InventoryStore store = Create();
        long station = TestCatalog.Content.Workshop.StationOrder.First(level => Upgrades(level).Count > 0);
        ItemUpgradeDescription upgrade = Upgrades(station)[0];
        Prepare(store, [.. Cost(upgrade).Skip(1), Cost(upgrade)[0] with { Amount = Cost(upgrade)[0].Amount - 1 }], new PlayerWorkshop([new PlayerStation(station, 1)]), []);
        string saved = _database.Value.InventoryJson;
        string instance = store.Snapshot.Items.Single(item => item.GameAssetId == station).InstanceId;

        Assert.Equal("upgrade_cost_not_met", Error(store.Commit(new InventoryOperationsRequest([new UpgradeItem(instance, null, 0)], ""), DateTimeOffset.UnixEpoch)));

        Assert.Equal(saved, _database.Value.InventoryJson);
    }

    [Fact]
    public static void Synthetic_shipped_workshop_offers_have_positive_rewards_and_valid_costs()
    {
        OfferDescription[] recipes = [.. TestCatalog.Content.WorkshopOffers.Where(offer => offer.OfferType == Crafting)];

        Assert.NotEmpty(recipes);
        Assert.All(recipes, recipe =>
        {
            OfferRewardedItem reward = Assert.Single(recipe.RewardPackage.RewardedItems);
            Assert.True(reward.Amount > 0, $"Offer {recipe.OfferId} must reward a positive amount.");
            IReadOnlyList<ItemAssetAmount> cost = Cost(recipe);
            Assert.NotEmpty(cost);
            Assert.All(cost, price => Assert.True(price.Amount > 0, $"Offer {recipe.OfferId} must have positive cost amounts."));
        });
    }

    [Fact]
    public static void Synthetic_shipped_workshop_first_level_maps_all_crafting_owners()
    {
        OfferDescription[] recipes = [.. TestCatalog.Content.WorkshopOffers.Where(offer => offer.OfferType == Crafting)];
        HashSet<long> owners = [.. recipes.Select(recipe => TestCatalog.Content.Workshop.FirstLevel(recipe.OwnerGameAssetId))];

        Assert.NotEmpty(TestCatalog.Content.Workshop.StationOrder);
        Assert.DoesNotContain(0L, owners);
        Assert.All(TestCatalog.Content.Workshop.StationOrder, station => Assert.Contains(station, owners));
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

    // Fills every stash slot: the given amounts first, then full stacks of one weapon that no recipe here takes.
    private static void Fill(InventoryStore store, IReadOnlyList<ItemAssetAmount> amounts)
    {
        PlayerInventory held = Holding(store.Inventory, amounts, store.Inventory.Workshop!, []);
        long weapon = TestCatalog.Content.ItemRepairs.Values.First().GameAssetId;
        int free = TestCatalog.Real.Capacities(held).Stash - held.Stash.Items.Count;
        store.Import(held with { Stash = held.Stash with { Items = [.. held.Stash.Items, .. Enumerable.Range(0, free).Select(_ => Owned(weapon, 1))] } }, store.Inventory.Revision);
    }

    private static ServiceReply Craft(InventoryStore store, OfferDescription recipe) =>
        store.Commit(new InventoryOperationsRequest([new AcceptOffer(recipe.OfferId, 1, null, [])], null), DateTimeOffset.UnixEpoch);

    // A recipe everyone can craft whose materials fit in one stack each.
    private static OfferDescription Recipe() => TestCatalog.Content.WorkshopOffers.First(offer => offer is { OfferType: Crafting, RequiredItems.Count: 0 }
        && TestCatalog.Real.CosmeticReward(Reward(offer).GameAssetId) is null
        && Cost(offer).All(price => price.GameAssetId != Reward(offer).GameAssetId && price.Amount * 3 <= TestCatalog.Definitions.ByAsset[price.GameAssetId].MaxAmount));

    private static bool SameStation(OfferDescription first, OfferDescription second) =>
        TestCatalog.Content.Workshop.FirstLevel(first.OwnerGameAssetId) == TestCatalog.Content.Workshop.FirstLevel(second.OwnerGameAssetId);

    private static OfferRewardedItem Reward(OfferDescription offer) => Assert.Single(offer.RewardPackage.RewardedItems);

    private static IEnumerable<long> Unlocks(OfferDescription offer) => offer.RequiredItems.Select(required => required.ItemGameAssetId).Where(TestCatalog.Real.IsUnlock);

    private static long Amount(PlayerInventory inventory, long asset) =>
        inventory.Stash.Items.Concat(inventory.Wallet).Where(item => TestCatalog.Real.AssetId(item.Type) == asset).Sum(item => item.Quantity);
}
