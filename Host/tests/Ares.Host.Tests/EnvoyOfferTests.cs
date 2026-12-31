using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Host.Tests;

/// <summary>
/// The Nomadic Envoys' weekly offers on the real game data, with a two-week rotation written for the test: week A sells a
/// scrap value offer, an item amounts offer and a cosmetic, week B one item amounts offer. Every offer has a lifetime stock.
/// </summary>
public sealed class EnvoyOfferTests : IDisposable
{
    private const long Owner = 6_000_100;
    private const long ValueOffer = 9_100_001;
    private const long AmountsOffer = 9_100_002;
    private const long CosmeticOffer = 9_100_003;
    private const long WeekBOffer = 9_100_004;

    private readonly TestDatabase _database = new();
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-envoy-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Each_window_sells_its_week_with_the_window_dates_and_the_next_week_follows()
    {
        InventoryCatalog catalog = Catalog();
        EnvoyRotation rotation = catalog.EnvoyRotation;
        long start = rotation.Start.ToUnixTimeSeconds();
        long week = (long)rotation.Period.TotalSeconds;

        IReadOnlyList<OfferDescription> first = catalog.EnvoyOffers(At(catalog, 0));
        IReadOnlyList<OfferDescription> second = catalog.EnvoyOffers(At(catalog, 1));
        IReadOnlyList<OfferDescription> third = catalog.EnvoyOffers(At(catalog, 2));

        Assert.Equal([(ValueOffer, start, start + week), (AmountsOffer, start, start + week), (CosmeticOffer, start, start + week), (WeekBOffer, start + week, start + (2 * week))],
            first.Select(offer => (offer.OfferId, offer.StartDate, offer.EndDate)));
        Assert.Equal([WeekBOffer, ValueOffer, AmountsOffer, CosmeticOffer], second.Select(offer => offer.OfferId));
        Assert.Equal(first.Select(offer => offer.OfferId), third.Select(offer => offer.OfferId));
        Assert.Equal(start + (2 * week), third[0].StartDate);
        Assert.Equal(-1, rotation.Window(rotation.Start - TimeSpan.FromTicks(1)));
        Assert.Equal(1, EnvoyRotation.Week(-1, 2));
        Assert.Equal([.. catalog.EnvoyOffers(At(catalog, 0)).Where(offer => offer.StartDate == start).Select(offer => offer.OfferId)],
            catalog.LimitedOffers(At(catalog, 0)).Where(offer => offer.OwnerGameAssetId == Owner).Select(offer => offer.OfferId));
        Assert.Contains(catalog.GameData(At(catalog, 0)).OfferDescriptions.OfferDescriptions, offer => offer.OfferId == WeekBOffer);
        Assert.NotEqual(catalog.DefinitionHash(At(catalog, 0)), catalog.DefinitionHash(At(catalog, 1)));
    }

    [Fact]
    public void A_scrap_value_offer_takes_the_named_accepted_stacks_worth_its_value()
    {
        InventoryCatalog catalog = Catalog();
        InventoryStore store = Create(catalog);
        long metal = catalog.ScrapValue(TestCatalog.Asset(ItemTechnicalNames.MetalParts), 1.0, 1);
        string stack = Add(store, ItemTechnicalNames.MetalParts, 3);

        ServiceReply reply = store.Commit(Buy(ValueOffer, new ItemAmountToConsume(stack, 3)), At(catalog, 0));

        Assert.Equal(200, reply.StatusCode);
        Assert.Equal(3 * metal, Value(catalog).Value);
        Assert.DoesNotContain(store.Inventory.Stash.Items, item => item.InstanceId == stack);
        Assert.Equal(1, Owned(store, ItemTechnicalNames.SheetMetal));
    }

    [Fact]
    public void The_items_picked_in_the_trade_window_pay_a_scrap_value_offer()
    {
        InventoryCatalog catalog = Catalog();
        InventoryStore store = Create(catalog);
        string stack = Add(store, ItemTechnicalNames.MetalParts, 5);

        ServiceReply invalid = store.Commit(Picked(stack, 0), At(catalog, 0));
        ServiceReply bought = store.Commit(Picked(stack, 3), At(catalog, 0));

        Assert.Equal((400, "invalid_inventory_operations"), (invalid.StatusCode, Assert.IsType<ErrorResponse>(invalid.Body).Error));
        Assert.Equal(200, bought.StatusCode);
        Assert.Equal(2, store.Inventory.Stash.Items.Single(item => item.InstanceId == stack).Quantity);
        Assert.Equal(1, Owned(store, ItemTechnicalNames.SheetMetal));
    }

