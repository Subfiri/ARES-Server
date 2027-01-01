using System.Net;
using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Events;
using Ares.Common.Game.RewardPasses;
using Ares.Common.Game.Store;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>The store: buying products and bundles, and a Reward Pass.</summary>
public sealed class StoreTests : IDisposable
{
    // Tokens are the coins of the synthetic game; a pack of ten costs 43 of another currency. An emote, wires for the stash, both as a bundle with oil, and the premium of a pass whose two levels cost 100 each.
    private const long Emote = 1;
    private const long Wires = 2;
    private const long Set = 3;
    private const long Premium = 4;
    private const long Pack = 5;
    private const long Pass = 1000;
    private const long PremiumItem = Pass + 5;
    private const long EmoteId = SyntheticHost.ExtraEmote;

    private static readonly DateTimeOffset s_now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private const string Currency = ItemTechnicalNames.Coins;

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_product_is_paid_and_given_in_one_step_and_owned_once()
    {
        InventoryStore store = Create(tokens: 1000);

        StoreReconcileResponse bought = Assert.IsType<StoreReconcileResponse>(Buy(store, Emote).Body);

        Assert.Equal([Emote], bought.ProductIds);
        Assert.Contains(bought.Changeset.Items.Created, item => item.GameAssetId == EmoteId);
        Assert.Contains(EmoteId, store.Inventory.Unlocks);
        Assert.Equal(600, Tokens(store));
        Refused("product_already_owned", store, Emote);
        Assert.Equal(600, Tokens(Reload(store.Catalog)));
    }

    [Fact]
    public void What_goes_to_the_stash_can_be_bought_again()
    {
        InventoryStore store = Create(tokens: 1000);

        Assert.Equal(200, Buy(store, Wires).StatusCode);
        Assert.Equal(200, Buy(store, Wires).StatusCode);

        Assert.Equal((800, 10), (Tokens(store), Stash(store, ItemTechnicalNames.Wires)));
    }

    [Fact]
    public void A_purchase_sent_again_is_paid_once_and_one_bought_again_twice()
    {
        InventoryStore store = Create(tokens: 1000);
        RequestKey first = new("a", new string('0', 64));

        ServiceReply bought = store.Once(first, () => Buy(store, Wires));
        ServiceReply repeated = Reload(store.Catalog).Once(first, () => Buy(store, Wires));
        Assert.Equal(JsonSerializer.Serialize(bought.Body, BackendJson.Options), JsonSerializer.Serialize(repeated.Body, BackendJson.Options));
        Assert.Equal((900, 5), (Tokens(store), Stash(store, ItemTechnicalNames.Wires)));

        Assert.Equal(200, store.Once(first with { Id = "b" }, () => Buy(store, Wires)).StatusCode);
        Assert.Equal((800, 10), (Tokens(store), Stash(store, ItemTechnicalNames.Wires)));
    }

