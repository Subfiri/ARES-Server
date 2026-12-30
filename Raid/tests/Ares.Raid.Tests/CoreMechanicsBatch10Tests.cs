using System.Runtime.CompilerServices;
using Ares.Common.Game.Players;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for downed bleedout, healing-over-time, and damage-cooldown clock guards (no game data required).</summary>
public sealed class CoreMechanicsBatch10Tests
{
    private static PlayerVitals SyntheticVitals() => new(
        new PlayerBaseVitals(100, 100),
        new PlayerDamageRules(Lethal: true, HealthFloor: 0, DamageMultiplier: 1, HeadTop: 0.2, LegsBottom: 0.3),
        (RaidInventory)RuntimeHelpers.GetUninitializedObject(typeof(RaidInventory)));

    private static GameplayEffectDefinition BleedEffect(string name) => new(
        name,
        GameplayEffectDurationPolicy.Infinite,
        Duration: null,
        Period: 1.0,
        ExecutePeriodicOnApplication: false,
        GameplayPeriodInhibitionPolicy.NeverReset,
        Modifiers: [],
        AssetTags: [],
        GrantedTags: [],
        OngoingRequiredTags: [],
        OngoingIgnoredTags: [],
        RemovesEffectsWithTags: []);

    [Fact]
    public void PlayerDownedState_rejects_non_finite_timestamps_without_corrupting_time()
    {
        GameplayEffectDefinition bleed = BleedEffect("GE_Bleed");
        PlayerDownedDefinition data = new("BP_Player", 5.0, false, bleed, bleed, bleed, bleed, [], [], [], [], []);
        PlayerDownedState state = new(data, PlayerDownedSettings.Default, downedAt: 10.0, dbnoHealth: 100.0);

        Assert.Throws<ArgumentOutOfRangeException>(() => state.Advance(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Advance(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.TakeDamage(10, double.NaN));

        // State clock remains intact and advances normally afterwards.
        Assert.Empty(state.Advance(10.5));
        Assert.False(state.IsDead);
    }

    [Fact]
    public void HealingRules_restore_and_steps_due_by_guard_non_finite_and_negative_inputs()
    {
        Assert.Equal(50.0, HealingRules.Restore(50.0, double.NaN, 100.0));
        Assert.Equal(50.0, HealingRules.Restore(50.0, double.PositiveInfinity, 100.0));
        Assert.Equal(50.0, HealingRules.Restore(50.0, -10.0, 100.0));
        Assert.Equal(75.0, HealingRules.Restore(50.0, 25.0, 100.0));

        Assert.Equal(0, HealingRules.StepsDueBy(double.NaN, 0.0, 1.0, 5));
        Assert.Equal(0, HealingRules.StepsDueBy(double.PositiveInfinity, 0.0, 1.0, 5));
        Assert.Equal(0, HealingRules.StepsDueBy(2.0, 0.0, 1.0, 0));
        Assert.Equal(0, HealingRules.StepsDueBy(2.0, 0.0, 1.0, -3));
        Assert.Equal(3, HealingRules.StepsDueBy(2.0, 0.0, 1.0, 5));
    }

    [Fact]
    public void DamageCooldown_restart_rejects_negative_or_nan_duration()
    {
        DamageCooldown cooldown = new(SyntheticVitals(), seconds: 2.0);

        Assert.Throws<ArgumentOutOfRangeException>(() => cooldown.Restart(-1.0));
        Assert.Throws<ArgumentOutOfRangeException>(() => cooldown.Restart(double.NaN));

        cooldown.Restart(3.0);
        Assert.False(cooldown.IsReady(2.0));
        Assert.True(cooldown.IsReady(3.0));
    }
}
