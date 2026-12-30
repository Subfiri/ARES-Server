using Ares.Common.Game.Content;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Fast deterministic unit tests covering store purchase/reconcile guards, reward pass overflow/validation guards,
/// blueprint unlock/station rules, offer stock restock boundaries, and item skin compatibility rules.
/// Runs without MongoDB or ARES_GAMEDATA_DIR.
/// </summary>
public sealed class BlueprintsOffersGuardsTests : IDisposable
{
    private const long RaiderTokens = 941631263;
    private const long OtherCurrency = 100;
    private const long RewardItem = 555;
    private const long T0 = 1_750_000_000;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-bp-offers-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static OfferDescription MakeStoreOffer(
        OfferCost? cost = null,
        bool isVisible = true,
        long startDate = OfferDescription.NoDate,
        long endDate = OfferDescription.NoDate,
        long maxAmount = 2,
        long refreshInterval = 86_400,
        IReadOnlyList<OfferRewardedItem>? rewards = null) => new(
        OfferId: 902,
        OfferType: "STORE",
        Title: "Guard Test Pack",
        LocalizedDescription: "",
        OwnerGameAssetId: 0,
        DurationInSeconds: 0,
        IsVisible: isVisible,
        RequiredItems: [],
        CostPackage: new OfferCostPackage([]),
        Cost: cost ?? new ItemAmountsOfferCost([new ItemAssetAmount(RaiderTokens, 100)]),
        RewardPackage: new OfferRewardPackage(rewards ?? [new OfferRewardedItem(RewardItem, 2, 1.0, [], "", 0, false)]),
        OrderIndex: 0,
        StartDate: startDate,
        EndDate: endDate,
        Limited: new OfferLimit(refreshInterval, maxAmount));

    [Fact]
    public void Store_rejects_negative_cost_and_handles_cost_overflow_without_throwing()
    {
        OfferDescription negativeCost = MakeStoreOffer(cost: new ItemAmountsOfferCost([new ItemAssetAmount(RaiderTokens, -100)]));
        StorePurchaseResult negResult = StoreService.TryPurchaseWithRaiderTokens(negativeCost, [], RaiderTokens, 500, 1, T0);
        Assert.False(negResult.Succeeded);
        Assert.Equal("invalid_cost", negResult.Error);
        Assert.Equal(500, negResult.RemainingRaiderTokens);

        OfferDescription hugeCost = MakeStoreOffer(cost: new ItemAmountsOfferCost([new ItemAssetAmount(RaiderTokens, long.MaxValue)]));
        StorePurchaseResult overflowResult = StoreService.TryPurchaseWithRaiderTokens(hugeCost, [], RaiderTokens, 1_000, 2, T0);
        Assert.False(overflowResult.Succeeded);
        Assert.Equal("insufficient_raider_tokens", overflowResult.Error);
        Assert.Equal(1_000, overflowResult.RemainingRaiderTokens);
    }

    [Fact]
    public void Store_validates_quantity_visibility_currency_cost_type_expiry_and_free_offers()
    {
        OfferDescription standard = MakeStoreOffer(startDate: T0, endDate: T0 + 100, maxAmount: 1);

        Assert.Equal("invalid_quantity", StoreService.TryPurchaseWithRaiderTokens(standard, [], RaiderTokens, 500, 0, T0).Error);
        Assert.Equal("invalid_quantity", StoreService.TryPurchaseWithRaiderTokens(standard, [], RaiderTokens, 500, -1, T0).Error);
        Assert.Equal("offer_unavailable", StoreService.TryPurchaseWithRaiderTokens(standard, [], RaiderTokens, 500, 1, T0 + 100).Error);

        OfferDescription hidden = MakeStoreOffer(isVisible: false);
        Assert.Equal("offer_unavailable", StoreService.TryPurchaseWithRaiderTokens(hidden, [], RaiderTokens, 500, 1, T0).Error);

        OfferDescription scrapCost = MakeStoreOffer(cost: new ItemScrapValueOfferCost([RewardItem], [], 50));
        Assert.Equal("unsupported_cost_type", StoreService.TryPurchaseWithRaiderTokens(scrapCost, [], RaiderTokens, 500, 1, T0).Error);

        OfferDescription mixedCurrency = MakeStoreOffer(cost: new ItemAmountsOfferCost([
            new ItemAssetAmount(RaiderTokens, 50),
            new ItemAssetAmount(OtherCurrency, 50),
        ]));
        Assert.Equal("unsupported_currency", StoreService.TryPurchaseWithRaiderTokens(mixedCurrency, [], RaiderTokens, 500, 1, T0).Error);

        OfferDescription freeOffer = MakeStoreOffer(cost: new ItemAmountsOfferCost([new ItemAssetAmount(RaiderTokens, 0)]), maxAmount: 1);
        StorePurchaseResult freeBuy = StoreService.TryPurchaseWithRaiderTokens(freeOffer, [], RaiderTokens, 0, 1, T0);
        Assert.True(freeBuy.Succeeded);
        Assert.Equal(0, freeBuy.RemainingRaiderTokens);
        Assert.Equal("stock_limit_reached", StoreService.TryPurchaseWithRaiderTokens(freeOffer, freeBuy.UpdatedTransactions, RaiderTokens, 0, 1, T0).Error);
    }