    [Fact]
    public void Nothing_is_bought_with_too_few_tokens_or_without_room()
    {
        InventoryStore store = Create(tokens: 399);
        Refused("insufficient_funds", store, Emote);
        Refused("insufficient_funds", store, Wires, Emote);
        Assert.Equal((399, 0), (Tokens(store), Stash(store, ItemTechnicalNames.Wires)));

        IReadOnlyList<OwnedItem> full = [.. Enumerable.Range(0, store.Catalog.StashCapacity(store.Inventory.Stash)).Select(_ => Item(ItemTechnicalNames.MetalParts, 1000))];
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = full } }, store.Inventory.Revision);
        Refused("stash_full", store, Wires);
        Assert.Equal(399, Tokens(store));
    }

    [Fact]
    public void A_stash_with_more_items_than_slots_takes_nothing_from_the_store_or_a_pass()
    {
        InventoryStore store = Create(tokens: 1000);
        store.AddItem(SyntheticHost.PassCurrencies[2], s_now, 100);
        OwnedItem[] over = [.. Enumerable.Range(0, store.Catalog.StashCapacity(store.Inventory.Stash) + 2).Select(_ => Item(ItemTechnicalNames.MetalParts, 1000))];
        _database.ReplaceInventory(JsonSerializer.Serialize(store.Inventory with { Stash = store.Inventory.Stash with { Items = over } }, InventoryStore.SerializationOptions));
        store = Reload(store.Catalog);

        Refused("stash_full", store, Wires);
        Assert.Equal(1000, Tokens(store));

        // What needs no slot is sold, and the oil of the pass waits.
        Assert.Equal(200, Buy(store, Emote).StatusCode);
        Assert.Equal(200, Buy(store, Premium).StatusCode);
        Assert.Equal(over.Select(item => item.InstanceId), Reload(store.Catalog).Inventory.Stash.Items.Select(item => item.InstanceId));

        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);
        _ = store.ClaimRewardPass(s_now);
        _ = store.ClaimRewardPass(s_now);
        Assert.Equal(1, Stash(store, ItemTechnicalNames.Oil));
    }

    [Fact]
    public void A_bundle_gives_all_its_products_and_costs_less_by_what_is_owned_of_them()
    {
        InventoryStore store = Create(tokens: 1000);
        _ = Buy(store, Emote);

        // 450 for the bundle, less 400 for the emote.
        RefusedFor("product_price_changed", store, 450, Set);
        Assert.Equal(200, BuyFor(store, 50, Set).StatusCode);

        Assert.Equal((550, 5, 1), (Tokens(store), Stash(store, ItemTechnicalNames.Wires), Stash(store, ItemTechnicalNames.Oil)));

        // The wires can always be bought again, so the set can too.
        Assert.Equal(200, BuyFor(store, 50, Set).StatusCode);
    }

    [Fact]
    public void Only_what_is_sold_can_be_bought()
    {
        InventoryStore store = Create(tokens: 1000);

        Refused("product_not_sold", store, 7);
        Refused("product_not_sold", store);
        Assert.Equal("product_not_sold", Assert.IsType<ErrorResponse>(store.BuyProducts(new PurchaseProductsRequest(null), s_now).Body).Error);
        Assert.Equal("product_not_sold", Assert.IsType<ErrorResponse>(store.BuyProducts(new PurchaseProductsRequest([Emote]), DateTimeOffset.UnixEpoch).Body).Error);
        Assert.Equal(1000, Tokens(store));
    }

    [Fact]
    public void A_pack_is_paid_in_its_own_currency_and_can_be_bought_again()
    {
        InventoryStore store = Create(tokens: 0);
        store.Import(store.Inventory with { Wallet = [Item(SyntheticHost.PassCurrencies[0], 100)] }, store.Inventory.Revision);

        Assert.Equal(200, Buy(store, Pack).StatusCode);
        Assert.Equal(200, Buy(store, Pack).StatusCode);

        Assert.Equal((20, 14), (Tokens(store), store.Inventory.Wallet.Where(item => item.Type == SyntheticHost.PassCurrencies[0]).Sum(item => item.Quantity)));
        Assert.Equal("insufficient_funds", Assert.IsType<ErrorResponse>(Buy(store, Pack).Body).Error);
    }

    [Fact]
    public void Nothing_is_bought_while_a_raid_is_reserved()
    {
        InventoryStore store = Create(tokens: 1000);
        _ = store.Reserve(Guid.NewGuid().ToString("D"));

        ServiceReply reply = Buy(store, Emote);

        Assert.Equal((409, "inventory_reserved_for_raid"), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
    }

    [Fact]
    public void A_bought_pass_gives_the_premium_rewards_of_the_levels_reached_and_then_of_the_next()
    {
        InventoryStore store = Create(tokens: 800);
        store.AddItem(SyntheticHost.PassCurrencies[2], s_now, 100);
        Assert.Equal((BattlePassTiers.Free, 1), State(store.ClaimRewardPass(s_now)));

        BattlePassState told = Assert.IsType<StoreReconcileResponse>(Buy(store, Premium).Body).BattlePassStates![0];

        Assert.Equal((BattlePassTiers.Premium, 2), (told.OwnedTier, told.ClaimedEntries.Count));
        Assert.Equal((BattlePassTiers.Premium, 2), State(store.ClaimRewardPass(s_now)));
        Assert.Equal((0, 1), (Stash(store, ItemTechnicalNames.Wires), Stash(store, ItemTechnicalNames.Oil)));
        Refused("product_already_owned", store, Premium);

        // The pass ends with this level, and its premium reward still comes.
        store.AddItem(SyntheticHost.PassCurrencies[2], s_now, 100);
        Assert.Equal((BattlePassTiers.Premium, 4), State(store.ClaimRewardPass(s_now)));
        Assert.Equal((5, 1), (Stash(store, ItemTechnicalNames.Wires), Stash(store, ItemTechnicalNames.Oil)));
    }

    [Fact]
    public void A_pass_bought_after_its_last_level_gives_all_its_premium_rewards()
    {
        InventoryStore store = Create(tokens: 800);
        store.AddItem(SyntheticHost.PassCurrencies[2], s_now, 200);
        Assert.Equal((BattlePassTiers.Free, 2), State(store.ClaimRewardPass(s_now)));

        Assert.Equal(200, Buy(store, Premium).StatusCode);

        Assert.Equal((BattlePassTiers.Premium, 4), State(store.FillRewardPass(s_now)));
        Assert.Equal((5, 1), (Stash(store, ItemTechnicalNames.Wires), Stash(store, ItemTechnicalNames.Oil)));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(4_000_000_000, false)]
    public void The_premium_of_a_pass_that_is_not_open_is_not_sold(long passEnds, bool passes)
    {
        InventoryStore store = Create(tokens: 800, passEnds, passes);

        Refused("product_not_sold", store, Premium);

        Assert.Equal(800, Tokens(store));
    }

    [Fact]
    public void The_premium_of_a_pass_is_sold_and_gives_its_rewards_while_its_event_is_on()
    {
        // The pass's own dates are over: only the event opens it.
        InventoryStore store = Create(tokens: 1000, passEnds: 1, live: true);
        LiveEvent live = store.Catalog.Events.All[0];
        Refused("product_not_sold", store, Premium);

        store.Catalog.Events.Switch(live, LiveEventStates.On);
        Assert.Equal(200, Buy(store, Premium).StatusCode);
        Assert.Equal(500, Tokens(store));
        store.AddItem(SyntheticHost.PassCurrencies[2], s_now, 100);

        store.Catalog.Events.Switch(live, LiveEventStates.Off);
        Assert.Empty(store.ClaimRewardPass(s_now).BattlePassStates);
        Assert.Equal(0, Stash(store, ItemTechnicalNames.Oil));
        Refused("product_not_sold", store, Premium);

        store.Catalog.Events.Switch(live, LiveEventStates.On);
        Assert.Equal((BattlePassTiers.Premium, 2), State(store.ClaimRewardPass(s_now)));
        Assert.Equal((BattlePassTiers.Premium, 2), State(store.ClaimRewardPass(s_now)));
        Assert.Equal(1, Stash(store, ItemTechnicalNames.Oil));
        Refused("product_already_owned", store, Premium);
    }

    [Fact]
    public void The_client_gets_the_products_and_a_titled_section_as_a_row_of_tiles()
    {
        StoreResponse response = Assert.IsType<StoreResponse>(Create(tokens: 0).Catalog.StoreBook.Response);

        StoreProductDescription set = response.Products.Products.Single(product => product.ProductId == Set);
        Assert.Equal([Emote, Wires], set.ChildProductIds);
        Assert.Equal([EmoteId, SyntheticHost.Asset(ItemTechnicalNames.Wires), SyntheticHost.Asset(ItemTechnicalNames.Oil)], set.Reward.RewardedItems!.Select(item => item.GameAssetId));
        StoreSection section = Assert.Single(Assert.Single(response.Views.Views).Sections);
        Assert.Equal("l0c4l1z3d_store_1_title", section.Title);
        Assert.Equal([0, 1, 2, 3, 4], section.Layout.Tiles.Select(tile => tile.Column));
        Assert.Equal([Emote, Wires, Set, Premium, Pack], section.Entries.Select(entry => entry.ProductId));
    }

    [RealDataFact]
    public async Task The_menu_shows_the_store_and_buys_from_it()
    {
        await using HostHarness host = new();
        await host.InitializeAsync();
        string bearer = await host.SignIn();

        JsonElement store = await HostHarness.Json(await host.Post(ProgressionPaths.GameDataStore, new { platform = "STEAM" }, bearer));
        JsonElement product = store.GetProperty("products").GetProperty("products")[0];
        Assert.Equal("embarkProduct", product.GetProperty("discriminator").GetString());
        Assert.Equal(4, store.GetProperty("store-views").GetProperty("views").GetArrayLength());

        HttpResponseMessage refused = await host.Post(ProgressionPaths.PurchaseProducts,
            new { productIds = new[] { product.GetProperty("productId").GetInt64() }, purchaseCheck = new { costItems = Array.Empty<object>() } }, bearer);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("insufficient_funds", (await HostHarness.Json(refused)).GetProperty("error").GetString());
    }

    [RealDataFact]
    public void Every_shipped_product_can_be_bought()
    {
        InventoryStore store = Reload(TestCatalog.Real);
        StoreContent sold = store.Catalog.Store;
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] }, Wallet = [Item(sold.Currency, 500_000)] }, store.Inventory.Revision);

        // What is in a bundle comes with it.
        HashSet<long> bundled = [.. sold.Products.SelectMany(product => product.Bundle ?? [])];
        ServiceReply reply = Buy(store, [.. sold.Products.Select(product => product.ProductId).Where(product => !bundled.Contains(product))]);

        Assert.True(reply.StatusCode == 200, (reply.Body as ErrorResponse)?.Error);
        HashSet<long> owned = [.. store.Inventory.Unlocks, .. store.Inventory.Cosmetics!.Owned];
        Assert.All(sold.Products.SelectMany(sold.Gives).SelectMany(item => item.All).Select(item => item.Item)
            .Where(asset => store.Catalog.IsUnlock(asset) || store.Catalog.CosmeticReward(asset) is not null), asset => Assert.Contains(asset, owned));

        // Everything is owned once.
        Assert.All(sold.Products, product => Refused("product_already_owned", store, product.ProductId));
        _ = Reload(store.Catalog).Snapshot;
    }

    [RealDataFact]
    public void Every_premium_reward_of_Frozen_Trail_comes_once_it_is_bought()
    {
        InventoryStore store = Reload(TestCatalog.Real);
        RewardPass pass = store.Catalog.RewardPasses.Passes[0];
        store.Import(store.Inventory with { Wallet = [Item(store.Catalog.Store.Currency, 2000)] }, store.Inventory.Revision);
        Assert.Equal(200, Buy(store, store.Catalog.Store.Products.Single(product => product.Currency is null && store.Catalog.Store.Gives(product).Any(item => item.Item == pass.PremiumItem)).ProductId).StatusCode);
        for (int round = 0; round < 70; round++)
        {
            store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);
            store.AddItem(store.Catalog.RewardPasses.PointsFrom, s_now, 150);
            _ = store.ClaimRewardPass(s_now);
        }

        Assert.Equal(pass.Entries.Select(entry => entry.EntryId).Order(), store.RewardPasses(s_now).BattlePassStates[0].ClaimedEntries.Order());
    }

    private static (string Tier, int Claimed) State(BattlePassReconcileResponse response) => (response.BattlePassStates[0].OwnedTier, response.BattlePassStates[0].ClaimedEntries.Count);

    private static ServiceReply Buy(InventoryStore store, params IReadOnlyList<long> products) => store.BuyProducts(new PurchaseProductsRequest(products), s_now);

    // Buys one product for the price the client showed.
    private static ServiceReply BuyFor(InventoryStore store, long shown, long product) =>
        store.BuyProducts(new PurchaseProductsRequest([product], new PurchaseCheck([new ItemAssetAmount(SyntheticHost.Asset(Currency), shown)])), s_now);

    private static void Refused(string error, InventoryStore store, params IReadOnlyList<long> products) =>
        Assert.Equal(error, Assert.IsType<ErrorResponse>(Buy(store, products).Body).Error);

    private static void RefusedFor(string error, InventoryStore store, long shown, long product) =>
        Assert.Equal(error, Assert.IsType<ErrorResponse>(BuyFor(store, shown, product).Body).Error);

    private static long Tokens(InventoryStore store) => store.Inventory.Wallet.Where(item => item.Type == Currency).Sum(item => item.Quantity);

    private static long Stash(InventoryStore store, string type) => store.Inventory.Stash.Items.Where(item => item.Type == type).Sum(item => item.Quantity);

    private static OwnedItem Item(string type, long quantity) =>
        new(Guid.NewGuid().ToString("D"), type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    private InventoryStore Create(long tokens, long passEnds = 4_000_000_000, bool passes = true, bool live = false)
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        RewardItem wires = new(SyntheticHost.Asset(ItemTechnicalNames.Wires), 5);
        RewardItem oil = new(SyntheticHost.Asset(ItemTechnicalNames.Oil));
        RewardItem tokensBack = new(SyntheticHost.Asset(Currency));
        TestStore.Write(directory, Currency, new StoreProduct(Emote, "Emote", 400, [new RewardItem(EmoteId)]), new StoreProduct(Wires, "Wires", 100, [wires]),
            new StoreProduct(Set, "Set", 450, [oil], [Emote, Wires]), new StoreProduct(Premium, "Premium", 500, [new RewardItem(PremiumItem)]),
            new StoreProduct(Pack, "Pack", 43, [new RewardItem(SyntheticHost.Asset(Currency), 10)], Currency: SyntheticHost.PassCurrencies[0]));
        RewardPass pass = TestRewardPasses.Pass(Pass, SyntheticHost.PassCurrencies[0], tokensBack, tokensBack);
        TestRewardPasses.Write(directory, SyntheticHost.PassCurrencies[2], [pass.FreeItem, PremiumItem], [pass with
        {
            EndAt = passEnds,
            PremiumItem = PremiumItem,
            Pages = [.. pass.Pages, new RewardPassPage(Pass + 3, [new RewardPassEntry(1, 1, 0, [oil], Premium: true), new RewardPassEntry(2, 2, 0, [wires], Premium: true)])],
        }]);
        if (live)
        {
            TestEvents.Write(directory, new LiveEvent("Party", LiveEventStates.Dates, [Pass], []));
        }

        string file = Path.Combine(directory, AresContent.RewardPassesFile);
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"enabled\":true", passes ? "\"enabled\":true" : "\"enabled\":false", StringComparison.Ordinal));
        InventoryStore store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] }, Wallet = tokens == 0 ? [] : [Item(Currency, tokens)] }, store.Inventory.Revision);
        return store;
    }

    private InventoryStore Reload(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
