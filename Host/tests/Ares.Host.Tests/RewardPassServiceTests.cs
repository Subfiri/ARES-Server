using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class RewardPassServiceTests
{
    private const long T0 = 1_700_000_000;
    private const long Coin = 100;
    private const long Token = 941631263;

    private static RewardPassDefinition SamplePass() => new(
        PassId: "season-1",
        Name: "Season 1",
        StartUnixSeconds: T0,
        EndUnixSeconds: T0 + 10_000,
        Tiers:
        [
            new RewardPassTier(1, 100, [new ItemAssetAmount(Coin, 50)], [new ItemAssetAmount(Token, 10)]),
            new RewardPassTier(2, 250, [new ItemAssetAmount(Coin, 100)], [new ItemAssetAmount(Token, 25)]),
            new RewardPassTier(3, 500, [], [new ItemAssetAmount(Token, 50)]),
        ]);

    [Fact]
    public void AddExperience_respects_active_window_and_caps_at_final_tier()
    {
        RewardPassDefinition pass = SamplePass();
        PlayerRewardPassProgress start = PlayerRewardPassProgress.Empty(pass.PassId);

        // Before start and after end: XP does not advance.
        Assert.Equal(0, RewardPassService.AddExperience(pass, start, 150, T0 - 1).Experience);
        Assert.Equal(0, RewardPassService.AddExperience(pass, start, 150, pass.EndUnixSeconds).Experience);

        PlayerRewardPassProgress mid = RewardPassService.AddExperience(pass, start, 260, T0 + 100);
        Assert.Equal(260, mid.Experience);
        Assert.Equal(2, RewardPassService.CurrentTier(pass, mid.Experience));

        PlayerRewardPassProgress capped = RewardPassService.AddExperience(pass, mid, 1000, T0 + 200);
        Assert.Equal(500, capped.Experience);
        Assert.Equal(3, RewardPassService.CurrentTier(pass, capped.Experience));
        Assert.Throws<ArgumentOutOfRangeException>(() => RewardPassService.AddExperience(pass, capped, -1, T0 + 200));
    }

    [Fact]
    public void AutoClaim_grants_free_and_premium_rewards_idempotently()
    {
        RewardPassDefinition pass = SamplePass();
        PlayerRewardPassProgress freeProgress = PlayerRewardPassProgress.Empty(pass.PassId, isPremium: false) with { Experience = 300 };

        RewardPassClaimResult freeClaim = RewardPassService.AutoClaim(pass, freeProgress);
        Assert.Equal([1, 2], freeClaim.NewlyClaimedFreeTiers);
        Assert.Empty(freeClaim.NewlyClaimedPremiumTiers);
        Assert.Equal([new ItemAssetAmount(Coin, 150)], freeClaim.Rewards);

        // Re-running auto-claim produces no duplicate grants.
        RewardPassClaimResult secondFree = RewardPassService.AutoClaim(pass, freeClaim.Progress);
        Assert.Empty(secondFree.NewlyClaimedFreeTiers);
        Assert.Empty(secondFree.Rewards);

        // Upgrading to premium unlocks only the unclaimed premium rewards for reached tiers.
        RewardPassClaimResult premiumClaim = RewardPassService.AutoClaim(pass, secondFree.Progress with { IsPremium = true });
        Assert.Empty(premiumClaim.NewlyClaimedFreeTiers);
        Assert.Equal([1, 2], premiumClaim.NewlyClaimedPremiumTiers);
        Assert.Equal([new ItemAssetAmount(Token, 35)], premiumClaim.Rewards);

        BattlePassReconcileResponse wire = RewardPassService.BuildReconcileResponse();
        Assert.Empty(wire.BattlePassStates);
    }

    [Fact]
    public void Validate_rejects_invalid_windows_and_unordered_tiers()
    {
        RewardPassDefinition badWindow = SamplePass() with { EndUnixSeconds = T0 };
        Assert.Throws<ArgumentException>(() => RewardPassService.Validate(badWindow));

        RewardPassDefinition badOrder = SamplePass() with
        {
            Tiers =
            [
                new RewardPassTier(2, 200, [], []),
                new RewardPassTier(1, 300, [], []),
            ],
        };
        Assert.Throws<ArgumentException>(() => RewardPassService.Validate(badOrder));

        RewardPassDefinition badXp = SamplePass() with
        {
            Tiers =
            [
                new RewardPassTier(1, 200, [], []),
                new RewardPassTier(2, 100, [], []),
            ],
        };
        Assert.Throws<ArgumentException>(() => RewardPassService.Validate(badXp));
    }
}
