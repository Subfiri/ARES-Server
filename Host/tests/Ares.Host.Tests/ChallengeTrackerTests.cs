using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class ChallengeTrackerTests
{
    private const long Day0 = ChallengeTracker.DaySeconds * 20_000;
    private const long RewardAsset = 777;

    private static ChallengeDefinition DailyChallenge() => new(
        ChallengeId: "daily-extract-3",
        Cadence: ChallengeCadence.Daily,
        TargetAmount: 3,
        Rewards: [new ItemAssetAmount(RewardAsset, 100)]);

    [Fact]
    public void Advance_caps_at_target_and_claim_is_idempotent()
    {
        ChallengeDefinition def = DailyChallenge();

        ChallengeProgress p1 = ChallengeTracker.Advance(def, null, 2, Day0 + 10);
        Assert.Equal(2, p1.CurrentAmount);

        ChallengeClaimResult tooEarly = ChallengeTracker.Claim(def, p1, Day0 + 20);
        Assert.False(tooEarly.Succeeded);
        Assert.Equal("not_completed", tooEarly.Error);

        ChallengeProgress p2 = ChallengeTracker.Advance(def, p1, 5, Day0 + 30);
        Assert.Equal(3, p2.CurrentAmount);

        ChallengeClaimResult claimed = ChallengeTracker.Claim(def, p2, Day0 + 40);
        Assert.True(claimed.Succeeded);
        Assert.True(claimed.Progress.IsClaimed);
        Assert.Equal([new ItemAssetAmount(RewardAsset, 100)], claimed.Rewards);

        ChallengeClaimResult repeat = ChallengeTracker.Claim(def, claimed.Progress, Day0 + 50);
        Assert.False(repeat.Succeeded);
        Assert.Equal("already_claimed", repeat.Error);
    }

    [Fact]
    public void Period_rollover_resets_daily_and_weekly_progress_but_keeps_seasonal()
    {
        ChallengeDefinition daily = DailyChallenge();
        ChallengeProgress done = ChallengeTracker.Advance(daily, null, 3, Day0 + 100);
        ChallengeProgress nextDay = ChallengeTracker.NormalizePeriod(daily, done, Day0 + ChallengeTracker.DaySeconds);
        Assert.Equal(0, nextDay.CurrentAmount);
        Assert.False(nextDay.IsClaimed);

        ChallengeDefinition weekly = daily with { ChallengeId = "weekly-1", Cadence = ChallengeCadence.Weekly };
        ChallengeProgress w1 = ChallengeTracker.Advance(weekly, null, 2, Day0 + 100);
        Assert.Equal(2, ChallengeTracker.NormalizePeriod(weekly, w1, Day0 + ChallengeTracker.DaySeconds).CurrentAmount);
        Assert.Equal(0, ChallengeTracker.NormalizePeriod(weekly, w1, Day0 + ChallengeTracker.WeekSeconds).CurrentAmount);

        ChallengeDefinition seasonal = daily with { ChallengeId = "season-1", Cadence = ChallengeCadence.Seasonal };
        ChallengeProgress s1 = ChallengeTracker.Advance(seasonal, null, 2, Day0 + 100, seasonStartUnixSeconds: Day0);
        Assert.Equal(2, ChallengeTracker.NormalizePeriod(seasonal, s1, Day0 + ChallengeTracker.WeekSeconds * 10, seasonStartUnixSeconds: Day0).CurrentAmount);
    }
}
