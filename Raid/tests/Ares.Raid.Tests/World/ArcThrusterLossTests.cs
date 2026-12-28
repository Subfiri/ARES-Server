using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.Tests.World;

public sealed class ArcThrusterLossTests
{
    private const double Step = 1.0 / 30;
    private const string FrontLeft = "Thruster_L_01";
    private const string FrontRight = "Thruster_R_01";
    private const string RearLeft = "Thruster_L_02";
    private const string RearRight = "Thruster_R_02";

    // Ten metres over a flat floor whose top is at height 0.
    private static readonly Vector3D s_start = new(0, 0, 1000);
    private static readonly CollisionWorld s_floor = Floor();

    // The thrusters left working after the rear left one breaks.
    private static readonly int[] s_working = [0, 1, 3];

    // The Wasp with thruster names, limits and broken-thruster behaviour.
    private static ArcMovementProfile Wasp
    {
        get
        {
            ArcMovementProfile wasp = ShippedContent.Value.ArcProfiles[Arcs.Wasp].Flight!;
            return wasp with
            {
                Physics = wasp.Physics with
                {
                    ThrusterBones = [FrontLeft, FrontRight, RearLeft, RearRight],
                    MaxThrusterForce = 120000,
                    DownforceFactorAllow = 0.5,
                    DestroyedThrusterUnstableFactor = 0.3,
                    KeptThrustShare = 0.6,
                    BrokenThrusterSpeedMultipliers = [new ArcHoverSpeedMultipliers(1, 1, 1), new ArcHoverSpeedMultipliers(1, 1, 0)],
                },
            };
        }
    }

    [Fact]
    public void A_broken_thruster_pushes_no_more_shows_level_zero_and_breaks_once()
    {
        ArcHitFlight flight = Hovering(1);
        Run(flight, 0, 2);

        Assert.True(flight.BreakThruster(RearLeft));
        Assert.False(flight.BreakThruster(RearLeft));
        Assert.False(flight.BreakThruster("Thruster_X_09"));
        Assert.False(flight.BreakThruster(2));
        Run(flight, 2, 3);

        ulong levels = Assert.IsType<ulong>(flight.Pose.ThrusterForces);
        Assert.Equal(0UL, (levels >> (2 * ArcTransform.ThrusterForceLevelBits)) & ArcTransform.MaxThrusterForceLevel);
        ulong[] working = [.. s_working.Select(index => (levels >> (index * ArcTransform.ThrusterForceLevelBits)) & ArcTransform.MaxThrusterForceLevel)];
        Report($"levels of the working thrusters: {string.Join(' ', working)}");
        Assert.Contains(working, level => level >= 2);
        Assert.Equal((4, 1, true, false), (flight.Thrusters, flight.BrokenThrusters, flight.IsThrusterBroken(2), flight.IsThrusterBroken(0)));
    }

    [Theory]
    [InlineData(FrontLeft)]
    [InlineData(FrontRight)]
    [InlineData(RearLeft)]
    [InlineData(RearRight)]
    public void With_one_thruster_lost_it_settles_on_a_slight_lean_holds_its_height_and_is_never_calm_again(string bone)
    {
        ArcHitFlight flight = Hovering(3);
        Run(flight, 0, 3);
        flight.BreakThruster(bone);
        double peakTilt = 0;
        double settledTilt = 0;
        double lowest = double.PositiveInfinity;
        for (double t = 3 + Step; t < 15; t += Step)
        {
            flight.Advance(t);
            Assert.DoesNotContain(flight.Impacts, impact => impact.Normal.Z > 0.7);
            Assert.False(flight.Calm);
            peakTilt = Math.Max(peakTilt, flight.Tilt);
            settledTilt = t > 6 ? Math.Max(settledTilt, flight.Tilt) : 0;
            lowest = Math.Min(lowest, flight.Pose.Location.Z);
        }

        Report($"{bone}: peak tilt {peakTilt:F0} deg, {settledTilt:F0} from 3 s on, lowest {lowest - s_start.Z:F0} cm");
        Assert.InRange(peakTilt, 2, 20);
        Assert.InRange(settledTilt, 1, 15);
        Assert.InRange(lowest - s_start.Z, -100, 0);
    }

