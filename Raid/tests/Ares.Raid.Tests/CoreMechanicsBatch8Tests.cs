using System.Runtime.CompilerServices;
using Ares.Common.Game.Players;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for status-effect clock and state guards (no game data required).</summary>
public sealed class CoreMechanicsBatch8Tests
{
    private static PlayerVitals SyntheticVitals() => new(
        new PlayerBaseVitals(100, 100),
        new PlayerDamageRules(Lethal: true, HealthFloor: 0, DamageMultiplier: 1, HeadTop: 0.2, LegsBottom: 0.3),
        (RaidInventory)RuntimeHelpers.GetUninitializedObject(typeof(RaidInventory)));

    [Fact]
    public void PlayerGas_ignores_non_finite_timestamps_without_corrupting_active_breath()
    {
        PlayerGas gas = new(SyntheticVitals());

        gas.Breathe(double.NaN);
        Assert.Null(gas.SinceAt(10));
        Assert.Equal(0f, gas.Take(10));

        gas.Breathe(10);
        Assert.Equal(10, gas.SinceAt(10.5));
        Assert.Null(gas.SinceAt(double.NaN));
        Assert.Equal(0f, gas.Take(double.NaN));
        Assert.Equal(0f, gas.Take(double.PositiveInfinity));
        Assert.Equal(10, gas.SinceAt(10.5));
    }

    [Fact]
    public void PlayerBurning_advance_ignores_non_finite_timestamps_and_keeps_active_burns()
    {
        PlayerBurning burning = new(SyntheticVitals());
        GameplayEffectDefinition def = new(
            "GE_BurnTest",
            GameplayEffectDurationPolicy.HasDuration,
            Duration: 5.0,
            Period: 1.0,
            ExecutePeriodicOnApplication: false,
            GameplayPeriodInhibitionPolicy.NeverReset,
            Modifiers: [],
            AssetTags: [],
            GrantedTags: [],
            OngoingRequiredTags: [],
            OngoingIgnoredTags: [],
            RemovesEffectsWithTags: []);
        BurningEffect effect = new(def, Damage: 5);
        BurnSource source = new("Fire", new PlayerHitSource(0, null, null, default, default, default, default));

        Assert.True(burning.Apply(effect, source, now: 10));

        int hits = 0;
        burning.Advance(double.NaN, (_, _) => hits++);
        burning.Advance(double.PositiveInfinity, (_, _) => hits++);

        Assert.Equal(0, hits);
        Assert.True(burning.IsBurning);
    }

    [Fact]
    public void PlayerElectrification_phase_at_returns_none_for_non_finite_or_backward_timestamps()
    {
        PlayerElectrification elec = new(SyntheticVitals());

        Assert.True(elec.Electrify(now: 10));
        Assert.Equal(ElectrifiedPhase.Stunned, elec.PhaseAt(10));
        Assert.Equal(ElectrifiedPhase.None, elec.PhaseAt(9.9));
        Assert.Equal(ElectrifiedPhase.None, elec.PhaseAt(double.NaN));
        Assert.Equal(ElectrifiedPhase.None, elec.PhaseAt(double.NegativeInfinity));
        Assert.Equal(ElectrifiedPhase.None, elec.PhaseAt(double.PositiveInfinity));
    }
}
