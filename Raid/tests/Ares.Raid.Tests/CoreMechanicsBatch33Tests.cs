using System.Numerics;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for ship-wind, body-motion, and snap-hook throw guards (no game data required).</summary>
public sealed class CoreMechanicsBatch33Tests
{
    [Fact]
    public void ShipWind_At_guards_non_finite_inputs_and_empty_or_zero_cycle()
    {
        FrigatePose pose = new("Cell", "Ship", default, Yaw: 0);
        FrigateWind emptyCycle = new("W1", default, Yaw: 0, new Vector3D(100, 100, 100), Speed: 200, StartsAfterSeconds: 0, Cycle: [], Falloff: []);
        FrigateWind zeroCycle = new("W2", default, Yaw: 0, new Vector3D(100, 100, 100), Speed: 200, StartsAfterSeconds: 0, Cycle: [new FloatCurveKey(0, 1, CurveInterpolation.Linear, 0, 0)], Falloff: []);
        ShipWind wind = new([emptyCycle, zeroCycle], pose);

        Assert.Equal(default, wind.At(default, time: 1, world: null));
        Assert.Equal(default, wind.At(default, time: double.NaN, world: null));
        Assert.Equal(default, wind.At(new Vector3D(double.PositiveInfinity, 0, 0), time: 1, world: null));
    }

    [Fact]
    public void BodyMotion_guards_non_finite_heights_and_velocity_in_touching_and_supported()
    {
        GroundContact ground = new(Supported: true, Walkable: true, Height: 0, Vector3.UnitZ) { Highest = 0 };
        BodyState nanPos = new(new Vector3D(0, 0, double.NaN), default, ground) { Airborne = true };
        BodyState infPos = new(new Vector3D(0, 0, double.NegativeInfinity), default, ground) { Airborne = true };
        BodyState nanVel = new(default, new Vector3D(0, 0, double.NaN), ground) { Airborne = true };

        Assert.False(nanPos.Touching);
        Assert.False(infPos.Touching);
        Assert.False(nanVel.Touching);
        Assert.False(BodyMotion.Supported(nanPos));

        BodyState groundedNanHighest = new(default, default, ground with { Highest = double.NaN }) { Airborne = false };
        Assert.False(BodyMotion.Supported(groundedNanHighest));
    }

    [Fact]
    public void SnapHookThrow_guards_non_finite_time_units_and_recharge_power()
    {
        Assert.Equal(0, SnapHookThrow.TimeUnits(double.NaN));
        Assert.Equal(0, SnapHookThrow.TimeUnits(double.PositiveInfinity));
        Assert.Equal(int.MaxValue, SnapHookThrow.TimeUnits(1e20));
        Assert.Equal(int.MinValue, SnapHookThrow.TimeUnits(-1e20));

        Assert.Equal(0, SnapHookThrow.RechargePower(double.NaN, seconds: 0.1));
        Assert.Equal(0.5, SnapHookThrow.RechargePower(0.5, seconds: double.NaN));
        Assert.Equal(0.5, SnapHookThrow.RechargePower(0.5, seconds: -1));
        Assert.True(SnapHookThrow.RechargePower(0.5, seconds: 0.1) > 0.5);
    }
}