    [Theory]
    [InlineData(FrontLeft)]
    [InlineData(RearLeft)]
    public void Shot_off_in_flight_one_thruster_rights_itself_returns_to_where_it_was_hit_and_holds_there(string bone)
    {
        const double PitchPerSpeed = 5.3 * Math.PI / 180 / 100;
        Vector3D velocity = new(320, 0, 0);
        ArcHitFlight flight = new(Wasp, new ArcPose(s_start, velocity, 0, -PitchPerSpeed * velocity.X, true), new Vector3D(20000, 0, 1000), s_floor, 0, 2);
        Run(flight, 0, 1);
        int index = Wasp.Physics.ThrusterBones.ToList().IndexOf(bone);
        Vector3D thruster = Wasp.Physics.Thrusters[index];
        Vector3D centre = Wasp.Physics.CenterOfMass;
        Vector3D hold = flight.Pose.Location;
        Vector3D point = new(flight.Body.Position.X + thruster.X - centre.X, flight.Body.Position.Y + thruster.Y - centre.Y, flight.Body.Position.Z + thruster.Z - centre.Z);
        Assert.True(flight.Hit(point, new Vector3D(0, Math.Sign(-thruster.Y), 0), Wasp.Physics.HitImpulse(ForceMagnitude.Small)));
        Assert.True(flight.BreakThruster(bone));
        double? rightedAt = null;
        double settledTilt = 0;
        double settledOff = 0;
        for (double t = 1 + Step; t < 16; t += Step)
        {
            flight.Advance(t);
            Assert.DoesNotContain(flight.Impacts, impact => impact.Normal.Z > 0.7);
            rightedAt ??= t > 1.2 && flight.Tilt < 15 ? t - 1 : null;
            if (t <= 8)
            {
                continue;
            }

            Vector3D location = flight.Pose.Location;
            settledTilt = Math.Max(settledTilt, flight.Tilt);
            settledOff = Math.Max(settledOff, Length(new Vector3D(location.X - hold.X, location.Y - hold.Y, location.Z - hold.Z)));
        }

        Report($"{bone}: righted {rightedAt:F2} s after the hit, from 7 s on tilt up to {settledTilt:F0} deg, {settledOff:F0} cm off");
        Assert.InRange(rightedAt ?? double.PositiveInfinity, 0, 2.5);
        Assert.InRange(settledTilt, 1, 20);
        Assert.InRange(settledOff, 0, 150);
    }

    [Theory]
    [InlineData(FrontLeft, RearLeft, -1)]
    [InlineData(FrontRight, RearRight, 1)]
    public void With_both_thrusters_on_one_side_lost_it_rolls_over_toward_that_side_and_falls(string first, string second, int side)
    {
        (double ground, Vector3D up, double impact) = Fall(1, first, second);

        Report($"{first}+{second}: ground {ground:F2} s after the second, impact {impact:F0} cm/s, up {up}");
        Assert.InRange(ground, 0.5, 3);
        Assert.Equal(side, Math.Sign(up.Y));
        Assert.True(Math.Abs(up.Y) > Math.Abs(up.X));
        Assert.True(impact > 300);
    }

    [Fact]
    public void With_two_diagonal_thrusters_lost_it_stays_up_longer_than_with_two_on_one_side_then_falls()
    {
        double sameSide = Math.Max(Fall(1, FrontLeft, RearLeft).Ground, Fall(1, FrontRight, RearRight).Ground);
        double diagonal = Fall(1, FrontLeft, RearRight).Ground;
        double otherDiagonal = Fall(1, RearLeft, FrontRight).Ground;

        Report($"same side {sameSide:F2} s, diagonals {diagonal:F2} s and {otherDiagonal:F2} s");
        Assert.InRange(diagonal, sameSide + 0.5, 10);
        Assert.InRange(otherDiagonal, sameSide + 0.5, 10);
    }

