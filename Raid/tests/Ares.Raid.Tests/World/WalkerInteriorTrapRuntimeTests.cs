using Ares.Raid.World.Actors;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Runtime wiring tests for the verified <c>LI_Walker_01_Int_04</c> trap and lift CDO defaults.</summary>
public sealed class WalkerInteriorTrapRuntimeTests
{
    [Fact]
    public void Evaluates_laser_hit_damage_and_burn_effect_without_guessing()
    {
        (double singleDamage, WalkerStatusEffectDefaults effect) = WalkerInteriorTrapRuntime.EvaluateLaserHit();
        Assert.Equal(5.0, singleDamage);
        Assert.Equal("/Game/Pioneer/Core/Gameplay/StatusEffects/GE_Burning", effect.PackagePath);
        Assert.Equal(1.5, effect.DurationSeconds);
        Assert.Equal(0.1, effect.PeriodSeconds);
        Assert.Equal(1.125, effect.ModifierMagnitude);

        (double multiDamage, _) = WalkerInteriorTrapRuntime.EvaluateLaserHit(3);
        Assert.Equal(15.0, multiDamage);
        Assert.Throws<ArgumentOutOfRangeException>(() => WalkerInteriorTrapRuntime.EvaluateLaserHit(-1));
    }

    [Fact]
    public void Samples_laser_curves_linear_and_cubic_by_blueprint()
    {
        string laser01 = WalkerInteriorClasses.Lasers[0];
        string laser02 = WalkerInteriorClasses.Lasers[1];

        Assert.Equal("cubic", WalkerInteriorClasses.LaserCurvesByBlueprint[laser01].Interpolation);
        Assert.Equal("linear", WalkerInteriorClasses.LaserCurvesByBlueprint[laser02].Interpolation);

        Assert.Equal(0.0, WalkerInteriorTrapRuntime.SampleLaserCurve(laser01, 0.0), precision: 6);
        Assert.Equal(580.0, WalkerInteriorTrapRuntime.SampleLaserCurve(laser01, 3.0), precision: 6);
        Assert.Equal(0.0, WalkerInteriorTrapRuntime.SampleLaserCurve(laser01, 8.0), precision: 6);

        Assert.Equal(180.0, WalkerInteriorTrapRuntime.SampleLaserCurve(laser02, 12.5), precision: 6);
        Assert.Equal(14.4, WalkerInteriorTrapRuntime.SampleLaserCurve(laser02, 26.0, loop: true), precision: 6);

        Assert.Throws<ArgumentException>(() => WalkerInteriorTrapRuntime.SampleLaserCurve("/Game/Unknown", 0.0));
    }

    [Fact]
    public void Samples_compactor_killbox_offsets_and_keeps_pause_time_null()
    {
        WalkerCompactorSample before = WalkerInteriorTrapRuntime.SampleCompactor(2.9);
        Assert.False(before.CompactorKillboxActive);
        Assert.False(before.MachineryKillboxActive);
        Assert.Null(before.PauseTimeSeconds);

        WalkerCompactorSample compactorActive = WalkerInteriorTrapRuntime.SampleCompactor(3.0);
        Assert.True(compactorActive.CompactorKillboxActive);
        Assert.False(compactorActive.MachineryKillboxActive);
        Assert.Null(compactorActive.PauseTimeSeconds);

        WalkerCompactorSample bothActive = WalkerInteriorTrapRuntime.SampleCompactor(5.5);
        Assert.True(bothActive.CompactorKillboxActive);
        Assert.True(bothActive.MachineryKillboxActive);
        Assert.Null(bothActive.PauseTimeSeconds);

        WalkerCompactorSample end = WalkerInteriorTrapRuntime.SampleCompactor(30.0);
        Assert.Equal(945.0, end.TravelDistanceCm, precision: 6);
    }

    [Fact]
    public void Samples_electrofield_rotation_and_keeps_native_spin_fields_null()
    {
        WalkerElectrofieldSample fast = WalkerInteriorTrapRuntime.SampleElectrofield(0.5, curveIndex: 0);
        Assert.Equal(90.0, fast.AngleDegrees, precision: 6);
        Assert.Equal(2.0, fast.StunEffect.DurationSeconds);
        Assert.Null(fast.StunEffect.ModifierMagnitude);
        Assert.Equal(0.5, fast.BurnEffect.ModifierMagnitude);
        Assert.Null(fast.SpinStart);
        Assert.Null(fast.SpinWindDownStart);
        Assert.Null(fast.SpinSymmetryFoldCount);

        WalkerElectrofieldSample wrapped = WalkerInteriorTrapRuntime.SampleElectrofield(2.5, curveIndex: 0);
        Assert.Equal(90.0, wrapped.AngleDegrees, precision: 6);

        WalkerElectrofieldSample slowEnd = WalkerInteriorTrapRuntime.SampleElectrofield(12.0, curveIndex: 1);
        Assert.Equal(0.0, slowEnd.AngleDegrees, precision: 6);
        Assert.Throws<ArgumentOutOfRangeException>(() => WalkerInteriorTrapRuntime.SampleElectrofield(0.0, curveIndex: 2));
    }

    [Fact]
    public void Samples_piston_lift_curve_clamped()
    {
        Assert.Equal(0.0, WalkerInteriorTrapRuntime.SamplePistonLiftCm(-1.0), precision: 6);
        Assert.Equal(-1800.0, WalkerInteriorTrapRuntime.SamplePistonLiftCm(8.0), precision: 6);
        Assert.Equal(-1800.0, WalkerInteriorTrapRuntime.SamplePistonLiftCm(12.0), precision: 6);
    }
}