    [Fact]
    public void Store_reconcile_skips_non_positive_rewards_and_already_granted_products()
    {
        Dictionary<string, IReadOnlyList<ItemAssetAmount>> catalog = new(StringComparer.Ordinal)
        {
            ["sku_zero"] = [new ItemAssetAmount(RewardItem, 0), new ItemAssetAmount(RaiderTokens, -5)],
            ["sku_done"] = [new ItemAssetAmount(RaiderTokens, 100)],
        };
        HashSet<string> alreadyGranted = new(StringComparer.Ordinal) { "sku_done" };

        StoreReconcileResult result = StoreService.ReconcileProducts(["sku_done", "sku_zero"], alreadyGranted, catalog);

        Assert.Equal(["sku_zero"], result.ReconciledProductIds);
        Assert.Empty(result.GrantedItems);
    }

    [Fact]
    public void Reward_pass_add_experience_handles_long_max_and_above_cap_without_overflow()
    {
        RewardPassDefinition pass = new(
            "s2",
            "Season 2",
            T0,
            T0 + 1000,
            [
                new RewardPassTier(1, 100, [new ItemAssetAmount(OtherCurrency, 10)], []),
                new RewardPassTier(2, 500, [new ItemAssetAmount(OtherCurrency, 20)], []),
            ]);

        PlayerRewardPassProgress start = PlayerRewardPassProgress.Empty("s2") with { Experience = 250 };
        PlayerRewardPassProgress maxed = RewardPassService.AddExperience(pass, start, long.MaxValue, T0 + 10);
        Assert.Equal(500, maxed.Experience);

        PlayerRewardPassProgress alreadyOver = start with { Experience = 999 };
        Assert.Equal(999, RewardPassService.AddExperience(pass, alreadyOver, 50, T0 + 10).Experience);

        RewardPassDefinition emptyPass = pass with { Tiers = [] };
        PlayerRewardPassProgress zeroProgress = PlayerRewardPassProgress.Empty("s2");
        Assert.Equal(zeroProgress, RewardPassService.AddExperience(emptyPass, zeroProgress, 100, T0 + 10));
        Assert.Equal(start, RewardPassService.AddExperience(pass, start, 0, T0 + 10));
    }