    [Fact]
    public void With_three_lost_it_falls_at_once()
    {
        ArcHitFlight flight = Hovering(1);
        Run(flight, 0, 3);
        Assert.True(flight.BreakThruster(FrontLeft) && flight.BreakThruster(FrontRight) && flight.BreakThruster(RearLeft));
        double? ground = null;
        for (double t = 3 + Step; t < 6 && ground is null; t += Step)
        {
            flight.Advance(t);
            ground = flight.Impacts.Any(impact => impact.Normal.Z > 0.7) ? t - 3 : null;
        }

        Assert.InRange(ground ?? double.PositiveInfinity, 1, 2.5);
    }

    [Fact]
    public void An_intact_wasp_reacts_to_a_side_hit_about_as_it_does_without_thruster_limits()
    {
        ArcMovementProfile unlimited = Wasp with { Physics = Wasp.Physics with { MaxThrusterForce = null, DownforceFactorAllow = 0 } };
        (double limitedTilt, double limitedReach) = SideHit(Wasp);
        (double unlimitedTilt, double unlimitedReach) = SideHit(unlimited);

        Report($"peak tilt {limitedTilt:F0} vs {unlimitedTilt:F0} deg, reach {limitedReach:F0} vs {unlimitedReach:F0} cm");
        Assert.InRange(limitedTilt - unlimitedTilt, -10, 10);
        Assert.InRange(limitedReach / unlimitedReach, 0.85, 1.15);
        return;

        static (double PeakTilt, double Reach) SideHit(ArcMovementProfile profile)
        {
            ArcHitFlight flight = new(profile, new ArcPose(s_start, default, 0, 0, true), s_start, null, 0, 5);
            Run(flight, 0, 1);
            Vector3D centre = flight.Body.Position;
            Assert.True(flight.Hit(centre with { Z = centre.Z + 20 }, new Vector3D(0, 1, 0), profile.Physics.HitImpulse(ForceMagnitude.Small)));
            double peak = 0;
            double reach = 0;
            for (double t = 1 + Step; t < 4; t += Step)
            {
                flight.Advance(t);
                peak = Math.Max(peak, flight.Tilt);
                Vector3D location = flight.Pose.Location;
                reach = Math.Max(reach, Length(new Vector3D(location.X - s_start.X, location.Y - s_start.Y, location.Z - s_start.Z)));
            }

            return (peak, reach);
        }
    }

    [Fact]
    public void Without_power_it_falls_hits_the_ground_once_and_comes_to_rest()
    {
        ArcHitFlight flight = Hovering(1);
        Run(flight, 0, 1);
        flight.PowerOff();
        List<ArcImpact> impacts = [];
        double t = 1;
        while (!flight.AtRest && t < 6)
        {
            t += Step;
            flight.Advance(t);
            impacts.AddRange(flight.Impacts);
        }

        ArcImpact landing = Assert.Single(impacts, impact => impact.Speed >= 20);
        Report($"landing at {landing.Time:F2} s, {landing.Speed:F0} cm/s, at rest at {t:F2} s");
        Assert.InRange(landing.Speed, 600, Math.Sqrt(2 * 980 * 1000));
        Assert.Equal("SM_Floor", landing.Struck);
        Assert.Equal(1, landing.Normal.Z, 1e-6);
        Assert.InRange(landing.Point.Z, 0, 2);
        Assert.True(flight.AtRest);
        Assert.True(flight.Touching);
        Assert.True(flight.StuckSeconds > 0);
        Assert.False(flight.Powered);
        Assert.False(flight.Calm);
        Assert.Equal(0UL, flight.Pose.ThrusterForces);
    }

    [Fact]
    public void An_upside_down_wreck_on_the_ground_counts_how_long_it_lies_there()
    {
        ArcPose pose = new(new Vector3D(0, 0, 70), default, 0, 0, true, Math.PI);
        ArcHitFlight flight = new(Wasp, pose, pose.Location, s_floor, 0, 1);
        flight.PowerOff();
        Run(flight, 0, 3);

        Assert.True(flight.UpsideDown);
        // Its back is not quite flat.
        Assert.InRange(flight.Tilt, 175, 180);
        Assert.InRange(flight.UpsideDownSeconds, 3 - (2 * Step), 3);
        Assert.InRange(flight.StuckSeconds, 2, 3);
    }

