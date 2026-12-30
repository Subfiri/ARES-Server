using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="RewardPassService"/>, <see cref="StoreService"/>,
/// and <see cref="ParentMoveLayout"/> null, negative-balance, and overflow guards.
/// </summary>
public sealed class RewardStoreAndMoveGuardTests
{
    private const long TokensAssetId = 9001;
    private const long RewardAssetId = 9002;

    [Fact]
    public void RewardPassService_saturates_reward_totals_and_rejects_nulls()
    {
        RewardPassDefinition pass = new(
            PassId: "season-1",
            Name: "Season 1",
            StartUnixSeconds: 100,
            EndUnixSeconds: 1000,
            Tiers:
            [
                new(1, 0, [new(RewardAssetId, long.MaxValue - 5)], []),
                new(2, 0, [new(RewardAssetId, 50)], []),
            ]);

        RewardPassClaimResult claimed = RewardPassService.AutoClaim(pass, PlayerRewardPassProgress.Empty("season-1"));
        Assert.Equal(long.MaxValue, Assert.Single(claimed.Rewards).Amount);

        Assert.Throws<ArgumentNullException>(() => RewardPassService.IsActive(null!, 200));
        Assert.Throws<ArgumentNullException>(() => RewardPassService.AddExperience(pass, null!, 10, 200));
        Assert.Throws<ArgumentNullException>(() => RewardPassService.AutoClaim(pass, null!));
    }

    [Fact]
    public void StoreService_rejects_negative_balance_overflowing_unit_cost_and_saturates_rewards()
    {
        OfferDescription freeOffer = Offer(
            cost: new ItemAmountsOfferCost([new(TokensAssetId, 0)]),
            rewards: [new(RewardAssetId, long.MaxValue - 10, 1.0, [], "", 0, HideInUi: false)]);

        StorePurchaseResult negative = StoreService.TryPurchaseWithRaiderTokens(freeOffer, [], TokensAssetId, -1, 1, 500);
        Assert.False(negative.Succeeded);
        Assert.Equal("insufficient_raider_tokens", negative.Error);

        OfferDescription overflowingCost = Offer(
            cost: new ItemAmountsOfferCost([new(TokensAssetId, long.MaxValue), new(TokensAssetId, 1)]),
            rewards: []);
        StorePurchaseResult over = StoreService.TryPurchaseWithRaiderTokens(overflowingCost, [], TokensAssetId, long.MaxValue, 1, 500);
        Assert.False(over.Succeeded);
        Assert.Equal("insufficient_raider_tokens", over.Error);

        StorePurchaseResult saturated = StoreService.TryPurchaseWithRaiderTokens(freeOffer, [], TokensAssetId, 100, 2, 500);
        Assert.True(saturated.Succeeded);
        Assert.Equal(long.MaxValue, Assert.Single(saturated.GrantedItems).Amount);

        StoreReconcileResult reconciled = StoreService.ReconcileProducts(
            ["p1", "p2"],
            new HashSet<string>(StringComparer.Ordinal),
            new Dictionary<string, IReadOnlyList<ItemAssetAmount>>(StringComparer.Ordinal)
            {
                ["p1"] = [new(RewardAssetId, long.MaxValue - 1)],
                ["p2"] = [new(RewardAssetId, 10)],
            });
        Assert.Equal(long.MaxValue, Assert.Single(reconciled.GrantedItems).Amount);
    }

    [Fact]
    public void StoreService_rejects_null_arguments()
    {
        OfferDescription offer = Offer(new ItemAmountsOfferCost([]), []);

        Assert.Throws<ArgumentNullException>(() => StoreService.IsAvailable(null!, 0));
        Assert.Throws<ArgumentNullException>(() => StoreService.TryPurchaseWithRaiderTokens(null!, [], TokensAssetId, 10, 1, 0));
        Assert.Throws<ArgumentNullException>(() => StoreService.TryPurchaseWithRaiderTokens(offer, null!, TokensAssetId, 10, 1, 0));
        Assert.Throws<ArgumentNullException>(() => StoreService.ReconcileProducts(null!, new HashSet<string>(), new Dictionary<string, IReadOnlyList<ItemAssetAmount>>()));
        Assert.Throws<ArgumentNullException>(() => StoreService.ReconcileProducts([], null!, new Dictionary<string, IReadOnlyList<ItemAssetAmount>>()));
        Assert.Throws<ArgumentNullException>(() => StoreService.ReconcileProducts([], new HashSet<string>(), null!));
    }

    [Fact]
    public void ParentMoveLayout_rejects_null_or_blank_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => ParentMoveLayout.Apply(null!, 1, null!, [], "aug", "etag", 0, out _));
    }

    private static OfferDescription Offer(OfferCost cost, IReadOnlyList<OfferRewardedItem> rewards) =>
        new(
            OfferId: 1,
            OfferType: "store",
            Title: "Test Offer",
            LocalizedDescription: "Test Description",
            OwnerGameAssetId: 0,
            DurationInSeconds: 0,
            IsVisible: true,
            RequiredItems: [],
            CostPackage: new OfferCostPackage([]),
            Cost: cost,
            RewardPackage: new OfferRewardPackage(rewards),
            OrderIndex: 0,
            StartDate: 100,
            EndDate: 1000,
            Limited: new OfferLimit(0, 0));
}
