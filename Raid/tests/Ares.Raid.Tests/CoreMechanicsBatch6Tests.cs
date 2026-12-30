using Ares.Raid.World.Pings;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.Tests;

/// <summary>Unit tests for core-mechanic guards in pings, stamina-over-time effects, and damage stamina boost (no game data required).</summary>
public sealed class CoreMechanicsBatch6Tests
{
    [Fact]
    public void WorldPings_refill_allowance_clamps_and_ignores_backward_clock()
    {
        Assert.Equal(5.0, WorldPings.RefillAllowance(2.0, at: 10.0, now: 12.0, maxAtOnce: 5.0, perSecond: 3.0), precision: 6);
        Assert.Equal(3.5, WorldPings.RefillAllowance(2.0, at: 10.0, now: 10.5, maxAtOnce: 5.0, perSecond: 3.0), precision: 6);
        Assert.Equal(2.0, WorldPings.RefillAllowance(2.0, at: 10.0, now: 8.0, maxAtOnce: 5.0, perSecond: 3.0), precision: 6);
        Assert.Equal(0.0, WorldPings.RefillAllowance(-1.0, at: 10.0, now: 10.0, maxAtOnce: 5.0, perSecond: 3.0), precision: 6);
    }

    [Fact]
    public void WorldPings_refill_allowance_sanitizes_non_finite_inputs()
    {
        Assert.Equal(5.0, WorldPings.RefillAllowance(double.NaN, at: 10.0, now: 11.0, maxAtOnce: 5.0, perSecond: 3.0), precision: 6);
        Assert.Equal(5.0, WorldPings.RefillAllowance(double.PositiveInfinity, at: 10.0, now: 11.0, maxAtOnce: 5.0, perSecond: 3.0), precision: 6);
        Assert.Equal(2.0, WorldPings.RefillAllowance(2.0, at: 10.0, now: double.NaN, maxAtOnce: 5.0, perSecond: 3.0), precision: 6);
        Assert.Equal(2.0, WorldPings.RefillAllowance(2.0, at: double.NaN, now: 11.0, maxAtOnce: 5.0, perSecond: 3.0), precision: 6);
    }

    [Fact]
    public void StaminaOverTimeRun_clamps_executions_to_zero_when_duration_shorter_than_period()
    {
        GameplayEffectDefinition effect = new(
            "GE_StaminaTest",
            GameplayEffectDurationPolicy.HasDuration,
            Duration: 0.5,
            Period: 1.0,
            ExecutePeriodicOnApplication: false,
            GameplayPeriodInhibitionPolicy.NeverReset,
            Modifiers: [],
            AssetTags: [],
            GrantedTags: [],
            OngoingRequiredTags: [],
            OngoingIgnoredTags: [],
            RemovesEffectsWithTags: []);

        StaminaOverTimeRun run = new(1, null!, effect, startFrame: 0, startedAt: 0);

        Assert.Equal(0, run.Executions);
        Assert.Equal(0, run.ExecutionsDueBy(1.0));
    }

    [Fact]
    public void StaminaOverTimeRun_counts_exact_periodic_executions()
    {
        GameplayEffectDefinition deferred = new(
            "GE_StaminaDeferred",
            GameplayEffectDurationPolicy.HasDuration,
            Duration: 3.0,
            Period: 1.0,
            ExecutePeriodicOnApplication: false,
            GameplayPeriodInhibitionPolicy.NeverReset,
            Modifiers: [],
            AssetTags: [],
            GrantedTags: [],
            OngoingRequiredTags: [],
            OngoingIgnoredTags: [],
            RemovesEffectsWithTags: []);
        GameplayEffectDefinition immediate = deferred with { ExecutePeriodicOnApplication = true };

        StaminaOverTimeRun deferredRun = new(1, null!, deferred, startFrame: 0, startedAt: 0);
        StaminaOverTimeRun immediateRun = new(2, null!, immediate, startFrame: 0, startedAt: 0);

        Assert.Equal(3, deferredRun.Executions);
        Assert.Equal(4, immediateRun.Executions);
    }

    [Fact]
    public void DamageStaminaBoost_rejects_null_vitals()
    {
        Assert.Throws<ArgumentNullException>(() => new DamageStaminaBoost(null!, 10));
    }
}