    [Fact]
    public void Breaking_thrusters_is_deterministic()
    {
        Assert.Equal(Track(), Track());
        return;

        static List<ArcPose> Track()
        {
            ArcHitFlight flight = Hovering(9);
            List<ArcPose> poses = [];
            for (int i = 1; i <= 150; i++)
            {
                if (i is 30 or 70)
                {
                    flight.BreakThruster(i == 30 ? FrontLeft : RearRight);
                }

                flight.Advance(i * Step);
                poses.Add(flight.Pose);
            }

            return poses;
        }
    }

    [Fact]
    public void With_one_thruster_left_that_thruster_gives_a_finite_thrust_within_its_limits()
    {
        ArcHoverTuning tuning = ArcHoverTuning.From(Wasp.Physics);
        ArcHoverController hover = new(tuning, s_start, 0, 3);
        Assert.True(hover.BreakThruster(0) && hover.BreakThruster(1) && hover.BreakThruster(2));
        ArcHoverInput hold = new(s_start, 0, tuning.Speeds[0], false);
        double weight = tuning.Mass * 980;
        double highest = 0;
        for (int i = 0; i < 30; i++)
        {
            hover.Step(hold);
            double force = hover.ThrusterForces[3];
            Assert.True(double.IsFinite(force), $"step {i}: {force}");
            Assert.InRange(force, 0, tuning.MaxThrusterForce * (1 + (ArcHoverTuning.StabilityNoise / 2)));
            Assert.Equal([0.0, 0.0, 0.0], hover.ThrusterForces.Take(3));
            highest = Math.Max(highest, force);
        }

        Report($"one thruster: highest force {highest:F0}, weight {weight:F0}");
        Assert.InRange(highest, 0.25 * weight, tuning.MaxThrusterForce * (1 + (ArcHoverTuning.StabilityNoise / 2)));
    }

    [Fact]
    public void The_first_broken_thruster_starts_the_stuck_and_upside_down_times_over()
    {
        ArcPose pose = new(new Vector3D(0, 0, 70), default, 0, 0, true, Math.PI);
        ArcHitFlight flight = new(Wasp, pose, pose.Location, s_floor, 0, 1);
        Run(flight, 0, 0.2);
        Report($"before the break: stuck {flight.StuckSeconds:F2} s, upside down {flight.UpsideDownSeconds:F2} s");
        Assert.True(flight is { StuckSeconds: > 0, UpsideDownSeconds: > 0 });

        Assert.True(flight.BreakThruster(FrontLeft));
        Assert.Equal((0.0, 0.0), (flight.StuckSeconds, flight.UpsideDownSeconds));
        Run(flight, 0.2, 0.4);
        (double stuck, double upsideDown) = (flight.StuckSeconds, flight.UpsideDownSeconds);
        Assert.True(flight.BreakThruster(RearRight));
        Assert.Equal((stuck, upsideDown), (flight.StuckSeconds, flight.UpsideDownSeconds));
    }

    [Fact]
    public void A_wreck_on_a_slope_sleeps_once_at_rest_and_a_hit_wakes_it()
    {
        ArcHitFlight flight = new(Wasp, new ArcPose(new Vector3D(0, 0, 300), default, 0, 0, true), new Vector3D(0, 0, 300), Slope(), 0, 2);
        flight.PowerOff();
        double t = 0;
        while (!flight.Asleep && t < 15)
        {
            t += Step;
            flight.Advance(t);
        }

        Report($"asleep at {t:F2} s at {flight.Pose.Location}");
        Assert.True(flight is { Asleep: true, AtRest: true });
        ArcPose resting = flight.Pose;
        Assert.Equal((default(Vector3D), default(Vector3D)), (resting.Velocity, resting.AngularVelocity));
        Run(flight, t, t + 5);
        Assert.Equal(resting, flight.Pose);
        Assert.True(flight is { Touching: true, StuckSeconds: > 5 });

        Vector3D centre = flight.Body.Position;
        Assert.True(flight.Hit(centre with { Z = centre.Z + 20 }, new Vector3D(0, 1, 0), Wasp.Physics.HitImpulse(ForceMagnitude.Medium)));
        Assert.False(flight.Asleep);
        flight.Advance(t + 5 + Step);
        Assert.NotEqual(resting.Location, flight.Pose.Location);
    }

