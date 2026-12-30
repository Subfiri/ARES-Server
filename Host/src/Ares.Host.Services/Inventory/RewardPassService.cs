using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>One unlockable tier of a reward pass track.</summary>
public sealed record RewardPassTier(
    int Tier,
    long RequiredXp,
    IReadOnlyList<ItemAssetAmount> FreeRewards,
    IReadOnlyList<ItemAssetAmount> PremiumRewards);

/// <summary>Definition of a seasonal reward pass (battle pass) track.</summary>
public sealed record RewardPassDefinition(
    string PassId,
    string Name,
    long StartUnixSeconds,
    long EndUnixSeconds,
    IReadOnlyList<RewardPassTier> Tiers);

/// <summary>A player's state within a single reward pass.</summary>
public sealed record PlayerRewardPassProgress(
    string PassId,
    long Experience,
    bool IsPremium,
    IReadOnlySet<int> ClaimedFreeTiers,
    IReadOnlySet<int> ClaimedPremiumTiers)
{
    /// <summary>Creates a fresh progress record at 0 XP with no claimed tiers.</summary>
    public static PlayerRewardPassProgress Empty(string passId, bool isPremium = false) =>
        new(passId, 0, isPremium, new HashSet<int>(), new HashSet<int>());
}

/// <summary>Outcome of auto-claiming eligible rewards on a reward pass.</summary>
public sealed record RewardPassClaimResult(
    PlayerRewardPassProgress Progress,
    IReadOnlyList<int> NewlyClaimedFreeTiers,
    IReadOnlyList<int> NewlyClaimedPremiumTiers,
    IReadOnlyList<ItemAssetAmount> Rewards);

/// <summary>
/// Server-side reward pass progression and idempotent auto-claim logic.
/// Keeps wire reconciliation compatible with <see cref="BattlePassReconcileResponse"/>.
/// </summary>
public static class RewardPassService
{
    /// <summary>Validates that a reward pass definition has valid bounds and ordered tiers.</summary>
    public static void Validate(RewardPassDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (string.IsNullOrWhiteSpace(definition.PassId))
        {
            throw new ArgumentException("PassId cannot be blank.", nameof(definition));
        }

        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            throw new ArgumentException("Name cannot be blank.", nameof(definition));
        }

        if (definition.EndUnixSeconds <= definition.StartUnixSeconds)
        {
            throw new ArgumentException("EndUnixSeconds must be after StartUnixSeconds.", nameof(definition));
        }

        int previousTier = 0;
        long previousXp = -1;
        foreach (RewardPassTier tier in definition.Tiers)
        {
            if (tier.Tier <= previousTier)
            {
                throw new ArgumentException("Tiers must be positive and strictly ascending.", nameof(definition));
            }

            if (tier.RequiredXp < 0 || tier.RequiredXp < previousXp)
            {
                throw new ArgumentException("RequiredXp must be non-negative and non-decreasing.", nameof(definition));
            }

            previousTier = tier.Tier;
            previousXp = tier.RequiredXp;
        }
    }

    /// <summary>Returns whether <paramref name="definition"/> is active at <paramref name="nowUnixSeconds"/>.</summary>
    public static bool IsActive(RewardPassDefinition definition, long nowUnixSeconds)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return nowUnixSeconds >= definition.StartUnixSeconds && nowUnixSeconds < definition.EndUnixSeconds;
    }

    /// <summary>Returns the highest tier unlocked by <paramref name="experience"/>, or 0 if below tier 1.</summary>
    public static int CurrentTier(RewardPassDefinition definition, long experience)
    {
        Validate(definition);
        int reached = 0;
        foreach (RewardPassTier tier in definition.Tiers)
        {
            if (experience >= tier.RequiredXp)
            {
                reached = tier.Tier;
            }
            else
            {
                break;
            }
        }

        return reached;
    }

    /// <summary>Adds XP while the pass is active, capped at the final tier's required XP.</summary>
    public static PlayerRewardPassProgress AddExperience(
        RewardPassDefinition definition,
        PlayerRewardPassProgress progress,
        long amount,
        long nowUnixSeconds)
    {
        Validate(definition);
        ArgumentNullException.ThrowIfNull(progress);
        if (!string.Equals(definition.PassId, progress.PassId, StringComparison.Ordinal))
        {
            throw new ArgumentException("Progress PassId does not match definition.", nameof(progress));
        }

        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "XP delta cannot be negative.");
        }

        if (!IsActive(definition, nowUnixSeconds) || definition.Tiers.Count == 0 || amount == 0)
        {
            return progress;
        }

        long maxXp = definition.Tiers[^1].RequiredXp;
        if (progress.Experience >= maxXp)
        {
            return progress;
        }

        long remaining = maxXp - progress.Experience;
        long nextXp = amount >= remaining ? maxXp : progress.Experience + amount;
        return progress with { Experience = nextXp };
    }

    /// <summary>Idempotently claims all unlocked free (and premium if owned) tier rewards.</summary>
    public static RewardPassClaimResult AutoClaim(RewardPassDefinition definition, PlayerRewardPassProgress progress)
    {
        Validate(definition);
        ArgumentNullException.ThrowIfNull(progress);
        if (!string.Equals(definition.PassId, progress.PassId, StringComparison.Ordinal))
        {
            throw new ArgumentException("Progress PassId does not match definition.", nameof(progress));
        }

        HashSet<int> claimedFree = [.. progress.ClaimedFreeTiers];
        HashSet<int> claimedPremium = [.. progress.ClaimedPremiumTiers];
        List<int> newFree = [];
        List<int> newPremium = [];
        Dictionary<long, long> rewardTotals = [];

        foreach (RewardPassTier tier in definition.Tiers)
        {
            if (progress.Experience < tier.RequiredXp)
            {
                break;
            }

            if (claimedFree.Add(tier.Tier))
            {
                newFree.Add(tier.Tier);
                AddRewards(rewardTotals, tier.FreeRewards);
            }

            if (progress.IsPremium && claimedPremium.Add(tier.Tier))
            {
                newPremium.Add(tier.Tier);
                AddRewards(rewardTotals, tier.PremiumRewards);
            }
        }

        IReadOnlyList<ItemAssetAmount> aggregated = [.. rewardTotals
            .OrderBy(pair => pair.Key)
            .Select(pair => new ItemAssetAmount(pair.Key, pair.Value))];

        PlayerRewardPassProgress updated = progress with
        {
            ClaimedFreeTiers = claimedFree,
            ClaimedPremiumTiers = claimedPremium,
        };

        return new RewardPassClaimResult(updated, newFree, newPremium, aggregated);
    }

    /// <summary>Builds a wire-compatible <see cref="BattlePassReconcileResponse"/>.</summary>
    public static BattlePassReconcileResponse BuildReconcileResponse(IReadOnlyList<UnknownBattlePassState>? states = null) =>
        new(Changeset.Empty, states ?? []);

    private static void AddRewards(Dictionary<long, long> totals, IReadOnlyList<ItemAssetAmount> rewards)
    {
        foreach (ItemAssetAmount reward in rewards)
        {
            if (reward.Amount <= 0)
            {
                continue;
            }

            long current = totals.GetValueOrDefault(reward.GameAssetId);
            totals[reward.GameAssetId] = reward.Amount > long.MaxValue - current ? long.MaxValue : current + reward.Amount;
        }
    }
}