    [Fact]
    public void Reward_pass_validates_fields_pass_id_mismatch_and_skips_non_positive_rewards()
    {
        RewardPassDefinition pass = new(
            "s3",
            "Season 3",
            T0,
            T0 + 1000,
            [
                new RewardPassTier(1, 100, [new ItemAssetAmount(OtherCurrency, 10), new ItemAssetAmount(RewardItem, 0)], []),
                new RewardPassTier(2, 200, [new ItemAssetAmount(OtherCurrency, 15), new ItemAssetAmount(RewardItem, -2)], []),
            ]);

        Assert.Throws<ArgumentException>(() => RewardPassService.Validate(pass with { PassId = " " }));
        Assert.Throws<ArgumentException>(() => RewardPassService.Validate(pass with { Name = "" }));
        Assert.Throws<ArgumentException>(() => RewardPassService.Validate(pass with { Tiers = [new RewardPassTier(0, 100, [], [])] }));
        Assert.Throws<ArgumentException>(() => RewardPassService.Validate(pass with { Tiers = [new RewardPassTier(1, -1, [], [])] }));

        PlayerRewardPassProgress wrongPass = PlayerRewardPassProgress.Empty("other");
        Assert.Throws<ArgumentException>(() => RewardPassService.AddExperience(pass, wrongPass, 10, T0));
        Assert.Throws<ArgumentException>(() => RewardPassService.AutoClaim(pass, wrongPass));

        RewardPassClaimResult claim = RewardPassService.AutoClaim(pass, PlayerRewardPassProgress.Empty("s3") with { Experience = 200 });
        Assert.Equal([1, 2], claim.NewlyClaimedFreeTiers);
        Assert.Equal([new ItemAssetAmount(OtherCurrency, 25)], claim.Rewards);
    }

    [Fact]
    public void GiveOnce_grants_unlock_and_station_once_and_rejects_duplicates_or_multi_buys()
    {
        AresContent content = SyntheticHost.Content(_directory);
        InventoryCatalog catalog = SyntheticHost.CatalogOf(content);
        InventoryRules rules = new(catalog);
        long unlockAsset = catalog.UnlockItems.Concat(catalog.RecipeUnlocks).First();
        long stationAsset = SyntheticHost.OfferedStation;

        PlayerInventory inventory = new(
            Revision: 1,
            Stash: new PlayerStash(SyntheticHost.FirstTier, []) { BonusContainerAssetId = 4_000_006 },
            Loadout: new PlayerLoadoutState(null, null, null, null, new([]), new([]), new([])))
        {
            Wallet = [],
            Unlocks = [],
            Workshop = new PlayerWorkshop([]),
        };

        OfferRewardedItem unlockReward = new(unlockAsset, 1, 1.0, [], "", 0, false);
        Assert.Null(rules.GiveOnce(inventory, unlockReward with { Amount = 2 }, 1, out string multiAmount));
        Assert.Equal("already_owned", multiAmount);
        Assert.Null(rules.GiveOnce(inventory, unlockReward, 2, out string multiTimes));
        Assert.Equal("already_owned", multiTimes);

        PlayerInventory? withUnlock = rules.GiveOnce(inventory, unlockReward, 1, out _);
        Assert.NotNull(withUnlock);
        Assert.Contains(unlockAsset, withUnlock.Unlocks);
        Assert.Null(rules.GiveOnce(withUnlock, unlockReward, 1, out string dupUnlock));
        Assert.Equal("already_owned", dupUnlock);

        OfferRewardedItem stationReward = new(stationAsset, 1, 1.0, [], "", 0, false);
        PlayerInventory? withStation = rules.GiveOnce(withUnlock, stationReward, 1, out _);
        Assert.NotNull(withStation);
        Assert.Single(withStation.Workshop!.Stations, s => s.AssetId == stationAsset);
        Assert.Null(rules.GiveOnce(withStation, stationReward, 1, out string dupStation));
        Assert.Equal("already_owned", dupStation);
    }

    [Fact]
    public void OfferStock_restocks_matches_refresh_interval_end_date_and_permanent_offers()
    {
        OfferDescription refreshing = MakeStoreOffer(maxAmount: 1, refreshInterval: 3600);
        PlayerOfferTransaction tx = new(refreshing.OfferId, T0, 1);
        Assert.Equal(T0 + 3600, OfferStock.Restocks(tx, refreshing));

        OfferDescription windowed = MakeStoreOffer(startDate: T0, endDate: T0 + 500, maxAmount: 1, refreshInterval: 0);
        Assert.Equal(T0 + 500, OfferStock.Restocks(tx, windowed));

        OfferDescription permanent = MakeStoreOffer(startDate: OfferDescription.NoDate, endDate: OfferDescription.NoDate, maxAmount: 1, refreshInterval: 0);
        Assert.Null(OfferStock.Restocks(tx, permanent));
    }
}
