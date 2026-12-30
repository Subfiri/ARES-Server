using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>Reset cadence for a recurring challenge objective.</summary>
public enum ChallengeCadence
{
    Daily,
    Weekly,
    Seasonal,
}

/// <summary>Definition of a daily, weekly, or seasonal challenge.</summary>
public sealed record ChallengeDefinition(
    string ChallengeId,
    ChallengeCadence Cadence,
    long TargetAmount,
    IReadOnlyList<ItemAssetAmount> Rewards);

/// <summary>A player's progress within a single challenge period.</summary>
public sealed record ChallengeProgress(
    string ChallengeId,
    long PeriodStartUnixSeconds,
    long CurrentAmount,
    bool IsClaimed);

/// <summary>Outcome of attempting to claim rewards for a completed challenge.</summary>
public sealed record ChallengeClaimResult(
    bool Succeeded,
    string? Error,
    ChallengeProgress Progress,
    IReadOnlyList<ItemAssetAmount> Rewards);

/// <summary>
/// Tracks daily, weekly, and seasonal challenge progress with deterministic period resets,
/// monotonic capped accumulation, and idempotent reward claiming.
/// </summary>
public static class ChallengeTracker
{
    /// <summary>Seconds in one UTC day.</summary>
    public const long DaySeconds = 86_400;

    /// <summary>Seconds in one UTC week.</summary>
    public const long WeekSeconds = DaySeconds * 7;

    /// <summary>Computes the UTC period start timestamp for <paramref name="cadence"/>.</summary>
    public static long PeriodStart(ChallengeCadence cadence, long nowUnixSeconds, long seasonStartUnixSeconds = 0) => cadence switch
    {
        ChallengeCadence.Daily => FloorDivide(nowUnixSeconds, DaySeconds) * DaySeconds,
        ChallengeCadence.Weekly => FloorDivide(nowUnixSeconds, WeekSeconds) * WeekSeconds,
        ChallengeCadence.Seasonal => seasonStartUnixSeconds,
        _ => throw new ArgumentOutOfRangeException(nameof(cadence)),
    };

    /// <summary>Returns progress reset to zero when the stored record belongs to an earlier period.</summary>
    public static ChallengeProgress NormalizePeriod(
        ChallengeDefinition definition,
        ChallengeProgress? progress,
        long nowUnixSeconds,
        long seasonStartUnixSeconds = 0)
    {
        Validate(definition);
        long currentPeriod = PeriodStart(definition.Cadence, nowUnixSeconds, seasonStartUnixSeconds);
        if (progress is null || progress.PeriodStartUnixSeconds != currentPeriod)
        {
            return new ChallengeProgress(definition.ChallengeId, currentPeriod, 0, false);
        }

        return progress;
    }

    /// <summary>Adds non-negative progress capped at <see cref="ChallengeDefinition.TargetAmount"/>.</summary>
    public static ChallengeProgress Advance(
        ChallengeDefinition definition,
        ChallengeProgress? progress,
        long delta,
        long nowUnixSeconds,
        long seasonStartUnixSeconds = 0)
    {
        if (delta < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "Progress delta cannot be negative.");
        }

        ChallengeProgress current = NormalizePeriod(definition, progress, nowUnixSeconds, seasonStartUnixSeconds);
        long remaining = Math.Max(0, definition.TargetAmount - current.CurrentAmount);
        long next = current.CurrentAmount + Math.Min(delta, remaining);
        return current with { CurrentAmount = next };
    }

    /// <summary>Claims rewards once a challenge reaches its target amount in the active period.</summary>
    public static ChallengeClaimResult Claim(
        ChallengeDefinition definition,
        ChallengeProgress? progress,
        long nowUnixSeconds,
        long seasonStartUnixSeconds = 0)
    {
        ChallengeProgress current = NormalizePeriod(definition, progress, nowUnixSeconds, seasonStartUnixSeconds);
        if (current.IsClaimed)
        {
            return new ChallengeClaimResult(false, "already_claimed", current, []);
        }

        if (current.CurrentAmount < definition.TargetAmount)
        {
            return new ChallengeClaimResult(false, "not_completed", current, []);
        }

        ChallengeProgress claimed = current with { IsClaimed = true };
        return new ChallengeClaimResult(true, null, claimed, definition.Rewards);
    }

    private static void Validate(ChallengeDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (string.IsNullOrWhiteSpace(definition.ChallengeId))
        {
            throw new ArgumentException("ChallengeId cannot be blank.", nameof(definition));
        }

        if (definition.TargetAmount <= 0)
        {
            throw new ArgumentException("TargetAmount must be positive.", nameof(definition));
        }
    }

    private static long FloorDivide(long value, long divisor) =>
        value >= 0 ? value / divisor : ((value - divisor + 1) / divisor);
}
