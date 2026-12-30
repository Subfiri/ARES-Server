using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for ship-wind, ram-movement, and root-motion guards (no game data required).</summary>
public sealed class CoreMechanicsBatch27Tests
{
    [Fact]
    public void ShipWindMovement_guards_non_finite_wind_and_step_duration()
    {
        GroundMovementParameters ground = GroundMovementParameters.Unarmed;
        Vector3D velocity = new(120, -40, 10);
        Vector3D animated = new(80, 0, 0);
        Vector3D nanWind = new(double.NaN, 50, 0);
        Vector3D infWind = new(double.PositiveInfinity, 0, 0);

        Assert.Equal(ground, ShipWindMovement.Grip(ground, nanWind));
        Assert.Equal(ground, ShipWindMovement.Grip(ground, infWind));

        Assert.Equal(velocity, ShipWindMovement.Push(velocity, nanWind, 0.05, ground, default, FlatGroundMovement.Level));
        Assert.Equal(velocity, ShipWindMovement.Push(velocity, new Vector3D(300, 0, 0), 0, ground, default, FlatGroundMovement.Level));
        Assert.Equal(velocity, ShipWindMovement.Push(velocity, new Vector3D(300, 0, 0), double.NaN, ground, default, FlatGroundMovement.Level));

        Assert.Equal(velocity, ShipWindMovement.InAir(velocity, nanWind, 0.05));
        Assert.Equal(velocity, ShipWindMovement.InAir(velocity, new Vector3D(300, 0, 0), -0.05));

        Assert.Equal(animated, ShipWindMovement.Animated(animated, velocity, infWind, airborne: false, seconds: 0.05));
        Assert.Equal(animated, ShipWindMovement.Animated(animated, velocity, new Vector3D(300, 0, 0), airborne: true, seconds: 0));
    }

    [Fact]
    public void RamMovement_guards_non_finite_velocity_in_fast_enough_and_begin()
    {
        RootMotionClip clip = new("TestClip", SampleRate: 30, Length: 0.5, [new HeavyLandingRootPoint(0, 0), new HeavyLandingRootPoint(0, 10)]);
        RamSequence sequence = new(Distance: 100, AuthoredDistance: 100, ReactionBlendSeconds: 0.1, Clip: clip, Reactions: [clip]);

        Assert.False(RamMovement.FastEnough(new Vector3D(double.NaN, 0, 0)));
        Assert.False(RamMovement.FastEnough(new Vector3D(double.PositiveInfinity, 0, 0)));

        Assert.Throws<ArgumentOutOfRangeException>(() => RamMovement.Begin(sequence, new Vector3D(double.NaN, 0, 0), frame: 1, stamina: 100, bursting: false));
        Assert.Throws<ArgumentOutOfRangeException>(() => RamMovement.Begin(sequence, new Vector3D(double.PositiveInfinity, 0, 0), frame: 1, stamina: 100, bursting: false));
        Assert.Throws<ArgumentOutOfRangeException>(() => RamMovement.Begin(sequence, default, frame: 1, stamina: 100, bursting: false));

        RamState started = RamMovement.Begin(sequence, new Vector3D(0, 400, 0), frame: 7, stamina: 100, bursting: false);
        Assert.Equal(0, started.Heading.X, precision: 6);
        Assert.Equal(1, started.Heading.Y, precision: 6);
    }

    [Fact]
    public void RootMotion_guards_non_finite_clip_parameters_and_heading()
    {
        RootMotionClip nanLength = new("NaNLength", SampleRate: 30, Length: double.NaN, []);
        RootMotionClip infLength = new("InfLength", SampleRate: 30, Length: double.PositiveInfinity, []);
        RootMotionClip badRate = new("BadRate", SampleRate: double.NaN, Length: 1, []);
        RootMotionClip valid = new("Valid", SampleRate: 30, Length: 1, [new HeavyLandingRootPoint(0, 0), new HeavyLandingRootPoint(0, 10)]);

        Assert.Equal(1, RootMotion.LastStep(nanLength));
        Assert.Equal(1, RootMotion.LastStep(infLength));
        Assert.Equal(1, RootMotion.LastStep(badRate));
        Assert.Equal(30, RootMotion.LastStep(valid, most: double.NaN));

        Assert.Equal(default, RootMotion.Velocity(valid, heading: double.NaN, step: 1, seconds: 0.05));
        Assert.Equal(default, RootMotion.Velocity(valid, heading: double.PositiveInfinity, step: 1, seconds: 0.05));
    }
}