    [Fact]
    public void Thruster_settings_out_of_range_are_named()
    {
        ArcPhysicsProfile physics = Wasp.Physics;
        Assert.Null(physics.ThrusterSettingsProblem());
        Assert.Null(ShippedContent.Value.ArcProfiles[Arcs.Wasp].Flight!.Physics.ThrusterSettingsProblem());
        Assert.Contains("thrusterBones", Problem(physics with { ThrusterBones = [FrontLeft] }), StringComparison.Ordinal);
        Assert.Contains("thrusterBones", Problem(physics with { ThrusterBones = [FrontLeft, FrontLeft, RearLeft, RearRight] }), StringComparison.Ordinal);
        Assert.Contains("maxThrusterForce", Problem(physics with { MaxThrusterForce = double.NaN }), StringComparison.Ordinal);
        Assert.Contains("maxThrusterForce", Problem(physics with { MaxThrusterForce = double.PositiveInfinity }), StringComparison.Ordinal);
        Assert.Contains("downforceFactorAllow", Problem(physics with { DownforceFactorAllow = -1 }), StringComparison.Ordinal);
        Assert.Contains("destroyedThrusterUnstableFactor", Problem(physics with { DestroyedThrusterUnstableFactor = double.NaN }), StringComparison.Ordinal);
        Assert.Contains("keptThrustShare", Problem(physics with { KeptThrustShare = 1.5 }), StringComparison.Ordinal);
        Assert.Contains("brokenThrusterSpeedMultipliers",
            Problem(physics with { BrokenThrusterSpeedMultipliers = [new ArcHoverSpeedMultipliers(1, double.PositiveInfinity, 1)] }), StringComparison.Ordinal);
    }

    // Hovers at the start, breaks the first thruster after 3 s and the second 1.4 s later, and flies on until it hits the
    // floor: the seconds from the second break, its up axis when it first tilted past 45 degrees and its impact speed.
    private static (double Ground, Vector3D Up, double Impact) Fall(int seed, string first, string second)
    {
        ArcHitFlight flight = Hovering(seed);
        Run(flight, 0, 3);
        flight.BreakThruster(first);
        Run(flight, 3, 4.4);
        flight.BreakThruster(second);
        Vector3D? up = null;
        for (double t = 4.4 + Step; t < 20; t += Step)
        {
            flight.Advance(t);
            up ??= flight.Tilt > 45 ? flight.Body.Up : null;
            if (flight.Impacts.FirstOrDefault(impact => impact.Normal.Z > 0.7) is { Speed: > 0 } landing)
            {
                return (t - 4.4, up ?? flight.Body.Up, landing.Speed);
            }
        }

        return (double.PositiveInfinity, up ?? flight.Body.Up, 0);
    }

    private static ArcHitFlight Hovering(int seed) => new(Wasp, new ArcPose(s_start, default, 0, 0, true), s_start, s_floor, 0, seed);

    private static void Run(ArcHitFlight flight, double from, double to)
    {
        for (double t = from + Step; t <= to + 1e-9; t += Step)
        {
            flight.Advance(t);
        }
    }

    private static CollisionWorld Floor()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(100000, 100000, 10))])), cell,
            SyntheticMaps.At(0, 0, -10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        return new CollisionWorld(builder.Build());
    }

    // A floor tilted 20 degrees about the Y axis, its top through the origin.
    private static CollisionWorld Slope()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("slope", boxes: [SyntheticMaps.Box(new Vector3(100000, 100000, 10))])), cell,
            SyntheticMaps.At(0, 0, -10, SyntheticMaps.Rotation(20, 0, 1, 0)), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        return new CollisionWorld(builder.Build());
    }

    private static string Problem(ArcPhysicsProfile physics) => physics.ThrusterSettingsProblem() ?? "";

    private static double Length(Vector3D value) => Math.Sqrt((value.X * value.X) + (value.Y * value.Y) + (value.Z * value.Z));

    private static void Report(FormattableString text) => TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant(text));
}
