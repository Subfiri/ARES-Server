using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests;

/// <summary>Tests for <see cref="TeslaCoilTrap"/> target cap, cooldown, EMP stun, and battery depletion.</summary>
public sealed class TeslaCoilTrapTests
{
    private static readonly TeslaCoilTrapConfig s_defaultConfig = new(
        RangeCm: 500,
        MaxTargets: 2,
        CooldownSeconds: 3.0,
        StunDurationSeconds: 2.5,
        StunThrust: 0.25,
        InitialCharges: 2);

    [Fact]
    public void Caps_targets_nearest_first_and_applies_emp_stun()
    {
        TeslaCoilTrap coil = new(id: 1, new Vector3D(0, 0, 0), s_defaultConfig, placedAt: 10.0);
        TeslaCoilTarget[] candidates =
        [
            new(103, new Vector3D(400, 0, 0)),
            new(101, new Vector3D(100, 0, 0)),
            new(102, new Vector3D(250, 0, 0)),
            new(104, new Vector3D(600, 0, 0)), // Out of range.
        ];

        List<(int ArcIndex, double StunUntil, double StunThrust)> stunned = [];
        TeslaCoilDischarge? discharge = coil.TryDischarge(10.0, candidates, (idx, until, thrust) => stunned.Add((idx, until, thrust)));

        Assert.NotNull(discharge);
        Assert.Equal([101, 102], discharge.TargetArcIndices);
        Assert.Equal(12.5, discharge.StunUntil);
        Assert.Equal(0.25, discharge.StunThrust);
        Assert.Equal(1, discharge.RemainingCharges);
        Assert.Equal(TeslaCoilTrapPhase.Cooldown, coil.Phase);
        Assert.Equal([(101, 12.5, 0.25), (102, 12.5, 0.25)], stunned);
    }

    [Fact]
    public void Respects_cooldown_timer_before_firing_again()
    {
        TeslaCoilTrap coil = new(id: 2, new Vector3D(0, 0, 0), s_defaultConfig, placedAt: 0.0);
        TeslaCoilTarget[] candidates = [new(1, new Vector3D(100, 0, 0))];

        Assert.NotNull(coil.TryDischarge(1.0, candidates, static (_, _, _) => { }));
        Assert.Null(coil.TryDischarge(3.9, candidates, static (_, _, _) => { }));
        Assert.Equal(TeslaCoilTrapPhase.Cooldown, coil.Phase);

        TeslaCoilDischarge? second = coil.TryDischarge(4.0, candidates, static (_, _, _) => { });
        Assert.NotNull(second);
        Assert.Equal(0, second.RemainingCharges);
        Assert.Equal(TeslaCoilTrapPhase.Depleted, coil.Phase);
    }

    [Fact]
    public void Stops_firing_once_charges_hit_zero()
    {
        TeslaCoilTrap coil = new(id: 3, new Vector3D(0, 0, 0), s_defaultConfig with { InitialCharges = 1 }, placedAt: 0.0);
        TeslaCoilTarget[] candidates = [new(7, new Vector3D(50, 0, 0))];

        int stunCalls = 0;
        Assert.NotNull(coil.TryDischarge(0.0, candidates, (_, _, _) => stunCalls++));
        Assert.Equal(0, coil.RemainingCharges);
        Assert.Equal(TeslaCoilTrapPhase.Depleted, coil.Phase);

        // Even long after cooldown expires, a depleted coil must never fire again.
        Assert.Null(coil.TryDischarge(100.0, candidates, (_, _, _) => stunCalls++));
        Assert.Equal(1, stunCalls);
    }

    [Fact]
    public void Does_not_spend_charge_when_no_targets_are_in_range()
    {
        TeslaCoilTrap coil = new(id: 4, new Vector3D(0, 0, 0), s_defaultConfig, placedAt: 0.0);
        TeslaCoilTarget[] farTargets = [new(9, new Vector3D(900, 0, 0))];

        Assert.Null(coil.TryDischarge(0.0, farTargets, static (_, _, _) => { }));
        Assert.Equal(s_defaultConfig.InitialCharges, coil.RemainingCharges);
        Assert.Equal(TeslaCoilTrapPhase.Armed, coil.Phase);
    }

    [Fact]
    public void Zero_initial_charges_starts_depleted()
    {
        TeslaCoilTrap coil = new(id: 5, new Vector3D(0, 0, 0), s_defaultConfig with { InitialCharges = 0 }, placedAt: 0.0);
        TeslaCoilTarget[] candidates = [new(1, new Vector3D(10, 0, 0))];

        Assert.Equal(TeslaCoilTrapPhase.Depleted, coil.Phase);
        Assert.Null(coil.TryDischarge(0.0, candidates, static (_, _, _) => { }));
    }
}
