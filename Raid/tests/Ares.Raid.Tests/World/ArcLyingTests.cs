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

namespace Ares.Raid.Tests.World;

public sealed class ArcLyingTests
{
    private const double Step = 1.0 / 30;
    private const double Falls = 1;
    private const double Lies = 6;
    private const double End = 12;

    private static readonly CollisionWorld s_floor = Floor();

    /// <summary>A flying ARC with thrusters broken that it cannot stay up without, some of the others still pushing.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="broken">Its broken thrusters.</param>
    [Theory]
    [InlineData("hornet", 0, 2)]
    [InlineData("hornet", 1, 3)]
    [InlineData("hornet", 0, 1, 2)]
    [InlineData("wasp", 0, 2)]
    [InlineData("wasp", 1, 2, 3)]
    [InlineData("firefly", 1, 3)]
    [InlineData("firefly", 0, 1, 2)]
    [InlineData("rocketeer", 1, 2, 3)]
    [InlineData("snitch", 0, 1, 2, 3)]
    public void A_fallen_ARC_lies_still_on_its_body_while_its_last_thrusters_push(string arc, params int[] broken)
    {
        ArcMovementProfile profile = ShippedContent.Value.ArcProfiles[Arcs.All.Single(known => known.Name == arc)].Flight!;
        ArcHitFlight flight = Fall(profile, broken, Lies);
        Double3 lies = flight.Body.PositionVector;
        double spin = 0;
        for (double t = Lies + Step; t < End; t += Step)
        {
            flight.Advance(t);
            spin = Math.Max(spin, double.RadiansToDegrees(flight.Body.AngularVelocityVector.Length()));
        }

        Double3 at = flight.Body.PositionVector;
        ArcBodyCorners corners = ArcBodyCorners.Of(profile.Physics, wreck: false)!;
        double lowest = corners.Arms.Min(corner => (at + ArcHoverMath.Rotate(flight.Body.Orientation, corner)).Z);
        Assert.NotEqual(0UL, flight.Pose.ThrusterForces);
        Assert.InRange(spin, 0, 10);
        Assert.InRange((at - lies).Length(), 0, 20);
        Assert.InRange(lowest, -2, 2);
        Assert.InRange(at.Z, corners.Core, profile.BodyRadius - 10);
        Assert.InRange(flight.StuckSeconds, End - Lies, End - Falls);
    }

    [Fact]
    public void Without_corners_it_lies_on_its_sphere()
    {
        ArcMovementProfile hornet = ShippedContent.Value.ArcProfiles[Arcs.Hornet].Flight!;
        ArcMovementProfile ball = hornet with { Physics = hornet.Physics with { Corners = [] } };

        ArcHitFlight flight = Fall(ball, [0, 1, 2, 3], End);

        Assert.InRange(flight.Body.Position.Z, ball.BodyRadius - 2, ball.BodyRadius + 2);
    }

    /// <summary>The client shows the prompt on top of the wreck's frame, only to a player whose middle is within 195 cm of it.</summary>
    /// <param name="seed">How it was moving and leaning when it died.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_dead_Rocketeer_lies_low_enough_for_a_player_beside_it_to_search_it(int seed)
    {
        const double Reach = 195;
        const double Beside = 190;
        const double PlayerMiddle = 92;
        Vector3D frameTop = new(35.5, 0, 43);
        ArcMovementProfile rocketeer = ShippedContent.Value.ArcProfiles[Arcs.Rocketeer].Flight!;
        Random random = new(seed);
        Vector3D start = new(0, 0, 900);
        ArcPose pose = new(start, new Vector3D(random.Next(-600, 600), random.Next(-600, 600), 0), 0, random.NextDouble() - 0.5, true) { Roll = random.NextDouble() - 0.5 };
        ArcHitFlight flight = new(rocketeer, pose, start, s_floor, 0, seed);
        flight.PowerOff();
        for (double t = Step; t < End; t += Step)
        {
            flight.Advance(t);
        }

        Assert.True(flight.Asleep);
        double top = flight.Pose.Location.Z + ArcHoverMath.Rotate(flight.Body.Orientation, Double3.From(frameTop)).Z;
        Assert.InRange(double.Hypot(Beside, top - PlayerMiddle), 0, Reach);
    }

    [Fact]
    public void In_flight_a_whole_ARC_keeps_its_sphere_off_the_ground()
    {
        ArcMovementProfile hornet = ShippedContent.Value.ArcProfiles[Arcs.Hornet].Flight!;
        Vector3D low = new(0, 0, 60);
        ArcHitFlight flight = new(hornet, new ArcPose(new Vector3D(0, 0, 200), default, 0, 0, true), low, s_floor, 0, 1);

        for (double t = Step; t < Lies; t += Step)
        {
            flight.Advance(t);
        }

        Assert.InRange(flight.Body.Position.Z, hornet.BodyRadius, 200);
    }

    // An ARC up in the air that loses thrusters, at a later time.
    private static ArcHitFlight Fall(ArcMovementProfile profile, int[] broken, double until)
    {
        Vector3D start = new(0, 0, 600);
        ArcHitFlight flight = new(profile, new ArcPose(start, default, 0, 0, true), start, s_floor, 0, 1);
        flight.Advance(Falls);
        foreach (int thruster in broken)
        {
            Assert.True(flight.BreakThruster(thruster));
        }

        for (double t = Falls + Step; t < until; t += Step)
        {
            flight.Advance(t);
        }

        return flight;
    }

    private static CollisionWorld Floor()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(100000, 100000, 10))])), cell,
            SyntheticMaps.At(0, 0, -10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        return new CollisionWorld(builder.Build());
    }
}