    [Fact]
    public void A_scrap_value_offer_refuses_too_little_value_unaccepted_items_and_no_payment()
    {
        InventoryCatalog catalog = Catalog();
        InventoryStore store = Create(catalog);
        string metal = Add(store, ItemTechnicalNames.MetalParts, 3);
        string duck = store.Inventory.Stash.Items.Single(item => item.Type == ItemTechnicalNames.RubberDuck).InstanceId;
        string saved = _database.InventoryJson;

        InventoryOperationsRequest[] rejected =
        [
            Buy(ValueOffer, new ItemAmountToConsume(metal, 2)),
            Buy(ValueOffer, new ItemAmountToConsume(metal, 3), new ItemAmountToConsume(duck, 1)),
            Buy(ValueOffer, new ItemAmountToConsume(metal, 4)),
            Buy(ValueOffer, new ItemAmountToConsume(metal, 2), new ItemAmountToConsume(metal, 1)),
            Buy(ValueOffer),
        ];

        Assert.All(rejected, request =>
        {
            ServiceReply reply = store.Commit(request, At(catalog, 0));
            Assert.Equal((400, "offer_cost_not_met"), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
        });
        Assert.Equal(saved, _database.InventoryJson);
    }

    [Fact]
    public void A_scrap_value_offer_accepts_an_item_by_a_display_tag_and_keeps_no_change_for_value_beyond_it()
    {
        InventoryCatalog catalog = Catalog();
        InventoryStore store = Create(catalog);
        long ferro = catalog.ScrapValue(TestCatalog.Asset(ItemTechnicalNames.FerroI), 1.0, 1);
        Assert.True(ferro > Value(catalog).Value);
        string weapon = Add(store, ItemTechnicalNames.FerroI, 1);
        long coins = store.Inventory.Wallet.Sum(item => item.Quantity);

        Assert.Equal(200, store.Commit(Buy(ValueOffer, new ItemAmountToConsume(weapon, 1)), At(catalog, 0)).StatusCode);

        Assert.DoesNotContain(store.Inventory.Stash.Items, item => item.InstanceId == weapon);
        Assert.Equal(coins, store.Inventory.Wallet.Sum(item => item.Quantity));
        Assert.Equal(1, Owned(store, ItemTechnicalNames.SheetMetal));
    }

    [Fact]
    public void The_mods_installed_in_a_weapon_paid_with_go_to_the_stash()
    {
        InventoryCatalog catalog = Catalog();
        InventoryStore store = Create(catalog);
        string weapon = Add(store, ItemTechnicalNames.FerroI, 1);
        StructuralItemSlots slots = (StructuralItemSlots)catalog.ByAsset[TestCatalog.Asset(ItemTechnicalNames.FerroI)].SlotConfig!;
        string mod = Add(store, catalog.TechnicalName(((SingleItemSlot)catalog.ByAsset[slots.SlotAssetIds[0]].SlotConfig!).AllowedSlotAssetIds[0]), 1);
        string modSlot = store.Snapshot.Items.Single(item => item.InstanceId == weapon).Slots[0];
        Assert.Equal(200, store.Commit(new InventoryOperationsRequest([new SetItemParents(mod, [modSlot])], ""), At(catalog, 0)).StatusCode);
        Assert.DoesNotContain(store.Inventory.Stash.Items, item => item.InstanceId == mod);

        Assert.Equal(200, store.Commit(Buy(ValueOffer, new ItemAmountToConsume(weapon, 1)), At(catalog, 0)).StatusCode);

        Assert.DoesNotContain(store.Inventory.Stash.Items, item => item.InstanceId == weapon);
        Assert.Contains(store.Inventory.Stash.Items, item => item.InstanceId == mod);
    }

    [Fact]
    public void An_item_amounts_offer_takes_its_price_and_sells_its_stock_once()
    {
        InventoryCatalog catalog = Catalog();
        InventoryStore store = Create(catalog);
        store.AddItem(ItemTechnicalNames.RubberDuck, DateTimeOffset.UnixEpoch);

        Assert.Equal(200, store.Commit(Buy(AmountsOffer), At(catalog, 0)).StatusCode);
        ServiceReply again = store.Commit(Buy(AmountsOffer), At(catalog, 0));

        Assert.Equal(1, Owned(store, ItemTechnicalNames.RubberDuck));
        Assert.Equal(2, Owned(store, ItemTechnicalNames.Fabric));
        Assert.Equal((400, "offer_limit_reached"), (again.StatusCode, Assert.IsType<ErrorResponse>(again.Body).Error));
    }

    [Fact]
    public void A_lifetime_stock_counts_in_the_window_it_was_bought_in_and_is_full_when_the_week_returns()
    {
        InventoryCatalog catalog = Catalog();
        InventoryStore store = Create(catalog);
        string metal = Add(store, ItemTechnicalNames.MetalParts, 9);

        Assert.Equal(200, store.Commit(Buy(ValueOffer, 2, new ItemAmountToConsume(metal, 6)), At(catalog, 0)).StatusCode);
        ServiceReply soldOut = store.Commit(Buy(ValueOffer, new ItemAmountToConsume(metal, 3)), At(catalog, 0));
        OfferTransaction listed = Assert.Single(store.TimedOfferTransactions(At(catalog, 0)).TimedOfferTransactions);
        ServiceReply otherWeek = store.Commit(Buy(ValueOffer, new ItemAmountToConsume(metal, 3)), At(catalog, 1));
        IReadOnlyList<OfferTransaction> nextWeek = store.TimedOfferTransactions(At(catalog, 1)).TimedOfferTransactions;
        IReadOnlyList<OfferTransaction> returned = store.TimedOfferTransactions(At(catalog, 2)).TimedOfferTransactions;
        ServiceReply again = store.Commit(Buy(ValueOffer, new ItemAmountToConsume(metal, 3)), At(catalog, 2));

        Assert.Equal((400, "offer_limit_reached"), (soldOut.StatusCode, Assert.IsType<ErrorResponse>(soldOut.Body).Error));
        Assert.Equal((ValueOffer, 2L, catalog.EnvoyRotation.Start.ToUnixTimeSeconds()), (listed.OfferId, listed.Amount, listed.StartTime));
        Assert.Equal((400, "offer_not_available"), (otherWeek.StatusCode, Assert.IsType<ErrorResponse>(otherWeek.Body).Error));
        Assert.Empty(nextWeek);
        Assert.Empty(returned);
        Assert.Equal(200, again.StatusCode);
        Assert.Equal(3, Owned(store, ItemTechnicalNames.SheetMetal));
        OfferPurchases purchases = Assert.Single(store.BoughtOffers(At(catalog, 2)));
        Assert.Equal((1L, catalog.EnvoyOffers(At(catalog, 2))[0].EndDate), (purchases.Bought, purchases.Restocks!.Value.ToUnixTimeSeconds()));
    }

    [Fact]
    public void A_cosmetic_reward_becomes_owned_instead_of_a_stash_item()
    {
        InventoryCatalog catalog = Catalog();
        InventoryStore store = Create(catalog);
        store.AddItem(ItemTechnicalNames.Planks, DateTimeOffset.UnixEpoch);
        int stash = store.Inventory.Stash.Items.Count;

        ServiceReply reply = store.Commit(Buy(CosmeticOffer), At(catalog, 0));

        Assert.Equal(200, reply.StatusCode);
        Assert.Contains(Cosmetic(catalog).AssetId, store.Inventory.Cosmetics!.Owned);
        Assert.Equal(stash - 1, store.Inventory.Stash.Items.Count);
        Assert.Contains(Assert.IsType<InventoryOperationsResponse>(reply.Body).Changeset.Items.Created, item => item.GameAssetId == Cosmetic(catalog).AssetId);
    }

    [Fact]
    public void An_envoy_offer_paid_or_rewarded_with_items_players_cannot_hold_stops_the_launch()
    {
        OfferDescription valued = Offers(TestCatalog.Real)[0];
        (OfferDescription Offer, string Message)[] unsupported =
        [
            (valued with { Cost = new ItemScrapValueOfferCost([TestCatalog.StashContainer], [], 10) }, "accepts an item players cannot hold as payment"),
            (valued with { RewardPackage = new OfferRewardPackage([valued.RewardPackage.RewardedItems[0] with { GameAssetId = TestCatalog.StashContainer }]) },
                "costs or gives an item players cannot hold"),
        ];

        Assert.All(unsupported, entry =>
        {
            AresContent content = Content([new EnvoyWeek("A", [entry.Offer])]);
            Assert.Contains(entry.Message, Assert.Throws<AresContentException>(() =>
                new InventoryCatalog(TestCatalog.Data, content, StashUpgradePrices.Of(content.Stash))).Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Envoy_offers_need_no_dates_and_a_scrap_value_with_accepted_items()
    {
        OfferDescription valued = Offers(TestCatalog.Real)[0];
        (OfferDescription Offer, string Message)[] invalid =
        [
            (valued with { StartDate = 0 }, "must have no startDate and endDate"),
            (valued with { Cost = new ItemScrapValueOfferCost([], [], 10) }, "a positive scrap value in items accepted by id or by tag"),
            (valued with { Cost = (ItemScrapValueOfferCost)valued.Cost with { Value = 0 } }, "a positive scrap value in items accepted by id or by tag"),
            (valued with { Limited = new OfferLimit(-1, 1) }, "must have a stock"),
            (valued with { OfferId = TestCatalog.Content.TraderOffers[0].OfferId }, "which trader-offers.json lists too"),
        ];

        Assert.All(invalid, entry => Assert.Contains(entry.Message,
            Assert.Throws<AresContentException>(() => Content([new EnvoyWeek("A", [entry.Offer])])).Message, StringComparison.Ordinal));
    }

    [Fact]
    public void The_shipped_envoy_offers_hold_lifetime_stocks_and_every_cost_and_reward_is_held()
    {
        Assert.NotEmpty(TestCatalog.Content.EnvoyWeeks);
        Assert.All(TestCatalog.Content.EnvoyWeeks.SelectMany(week => week.Offers), offer => Assert.Equal(0, offer.Limited.RefreshInterval));
        Assert.Contains(TestCatalog.Content.EnvoyWeeks.SelectMany(week => week.Offers), offer => offer.Cost is ItemScrapValueOfferCost);
        Assert.NotEmpty(TestCatalog.Real.EnvoyOffers(DateTimeOffset.UnixEpoch));
    }

    private static DateTimeOffset At(InventoryCatalog catalog, long window) =>
        catalog.EnvoyRotation.Start + TimeSpan.FromTicks(catalog.EnvoyRotation.Period.Ticks * window) + TimeSpan.FromHours(1);

    private static ItemScrapValueOfferCost Value(InventoryCatalog catalog) => (ItemScrapValueOfferCost)catalog.Offer(ValueOffer)!.Cost;

    private static CosmeticItem Cosmetic(InventoryCatalog catalog) =>
        catalog.CosmeticRules.Grantable.First(item => !catalog.CosmeticRules.Seed.Owned.Contains(item.AssetId));

    // Week A: a scrap value offer (three Metal Parts' worth, or a weapon by one of its display tags), Sheet Metal x1, stock
    // 2; a Rubber Duck for Fabric x2, stock 1; Planks for a cosmetic, stock 1. Week B: Fabric for Planks, stock 1.
    private static IReadOnlyList<OfferDescription> Offers(InventoryCatalog real)
    {
        long ferro = TestCatalog.Asset(ItemTechnicalNames.FerroI);
        IReadOnlyList<string> duckTags = TestCatalog.Data.Items.DisplayTags.GetValueOrDefault(TestCatalog.Asset(ItemTechnicalNames.RubberDuck)) ?? [];
        string weaponTag = TestCatalog.Data.Items.DisplayTags[ferro].Select(tag => tag[..tag.LastIndexOf('.')])
            .First(parent => !duckTags.Any(tag => tag.StartsWith(parent + ".", StringComparison.Ordinal)));
        long metal = real.ScrapValue(TestCatalog.Asset(ItemTechnicalNames.MetalParts), 1.0, 1);
        return
        [
            Offer(ValueOffer, new ItemScrapValueOfferCost([TestCatalog.Asset(ItemTechnicalNames.MetalParts)], [weaponTag], 3 * metal), 2,
                (ItemTechnicalNames.SheetMetal, 1)),
            Offer(AmountsOffer, new ItemAmountsOfferCost([new ItemAssetAmount(TestCatalog.Asset(ItemTechnicalNames.RubberDuck), 1)]), 1, (ItemTechnicalNames.Fabric, 2)),
            Offer(CosmeticOffer, new ItemAmountsOfferCost([new ItemAssetAmount(TestCatalog.Asset(ItemTechnicalNames.Planks), 1)]), 1) with
            {
                RewardPackage = new OfferRewardPackage([new OfferRewardedItem(Cosmetic(real).AssetId, 1, 1.0, [], "", 0, HideInUi: false)]),
            },
            Offer(WeekBOffer, new ItemAmountsOfferCost([new ItemAssetAmount(TestCatalog.Asset(ItemTechnicalNames.Fabric), 1)]), 1, (ItemTechnicalNames.Planks, 1)),
        ];
    }

    private static OfferDescription Offer(long id, OfferCost cost, long stock, params (string Item, long Amount)[] rewards) => new(id, "NPC", "Envoy " + id, "", Owner, 0,
        true, [], new OfferCostPackage(cost is ItemAmountsOfferCost amounts ? [.. amounts.ItemAmounts.Select(price => new OfferCostItem(price.GameAssetId, price.Amount, 1.0))] : []),
        cost, new OfferRewardPackage([.. rewards.Select(reward => new OfferRewardedItem(TestCatalog.Asset(reward.Item), reward.Amount, 1.0, [], "", 0, HideInUi: false))]),
        id, OfferDescription.NoDate, OfferDescription.NoDate, new OfferLimit(0, stock));

    private InventoryCatalog Catalog()
    {
        IReadOnlyList<OfferDescription> offers = Offers(TestCatalog.Real);
        AresContent content = Content([new EnvoyWeek("A", [.. offers.Take(3)]), new EnvoyWeek("B", [offers[3]])]);
        return new InventoryCatalog(TestCatalog.Data, content, StashUpgradePrices.Of(content.Stash));
    }

    private AresContent Content(IReadOnlyList<EnvoyWeek> weeks)
    {
        ShippedContent.CopyTo(_directory);
        File.WriteAllText(Path.Combine(_directory, AresContent.EnvoyOffersFile), JsonSerializer.Serialize(new { weeks }, BackendJson.Options));
        return AresContent.Load(_directory);
    }

    private InventoryStore Create(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private static InventoryOperationsRequest Buy(long offerId, params ItemAmountToConsume[] payment) => Buy(offerId, 1, payment);

    private static InventoryOperationsRequest Buy(long offerId, long times, params ItemAmountToConsume[] payment) =>
        new([new AcceptOffer(offerId, times, payment, [])], "");

    // The purchase as the game writes it when the player picks what to pay with.
    private static InventoryOperationsRequest Picked(string stack, long amount) => JsonSerializer.Deserialize<InventoryOperationsRequest>($$"""
        {"operations":[{"discriminator":"acceptOffer","offerId":{{ValueOffer}},"times":1,"payment":[],"paymentByAmounts":[{"itemInstanceId":"{{stack}}","amount":{{amount}}}]}]}
        """, BackendJson.Options)!;

    private static long Owned(InventoryStore store, string type) => store.Inventory.Stash.Items.Where(item => item.Type == type).Sum(item => item.Quantity);

    private static string Add(InventoryStore store, string type, long quantity)
    {
        HashSet<string> existing = [.. store.Inventory.Stash.Items.Select(item => item.InstanceId)];
        store.AddItem(type, DateTimeOffset.UnixEpoch, quantity);
        return store.Inventory.Stash.Items.Single(item => !existing.Contains(item.InstanceId)).InstanceId;
    }

    public void Dispose()
    {
        _database.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
