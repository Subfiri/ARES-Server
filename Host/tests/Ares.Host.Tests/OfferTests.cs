using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class OfferTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-offers-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Every_permanent_offer_costs_and_gives_supported_items()
    {
        IReadOnlyDictionary<string, long> supported = TestCatalog.Definitions.AssetIds;
        Assert.All(TestCatalog.Content.TraderOffers.SelectMany(offer => Assert.IsType<ItemAmountsOfferCost>(offer.Cost).ItemAmounts.Select(price => price.GameAssetId)
                .Concat(offer.RewardPackage.RewardedItems.Select(reward => reward.GameAssetId))),
            asset => Assert.Contains(asset, supported.Values));
        Assert.Equal([.. TestCatalog.Content.TraderOffers, .. TestCatalog.Content.WorkshopOffers, .. TestCatalog.Content.SkinOffers, .. TestCatalog.Content.Scrappy.Offers,
                ..TestCatalog.Content.FieldCrafting.Recipes, .. TestCatalog.Content.FieldCrafting.Salvages, .. TestCatalog.Content.OutpostOffers, TestCatalog.Content.Outpost.MoveIn,
                .. TestCatalog.Real.EnvoyOffers(DateTimeOffset.UnixEpoch)],
            new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).GameData(DateTimeOffset.UnixEpoch).OfferDescriptions.OfferDescriptions);
    }

    [Fact]
    public void What_a_raider_crafts_or_salvages_in_a_raid_is_not_for_sale()
    {
        InventoryStore store = Create();
        OfferDescription recipe = TestCatalog.Content.FieldCrafting.Recipes[0];
        OfferDescription salvage = TestCatalog.Content.FieldCrafting.Salvages[0];

        Assert.All((OfferDescription[])[recipe, salvage], offer =>
        {
            ServiceReply reply = store.Commit(Buy(offer, 1), DateTimeOffset.UnixEpoch);
            Assert.Equal((400, "offer_not_available"), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
        });
    }

    [Fact]
    public void Buying_takes_the_price_from_smaller_seed_stacks_first_and_adds_the_reward()
    {
        InventoryStore store = Create();
        OfferDescription offer = Offer(ItemTechnicalNames.SheetMetal);
        Assert.Equal(3, Price(offer));
        string small = Add(store, ItemTechnicalNames.AssortedSeeds, 2);
        string large = Add(store, ItemTechnicalNames.AssortedSeeds, 5);

        ServiceReply reply = store.Commit(Buy(offer, 1), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        ItemChanges changes = Changes(reply);
        Assert.Equal([small], changes.Deleted);
        Assert.Contains(changes.Updated, item => item.InstanceId == large && item.Amount == 4);
        InventoryItem bought = Assert.Single(changes.Created, item => item.GameAssetId == TestCatalog.Definitions.AssetIds[ItemTechnicalNames.SheetMetal]);
        Assert.Equal(1, bought.Amount);
        Assert.Equal(4, Owned(store, ItemTechnicalNames.AssortedSeeds));
        Assert.Equal(1, Owned(store, ItemTechnicalNames.SheetMetal));
    }

    [Fact]
    public void Buying_several_fills_the_owned_stack_then_starts_a_new_one()
    {
        InventoryStore store = Create();
        OfferDescription offer = Offer(ItemTechnicalNames.MetalParts);
        long max = MaxAmount(store, ItemTechnicalNames.MetalParts);
        string existing = Add(store, ItemTechnicalNames.MetalParts, max - 1);
        Add(store, ItemTechnicalNames.AssortedSeeds, 3 * Price(offer));

        ServiceReply reply = store.Commit(Buy(offer, 3), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        ItemChanges changes = Changes(reply);
        Assert.Contains(changes.Updated, item => item.InstanceId == existing && item.Amount == max);
        Assert.Equal(2, Assert.Single(changes.Created, item => item.GameAssetId == TestCatalog.Definitions.AssetIds[ItemTechnicalNames.MetalParts]).Amount);
        Assert.Equal(0, Owned(store, ItemTechnicalNames.AssortedSeeds));
        Assert.Equal(max + 2, Owned(store, ItemTechnicalNames.MetalParts));
    }

    [Fact]
    public void Buying_takes_the_price_from_the_stacks_the_client_names()
    {
        InventoryStore store = Create();
        OfferDescription offer = Offer(ItemTechnicalNames.Planks);
        string small = Add(store, ItemTechnicalNames.AssortedSeeds, 2);
        string large = Add(store, ItemTechnicalNames.AssortedSeeds, 10);

        Assert.Equal(200, store.Commit(Buy(offer, 2, new ItemAmountToConsume(large, 2 * Price(offer))), DateTimeOffset.UnixEpoch).StatusCode);

        Assert.Equal(2, Amount(store, small));
        Assert.Equal(10 - (2 * Price(offer)), Amount(store, large));
        Assert.Equal(2, Owned(store, ItemTechnicalNames.Planks));
    }

    [Fact]
    public void Rejected_purchases_change_nothing()
    {
        InventoryStore store = Create();
        OfferDescription offer = Offer(ItemTechnicalNames.SheetMetal);
        string seeds = Add(store, ItemTechnicalNames.AssortedSeeds, Price(offer) - 1);
        string duck = store.Inventory.Stash.Items.Single(item => item.Type == ItemTechnicalNames.RubberDuck).InstanceId;
        PlayerInventory before = store.Inventory;

        (InventoryOperationsRequest Request, string Error)[] rejected =
        [
            (Buy(offer, 1), "offer_cost_not_met"),
            (Buy(offer with { OfferId = -1 }, 1), "unknown_offer"),
            (Buy(offer, 0), "invalid_inventory_operations"),
            (Buy(offer, 1, new ItemAmountToConsume(seeds, Price(offer))), "offer_cost_not_met"),
            (Buy(offer, 1, new ItemAmountToConsume(duck, 1)), "offer_cost_not_met"),
            (Buy(offer, long.MaxValue), "invalid_inventory_move"),
        ];

        Assert.All(rejected, entry =>
        {
            ServiceReply reply = store.Commit(entry.Request, DateTimeOffset.UnixEpoch);
            Assert.Equal((400, entry.Error), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
        });
        Assert.Equal(before.Revision, store.Inventory.Revision);
        Assert.Equal(before.Stash.Items, store.Inventory.Stash.Items);
    }

    [Fact]
    public void A_reward_needing_a_new_stack_in_a_full_stash_is_rejected()
    {
        InventoryStore store = Create();
        OfferDescription offer = Offer(ItemTechnicalNames.Fabric);
        Add(store, ItemTechnicalNames.AssortedSeeds, Price(offer) + 1);
        store.Import(TestStash.Full(store.Inventory), store.Inventory.Revision);
        long revision = store.Inventory.Revision;

        ServiceReply reply = store.Commit(Buy(offer, 1), DateTimeOffset.UnixEpoch);

        Assert.Equal((400, "stash_full"), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
        Assert.Equal(revision, store.Inventory.Revision);
    }

    [Fact]
    public void A_new_inventory_owns_every_unlock_item_as_a_top_level_item_once()
    {
        InventoryStore store = Create();
        long revision = store.Inventory.Revision;

        store.InitializeLayout(DateTimeOffset.UnixEpoch);

        Assert.Equal(revision, store.Inventory.Revision);
        IReadOnlyList<long> unlocks = [.. TestCatalog.Content.UnlockItems.Select(item => item.GameAssetId)];
        Assert.Equal(unlocks.Concat(TestCatalog.Real.EmoteRules.Starting), store.Inventory.Unlocks);
        IReadOnlyList<InventoryItem> items = store.Snapshot.Items;
        Assert.All(unlocks, unlock =>
        {
            InventoryItem item = Assert.Single(items, item => item.GameAssetId == unlock);
            Assert.Equal(1, item.Amount);
            Assert.DoesNotContain(items, parent => parent.Slots.Contains(item.InstanceId));
        });
        Assert.Equal(TestCatalog.Content.UnlockItems, store.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions.Where(item => unlocks.Contains(item.GameAssetId)));
    }

    [Fact]
    public void An_existing_inventory_without_unlock_items_gets_them_on_load_and_keeps_its_items()
    {
        InventoryStore store = Create();
        Add(store, ItemTechnicalNames.AssortedSeeds, 5);
        store.Import(store.Inventory with { Unlocks = [] }, store.Inventory.Revision);
        PlayerInventory before = store.Inventory;

        InventoryStore loaded = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        loaded.InitializeLayout(DateTimeOffset.UnixEpoch);

        Assert.Equal(TestCatalog.Content.UnlockItems.Select(item => item.GameAssetId).Concat(TestCatalog.Real.EmoteRules.Starting), loaded.Inventory.Unlocks);
        Assert.Equal(before.Stash.Items, loaded.Inventory.Stash.Items);
        Assert.Equal(before.Revision + 1, loaded.Inventory.Revision);
    }

    [Fact]
    public void A_limited_offer_needs_its_required_items()
    {
        InventoryStore store = Create();
        OfferDescription offer = Limited("Simple Gun Parts");
        Seeds(store, Price(offer));
        store.Import(store.Inventory with { Unlocks = [] }, store.Inventory.Revision);
        long revision = store.Inventory.Revision;

        ServiceReply reply = store.Commit(Buy(offer, 1), s_day);

        Assert.Equal((400, "offer_requirements_not_met"), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
        Assert.Equal(revision, store.Inventory.Revision);
        Assert.Equal(200, store.Commit(Buy(Offer(ItemTechnicalNames.MetalParts), 1), s_day).StatusCode);
    }

    [Fact]
    public void A_limited_offer_sells_its_stock_once_per_period_and_reports_the_transaction()
    {
        InventoryStore store = Create();
        OfferDescription offer = Limited("Simple Gun Parts");
        long stock = offer.Limited.MaxAmount;
        Seeds(store, (stock + 1) * Price(offer));

        ServiceReply first = store.Commit(Buy(offer, 2), s_day);
        ServiceReply rest = store.Commit(Buy(offer, stock - 2), s_day.AddHours(1));
        ServiceReply over = store.Commit(Buy(offer, 1), s_day.AddHours(2));

        ChangedOfferTransaction created = Assert.Single(Offers(first).TransactionsCreated);
        Assert.Empty(Offers(first).TransactionsUpdated);
        Assert.Equal((offer.OfferId, 2L, s_day.ToUnixTimeSeconds()), (created.OfferId, created.Amount, created.StartTime));
        Assert.True(Guid.TryParse(created.Id, out _));
        Assert.Equal(created with { Amount = stock }, Assert.Single(Offers(rest).TransactionsUpdated));
        Assert.Empty(Offers(rest).TransactionsCreated);
        Assert.Equal((400, "offer_limit_reached"), (over.StatusCode, Assert.IsType<ErrorResponse>(over.Body).Error));
        Assert.Equal(stock, Owned(store, ItemTechnicalNames.SimpleGunParts));
        Assert.Equal(Price(offer), Owned(store, ItemTechnicalNames.AssortedSeeds));
        OfferTransaction listed = Assert.Single(store.TimedOfferTransactions(DateTimeOffset.UnixEpoch).TimedOfferTransactions);
        Assert.Equal((created.Id, offer.OfferId, stock, created.StartTime, 0L), (listed.TransactionId, listed.OfferId, listed.Amount, listed.StartTime, listed.DurationInSeconds));
        Assert.True(Guid.TryParse(listed.OwnerInstanceId, out _));
    }

    [Fact]
    public void A_purchase_answers_with_the_short_transaction_and_the_sign_in_list_with_the_long_one()
    {
        InventoryStore store = Create();
        OfferDescription offer = Limited("Simple Gun Parts");
        Seeds(store, 2 * Price(offer));

        JsonElement created = Assert.Single(Sent(store.Commit(Buy(offer, 1), s_day), "transactionsCreated"));
        JsonElement updated = Assert.Single(Sent(store.Commit(Buy(offer, 1), s_day.AddHours(1)), "transactionsUpdated"));
        JsonElement listed = JsonSerializer.SerializeToElement(Assert.Single(store.TimedOfferTransactions(s_day.AddHours(2)).TimedOfferTransactions), BackendJson.Options);

        Assert.All((JsonElement[])[created, updated], sent => Assert.Equal(["id", "offerId", "amount", "startTime"], sent.EnumerateObject().Select(member => member.Name)));
        Assert.Equal((1L, 2L), (created.GetProperty("amount").GetInt64(), updated.GetProperty("amount").GetInt64()));
        // The game finds the transaction it knows from its list by this id.
        Assert.All((JsonElement[])[created, updated], sent => Assert.Equal(listed.GetProperty("transactionId").GetString(), sent.GetProperty("id").GetString()));
        return;

        static IEnumerable<JsonElement> Sent(ServiceReply reply, string list) =>
            JsonSerializer.SerializeToElement(reply.Body, BackendJson.Options).GetProperty("changeset").GetProperty("offers").GetProperty(list).EnumerateArray();
    }

    [Fact]
    public void The_operator_lists_the_offers_bought_this_period_with_their_restock_time()
    {
        InventoryStore store = Create();
        OfferDescription bought = Limited("Simple Gun Parts");
        OfferDescription yesterday = Limited("Battery");
        Seeds(store, (2 * Price(bought)) + Price(yesterday));
        Assert.Equal(200, store.Commit(Buy(yesterday, 1), s_day.AddHours(-1)).StatusCode);
        Assert.Equal(200, store.Commit(Buy(bought, 2), s_day.AddHours(3)).StatusCode);

        OfferPurchases listed = Assert.Single(store.BoughtOffers(s_day.AddHours(4)));

        Assert.Equal((bought, 2L, s_day.AddDays(1)), (listed.Offer, listed.Bought, listed.Restocks));
    }

    [Fact]
    public void The_operator_restocks_one_limited_offer_or_all_of_them()
    {
        InventoryStore store = Create();
        OfferDescription first = Limited("Simple Gun Parts");
        OfferDescription second = Limited("Battery");
        Seeds(store, (first.Limited.MaxAmount * Price(first)) + Price(first) + (2 * Price(second)));
        Assert.Equal(200, store.Commit(Buy(first, first.Limited.MaxAmount), s_day).StatusCode);
        Assert.Equal(200, store.Commit(Buy(second, 1), s_day).StatusCode);

        Assert.Equal(1, store.RestockOffers(first.OfferId));
        Assert.Equal(0, store.RestockOffers(first.OfferId));
        Assert.Equal([second.OfferId], store.TimedOfferTransactions(DateTimeOffset.UnixEpoch).TimedOfferTransactions.Select(transaction => transaction.OfferId));
        Assert.Equal(200, store.Commit(Buy(first, 1), s_day.AddHours(1)).StatusCode);
        Assert.Equal(2, store.RestockOffers());
        Assert.Empty(store.TimedOfferTransactions(DateTimeOffset.UnixEpoch).TimedOfferTransactions);
        Assert.Equal(200, store.Commit(Buy(second, 1), s_day.AddHours(2)).StatusCode);
        Assert.Equal(1, Assert.Single(store.BoughtOffers(s_day.AddHours(2))).Bought);
    }

    [Fact]
    public void A_limited_offer_restocks_at_utc_midnight()
    {
        InventoryStore store = Create();
        OfferDescription offer = Limited("Complex Gun Parts");
        Assert.Equal((1, 86400), (offer.Limited.MaxAmount, offer.Limited.RefreshInterval));
        Seeds(store, 3 * Price(offer));
        DateTimeOffset evening = s_day.AddHours(23).AddMinutes(59);
        DateTimeOffset midnight = s_day.AddDays(1);

        Assert.Equal(200, store.Commit(Buy(offer, 1), evening).StatusCode);
        Assert.Equal("offer_limit_reached", Assert.IsType<ErrorResponse>(store.Commit(Buy(offer, 1), midnight.AddSeconds(-1)).Body).Error);
        ServiceReply next = store.Commit(Buy(offer, 1), midnight);

        ChangedOfferTransaction restocked = Assert.Single(Offers(next).TransactionsUpdated);
        Assert.Equal((1L, midnight.ToUnixTimeSeconds()), (restocked.Amount, restocked.StartTime));
        Assert.Equal("offer_limit_reached", Assert.IsType<ErrorResponse>(store.Commit(Buy(offer, 1), midnight.AddHours(12)).Body).Error);
        Assert.Equal(Price(offer), Owned(store, ItemTechnicalNames.AssortedSeeds));
    }

    [Fact]
    public void A_limited_offer_purchase_count_persists_across_reloads_until_utc_midnight()
    {
        InventoryStore store = Create();
        OfferDescription offer = Limited("Simple Gun Parts");
        long stock = offer.Limited.MaxAmount;
        Assert.True(stock >= 2);
        Seeds(store, (stock + 1) * Price(offer));

        Assert.Equal(200, store.Commit(Buy(offer, 2), s_day).StatusCode);

        // Reload a fresh InventoryStore from MongoDB to simulate a Host restart.
        InventoryStore reloaded = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        OfferTransaction persisted = Assert.Single(reloaded.TimedOfferTransactions(s_day.AddHours(1)).TimedOfferTransactions);
        Assert.Equal((offer.OfferId, 2L, s_day.ToUnixTimeSeconds()), (persisted.OfferId, persisted.Amount, persisted.StartTime));
        Assert.Equal(2L, Assert.Single(reloaded.BoughtOffers(s_day.AddHours(1))).Bought);
        ServiceReply over = reloaded.Commit(Buy(offer, stock - 1), s_day.AddHours(2));
        Assert.Equal((400, "offer_limit_reached"), (over.StatusCode, Assert.IsType<ErrorResponse>(over.Body).Error));

        // After UTC midnight, the next purchase starts a new period with full stock.
        DateTimeOffset nextDay = s_day.AddDays(1);
        ServiceReply afterReset = reloaded.Commit(Buy(offer, 1), nextDay);
        Assert.Equal(200, afterReset.StatusCode);
        ChangedOfferTransaction reset = Assert.Single(Offers(afterReset).TransactionsUpdated);
        Assert.Equal((offer.OfferId, 1L, nextDay.ToUnixTimeSeconds()), (reset.OfferId, reset.Amount, reset.StartTime));
    }

    [Fact]
    public void A_retried_purchase_is_counted_once()
    {
        InventoryStore store = Create();
        OfferDescription offer = Limited("Simple Gun Parts");
        Seeds(store, 3 * Price(offer));
        InventoryOperationsRequest request = Buy(offer, 2) with { RequestId = "limited-retry" };

        ServiceReply first = store.Commit(request, s_day);
        ServiceReply retried = store.Commit(request, s_day.AddMinutes(1));

        Assert.Equal((200, 200), (first.StatusCode, retried.StatusCode));
        Assert.Equal(Assert.Single(Offers(first).TransactionsCreated), Assert.Single(Offers(retried).TransactionsUpdated));
        Assert.Equal(2, Assert.Single(store.Inventory.OfferTransactions).Amount);
        Assert.Equal(Price(offer), Owned(store, ItemTechnicalNames.AssortedSeeds));
    }

    [Fact]
    public void A_retried_direct_offer_purchase_is_counted_once_and_distinct_requests_both_succeed()
    {
        InventoryStore store = Create();
        OfferDescription offer = Limited("Simple Gun Parts");
        Seeds(store, 3 * Price(offer));
        InventoryOperationsRequest retry = store.OfferOperations(new AcceptOfferRequest(offer.OfferId, [], 1, "direct-offer-retry"));

        ServiceReply first = store.Commit(retry, s_day);
        ServiceReply retried = store.Commit(retry, s_day.AddMinutes(1));
        ServiceReply second = store.Commit(store.OfferOperations(new AcceptOfferRequest(offer.OfferId, [], 1, "direct-offer-second")), s_day.AddMinutes(2));

        Assert.Equal((200, 200, 200), (first.StatusCode, retried.StatusCode, second.StatusCode));
        Assert.Equal(Assert.Single(Offers(first).TransactionsCreated), Assert.Single(Offers(retried).TransactionsUpdated));
        Assert.Equal(2, Assert.Single(Offers(second).TransactionsUpdated).Amount);
        Assert.Equal(2, Assert.Single(store.Inventory.OfferTransactions).Amount);
        Assert.Equal(Price(offer), Owned(store, ItemTechnicalNames.AssortedSeeds));
    }

    [Fact]
    public void Unlimited_offers_record_no_transaction_and_offers_of_one_trader_share_an_owner()
    {
        InventoryStore store = Create();
        OfferDescription first = Limited("Simple Gun Parts");
        OfferDescription second = Limited("Battery");
        Seeds(store, 3 * Price(Offer(ItemTechnicalNames.SheetMetal)) + Price(first) + Price(second));

        ServiceReply unlimited = store.Commit(Buy(Offer(ItemTechnicalNames.SheetMetal), 3), s_day);
        Assert.Equal(200, store.Commit(Buy(first, 1), s_day).StatusCode);
        Assert.Equal(200, store.Commit(Buy(second, 1), s_day).StatusCode);

        Assert.Equal(200, unlimited.StatusCode);
        Assert.Empty(Offers(unlimited).TransactionsCreated);
        Assert.Empty(Offers(unlimited).TransactionsUpdated);
        IReadOnlyList<OfferTransaction> listed = store.TimedOfferTransactions(DateTimeOffset.UnixEpoch).TimedOfferTransactions;
        Assert.Equal([first.OfferId, second.OfferId], listed.Select(transaction => transaction.OfferId));
        Assert.Single(listed.Select(transaction => transaction.OwnerInstanceId).Distinct());
        Assert.Equal(2, listed.Select(transaction => transaction.TransactionId).Distinct().Count());
    }

    [Fact]
    public void Offers_of_different_traders_have_different_owners()
    {
        InventoryStore store = Create();
        OfferDescription[] offers = [.. TestCatalog.Content.TraderOffers.Where(offer => offer.Limited.MaxAmount > 0).GroupBy(offer => offer.OwnerGameAssetId)
            .Select(group => group.First())];
        Assert.True(offers.Length > 1);
        foreach (OfferDescription offer in offers)
        {
            AddPrice(store, offer);
            Assert.Equal(200, store.Commit(Buy(offer, 1), s_day).StatusCode);
        }

        IReadOnlyList<OfferTransaction> listed = store.TimedOfferTransactions(DateTimeOffset.UnixEpoch).TimedOfferTransactions;
        Assert.Equal(offers.Length, listed.Count);
        Assert.Equal(offers.Length, listed.Select(transaction => transaction.OwnerInstanceId).Distinct().Count());
    }

    [Fact]
    public void A_coin_priced_offer_takes_the_price_from_the_wallet_by_itself_or_when_named()
    {
        InventoryStore store = Create();
        OfferDescription offer = CoinOffer(_ => true);
        long price = Price(offer);
        store.AddItem(ItemTechnicalNames.Coins, DateTimeOffset.UnixEpoch, 2 * price);
        string wallet = Assert.Single(store.Inventory.Wallet).InstanceId;

        ServiceReply automatic = store.Commit(Buy(offer, 1), DateTimeOffset.UnixEpoch);
        Assert.Equal(200, automatic.StatusCode);
        Assert.Contains(Changes(automatic).Updated, item => item.InstanceId == wallet && item.Amount == price);
        Assert.Contains(Changes(automatic).Created, item => item.GameAssetId == Reward(offer));
        ServiceReply named = store.Commit(Buy(offer, 1, new ItemAmountToConsume(wallet, price)), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, named.StatusCode);
        Assert.Equal([wallet], Changes(named).Deleted);
        Assert.Empty(store.Inventory.Wallet);
        Assert.Equal(2 * offer.RewardPackage.RewardedItems.Single().Amount, Owned(store, Type(Reward(offer))));
    }

    [Fact]
    public void A_coin_priced_offer_is_rejected_without_enough_coins()
    {
        InventoryStore store = Create();
        OfferDescription offer = CoinOffer(_ => true);
        long price = Price(offer);
        store.AddItem(ItemTechnicalNames.Coins, DateTimeOffset.UnixEpoch, price - 1);
        string wallet = Assert.Single(store.Inventory.Wallet).InstanceId;
        PlayerInventory before = store.Inventory;
        InventoryOperationsRequest[] requests = [Buy(offer, 1), Buy(offer, 1, new ItemAmountToConsume(wallet, price))];

        Assert.All(requests, request =>
        {
            ServiceReply reply = store.Commit(request, DateTimeOffset.UnixEpoch);
            Assert.Equal((400, "offer_cost_not_met"), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
        });
        Assert.Equal(before.Revision, store.Inventory.Revision);
        Assert.Equal(before.Wallet, store.Inventory.Wallet);
    }

    [Fact]
    public void A_reward_amount_past_the_stack_size_starts_a_new_stack()
    {
        InventoryStore store = Create();
        OfferDescription offer = CoinOffer(offer => offer.RewardPackage.RewardedItems.Single().Amount > 1);
        string type = Type(Reward(offer));
        long amount = offer.RewardPackage.RewardedItems.Single().Amount;
        long max = MaxAmount(store, type);
        long times = (max / amount) + 1;
        Assert.Equal(0, Owned(store, type));
        store.AddItem(ItemTechnicalNames.Coins, DateTimeOffset.UnixEpoch, times * Price(offer));

        ServiceReply reply = store.Commit(Buy(offer, times), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        Assert.Equal([(times * amount) - max, max], Changes(reply).Created.Where(item => item.GameAssetId == Reward(offer)).Select(item => item.Amount).Order());
        Assert.Empty(store.Inventory.Wallet);
    }

    [Fact]
    public void An_offer_costing_or_giving_an_item_players_cannot_hold_stops_the_launch()
    {
        GameDataSet data = TestCatalog.Data;
        OfferDescription offer = TestCatalog.Content.TraderOffers[0];
        long unlock = TestCatalog.Content.UnlockItems[0].GameAssetId;
        OfferDescription[] unsupported =
        [
            offer with { Cost = new ItemAmountsOfferCost([new ItemAssetAmount(unlock, 1)]), CostPackage = new OfferCostPackage([new OfferCostItem(unlock, 1, 1)]) },
            offer with { RewardPackage = new OfferRewardPackage([offer.RewardPackage.RewardedItems.Single() with { GameAssetId = TestCatalog.StashContainer }]) },
        ];

        Assert.All(unsupported, changed =>
        {
            ShippedContent.CopyTo(_directory);
            File.WriteAllText(Path.Combine(_directory, AresContent.TraderOffersFile), JsonSerializer.Serialize(new[] { changed }, BackendJson.Options));
            AresContent content = AresContent.Load(_directory);

            Assert.Contains($"Offer {offer.OfferId} ({offer.Title})", Assert.Throws<AresContentException>(() =>
                new InventoryCatalog(data, content, StashUpgradePrices.Of(content.Stash))).Message, StringComparison.Ordinal);
        });
    }

    private static readonly DateTimeOffset s_day = new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);

    private static OfferDescription Limited(string title) => TestCatalog.Content.TraderOffers.Single(offer => offer.Title == title && offer.Limited.MaxAmount > 0);

    private static OfferChanges Offers(ServiceReply reply) => Assert.IsType<InventoryOperationsResponse>(reply.Body).Changeset.Offers;

    private static void Seeds(InventoryStore store, long amount) => AddStacks(store, ItemTechnicalNames.AssortedSeeds, amount);

    private static void AddPrice(InventoryStore store, OfferDescription offer)
    {
        foreach (ItemAssetAmount price in Assert.IsType<ItemAmountsOfferCost>(offer.Cost).ItemAmounts)
        {
            AddStacks(store, Type(price.GameAssetId), price.Amount);
        }
    }

    // Adds the items in stacks no larger than a stack may be.
    private static void AddStacks(InventoryStore store, string type, long amount)
    {
        long max = MaxAmount(store, type);
        for (long left = amount; left > 0; left -= max)
        {
            store.AddItem(type, DateTimeOffset.UnixEpoch, Math.Min(left, max));
        }
    }

    // An unlimited offer without requirements, paid in coins only.
    private static OfferDescription CoinOffer(Func<OfferDescription, bool> matches) =>
        TestCatalog.Content.TraderOffers.First(offer => offer.RequiredItems.Count == 0 && offer.Limited.MaxAmount == 0
            && Assert.IsType<ItemAmountsOfferCost>(offer.Cost).ItemAmounts.Single().GameAssetId == TestCatalog.Asset(ItemTechnicalNames.Coins) && matches(offer));

    private static long Reward(OfferDescription offer) => offer.RewardPackage.RewardedItems.Single().GameAssetId;

    private static string Type(long assetId) => TestCatalog.Definitions.AssetIds.Single(pair => pair.Value == assetId).Key;

    private static OfferDescription Offer(string reward) =>
        TestCatalog.Content.TraderOffers.Single(offer => offer.RewardPackage.RewardedItems.Single().GameAssetId == TestCatalog.Definitions.AssetIds[reward]);

    private static long Price(OfferDescription offer) => Assert.IsType<ItemAmountsOfferCost>(offer.Cost).ItemAmounts.Single().Amount;

    private static InventoryOperationsRequest Buy(OfferDescription offer, long amount, params ItemAmountToConsume[] stacks) =>
        new([new AcceptOffer(offer.OfferId, amount, stacks, [])], "");

    private static ItemChanges Changes(ServiceReply reply) => Assert.IsType<InventoryOperationsResponse>(reply.Body).Changeset.Items;

    private static long Amount(InventoryStore store, string itemId) => store.Snapshot.Items.Single(item => item.InstanceId == itemId).Amount;

    private static long Owned(InventoryStore store, string type) => store.Inventory.Stash.Items.Where(item => item.Type == type).Sum(item => item.Quantity);

    private static long MaxAmount(InventoryStore store, string type) =>
        store.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions.Single(item => item.GameAssetId == TestCatalog.Definitions.AssetIds[type]).MaxAmount;

    private static string Add(InventoryStore store, string type, long quantity)
    {
        HashSet<string> existing = [.. store.Inventory.Stash.Items.Select(item => item.InstanceId)];
        store.AddItem(type, DateTimeOffset.UnixEpoch, quantity);
        return store.Inventory.Stash.Items.Single(item => !existing.Contains(item.InstanceId)).InstanceId;
    }

    private InventoryStore Create()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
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
