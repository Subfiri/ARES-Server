using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

public sealed class MeleeAndBashEdgeTests
{
    private static MeleeAttackDefinition MakeAttack(
        string tag,
        double speedScale = 1.0,
        double staminaCost = 10.0,
        double windUpSeconds = 0.2,
        double damageSeconds = 0.15,
        double recoverySeconds = 0.25,
        bool canCombo = false,
        double minimumDelaySeconds = 0.3,
        double maximumDelaySeconds = 0.8) =>
        new(
            tag,
            tag,
            Damage: 25,
            DamageRadius: 40,
            StaminaCost: staminaCost,
            WindUpSeconds: windUpSeconds,
            DamageSeconds: damageSeconds,
            RecoverySeconds: recoverySeconds,
            CanCombo: canCombo,
            MinimumDelaySeconds: minimumDelaySeconds,
            MaximumDelaySeconds: maximumDelaySeconds,
            SpeedScale: speedScale,
            MinimumPitch: -45,
            MaximumPitch: 45,
            SwingPositions: []);

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SafeSpeedScale_FallsBackToDefault_WhenNonPositiveOrNonFinite(double invalidScale)
    {
        double result = MeleeSwing.SafeSpeedScale(invalidScale);
        Assert.Equal(MeleeAttackDefaults.SpeedScale, result);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-2.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void NextFrom_UsesDefaultSpeedScale_WhenSpeedScaleInvalid(double invalidScale)
    {
        MeleeAttackDefinition valid = MakeAttack("swing", speedScale: MeleeAttackDefaults.SpeedScale);
        MeleeAttackDefinition invalid = MakeAttack("swing", speedScale: invalidScale);

        double expected = MeleeSwing.NextFrom(valid);
        double actual = MeleeSwing.NextFrom(invalid);

        Assert.True(double.IsFinite(actual));
        Assert.Equal(expected, actual, precision: 6);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Advance_TransitionsOutOfWindUp_WhenSpeedScaleInvalid(double invalidScale)
    {
        MeleeAttackDefinition attack = MakeAttack("swing", speedScale: invalidScale, windUpSeconds: 0.2);

        MeleeAttackPhase phase = MeleeSwing.Advance(MeleeAttackPhase.WindUp, elapsed: 0.2, attack);

        Assert.Equal(MeleeAttackPhase.Damage, phase);
    }

    [Theory]
    [InlineData(-15.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void MeleeSwing_Step_ClampsInvalidStaminaCostToZero(double invalidStamina)
    {
        string firstTag = GameNames.MeleeAttackTags.Select(secondary: false, exhausted: false, chained: false);
        MeleeAttackDefinition first = MakeAttack(firstTag, staminaCost: invalidStamina, canCombo: true, minimumDelaySeconds: 0.1, maximumDelaySeconds: 0.5);
        MeleeAttackDefinition[] attacks = [first];

        MeleeSwing swing = MeleeSwing.Resting.Step(new MeleeInput(Time: 0, PrimaryPressed: true, SecondaryPressed: false), attacks);
        Assert.Equal(MeleeAttackPhase.WindUp, swing.Phase);

        long nextTime = (long)Math.Ceiling(0.15 * PawnBlackboard.TimePerTick / PawnBlackboard.TickSeconds);
        MeleeSwing chained = swing.Step(new MeleeInput(Time: nextTime, PrimaryPressed: true, SecondaryPressed: false), attacks);

        Assert.Equal(0.0, chained.StaminaCost);
    }

    [Fact]
    public void MeleeSwing_PutAwayPreservesBufferedAttack_WhileInterruptClearsBoth()
    {
        string firstTag = GameNames.MeleeAttackTags.Select(secondary: false, exhausted: false, chained: false);
        MeleeAttackDefinition[] attacks = [MakeAttack(firstTag, windUpSeconds: 0.1, damageSeconds: 0.2, recoverySeconds: 0.2)];

        MeleeSwing swinging = MeleeSwing.Resting.Step(new MeleeInput(Time: 0, PrimaryPressed: true, SecondaryPressed: false), attacks);
        long duringDamage = (long)Math.Ceiling(0.15 * PawnBlackboard.TimePerTick / PawnBlackboard.TickSeconds);
        MeleeSwing buffered = swinging.Step(new MeleeInput(Time: duringDamage, PrimaryPressed: true, SecondaryPressed: false), attacks);

        Assert.True(buffered.PrimaryBuffered);

        MeleeSwing putAway = buffered.PutAway();
        Assert.Equal(MeleeAttackPhase.Idle, putAway.Phase);
        Assert.Equal(0, putAway.StartedAt);
        Assert.Equal(0.0, putAway.StaminaCost);
        Assert.True(putAway.PrimaryBuffered);

        MeleeSwing interrupted = buffered.Interrupt();
        Assert.Equal(MeleeAttackPhase.Idle, interrupted.Phase);
        Assert.Equal(0, interrupted.StartedAt);
        Assert.Equal(0.0, interrupted.StaminaCost);
        Assert.False(interrupted.PrimaryBuffered);
        Assert.False(interrupted.SecondaryBuffered);
    }

    [Theory]
    [InlineData(-10.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void WeaponBash_Step_ClampsInvalidStaminaCostToZero(double invalidStamina)
    {
        MeleeAttackDefinition attack = MakeAttack("bash", staminaCost: invalidStamina, speedScale: 0.0);

        WeaponBash bash = WeaponBash.Resting.Step(
            new BashInput(Time: 0, Pressed: true, Blocked: false, Aim: new Vector3D(1, 0, 0)),
            attack);

        Assert.Equal(MeleeAttackPhase.WindUp, bash.Phase);
        Assert.Equal(0.0, bash.StaminaCost);
    }

    [Fact]
    public void WeaponBash_LandPreventsDuplicateHits()
    {
        MeleeAttackDefinition attack = MakeAttack("bash", windUpSeconds: 0.1, damageSeconds: 0.2, recoverySeconds: 0.2);
        Vector3D aim = new(1, 0, 0);

        WeaponBash windUp = WeaponBash.Resting.Step(new BashInput(Time: 0, Pressed: true, Blocked: false, Aim: aim), attack);
        long damageTime = (long)Math.Ceiling(0.12 * PawnBlackboard.TimePerTick / PawnBlackboard.TickSeconds);
        WeaponBash damage = windUp.Step(new BashInput(Time: damageTime, Pressed: false, Blocked: false, Aim: aim), attack);

        Assert.Equal(MeleeAttackPhase.Damage, damage.Phase);
        Assert.NotNull(damage.Stroke(attack));

        WeaponBash landed = damage.Land(damageTime);
        Assert.Null(landed.Stroke(attack));
    }
}
