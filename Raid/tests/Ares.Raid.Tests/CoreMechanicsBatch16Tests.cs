using System.Runtime.CompilerServices;
using Ares.Common.Game.Players;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for revive, stamina, and slide-steering guards (no game data required).</summary>
public sealed class CoreMechanicsBatch16Tests
{
    private static PlayerVitals SyntheticDownedVitals()
    {
        GameplayEffectDefinition bleed = new(
            "GE_Bleed",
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
        PlayerDownedDefinition downed = new("BP_Player", 5.0, false, bleed, bleed, bleed, bleed, [], [], [], [], []);
        PlayerVitals vitals = new(
            new PlayerBaseVitals(100, 100),
            new PlayerDamageRules(Lethal: true, HealthFloor: 0, DamageMultiplier: 1, HeadTop: 0.2, LegsBottom: 0.3),
            (RaidInventory)RuntimeHelpers.GetUninitializedObject(typeof(RaidInventory)),
            downed: downed,
            clock: () => 10.0);
        Assert.True(vitals.Down());
        return vitals;
    }

    [Fact]
    public void PlayerVitals_revive_rejects_non_finite_duration_and_health()
    {
        PlayerVitals vitals = SyntheticDownedVitals();

        Assert.False(vitals.StartRevive(reviver: 2, duration: double.NaN));
        Assert.False(vitals.StartRevive(reviver: 2, duration: double.PositiveInfinity));
        Assert.False(vitals.StartRevive(reviver: 2, duration: 0));
        Assert.Null(vitals.Reviving);

        Assert.False(vitals.DefibRevive(double.NaN));
        Assert.False(vitals.DefibRevive(double.PositiveInfinity));
        Assert.False(vitals.DefibRevive(0));
        Assert.Equal(PlayerStateStatus.Dbno, vitals.Status);

        Assert.True(vitals.StartRevive(reviver: 2, duration: 3.0));
        Assert.NotNull(vitals.Reviving);
        Assert.Equal(13.0, vitals.Reviving.CompletesAt);
    }

    [Fact]
    public void StaminaSimulation_guards_non_finite_vault_height_given_and_flow_multiplier()
    {
        Assert.Equal(0, StaminaSimulation.VaultCost(double.NaN));

        StaminaProfile profile = StaminaProfile.Default;
        StaminaState start = StaminaState.Full(profile);

        StaminaState afterNaNGiven = StaminaSimulation.Step(
            start,
            new StaminaInput(CharacterStance.Stand, LocoMode.Still, Given: float.NaN, FlowCostMultiplier: double.NaN),
            profile);
        Assert.True(float.IsFinite(afterNaNGiven.Stamina));
        Assert.Equal(profile.Maximum, afterNaNGiven.Stamina);

        StaminaState afterBadFlow = StaminaSimulation.Step(
            start,
            new StaminaInput(
                CharacterStance.Stand,
                LocoMode.Running,
                Drain: StaminaDrainSource.GroundSprint,
                Costs: new StaminaCosts(DodgeRoll: 10),
                FlowCostMultiplier: -5),
            profile);
        Assert.True(float.IsFinite(afterBadFlow.Stamina));
        Assert.Equal(1.0, afterBadFlow.Drain?.CostMultiplier);
    }

    [Fact]
    public void SlideSteering_guards_invalid_maximum_speed_and_non_finite_inputs()
    {
        Vector3D normal = new(0.5, 0.5, 0.707);

        Assert.Equal(default, SlideSteering.SlopeNudge(speed: 100, normal, maximumSpeed: 0, alignment: 0.2, slopeDegrees: -10));
        Assert.Equal(default, SlideSteering.SlopeNudge(speed: 100, normal, maximumSpeed: double.NaN, alignment: 0.2, slopeDegrees: -10));
        Assert.Equal(default, SlideSteering.SlopeNudge(speed: double.NaN, normal, maximumSpeed: 500, alignment: 0.2, slopeDegrees: -10));
        Assert.Equal(default, SlideSteering.SlopeNudge(speed: 100, normal, maximumSpeed: 500, alignment: double.NaN, slopeDegrees: -10));

        double steepness = SlideSteering.SlopeSteepness(double.NaN, minimumInput: 0.25);
        Assert.True(double.IsFinite(steepness));
        Assert.Equal(0, steepness);

        Vector3D input = new(1, 0, 0);
        Assert.Equal(input, SlideSteering.Brake(input, new Vector3D(0, 1, 0), double.NaN));
    }
}
