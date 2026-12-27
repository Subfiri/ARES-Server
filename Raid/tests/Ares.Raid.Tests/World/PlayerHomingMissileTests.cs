using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>What a client is sent about an ARC's missile that finds its target by itself.</summary>
public sealed class PlayerHomingMissileTests
{
    private const double Step = 1.0 / 30;

    [Fact]
    public void It_opens_with_its_component_moves_with_a_new_time_and_ends_with_a_hit_when_shot()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = PlayerShellTests.Ready();
        Vector3D body = session.Raid.Arcs.Pose(arc).Location;
        Vector3D far = body with { X = body.X + 20000 };
        ArcHomingFlight flight = new(ArcHomingFlightTests.Homing, 2000, 2, new ArcTargetBody(100, 35, 90), body, new Vector3D(0, 0, 1), 77, far, null);
        WorldMissile missile = session.Raid.Arcs.AddMissile(arc, TestGameData.Arc(Arcs.Rocketeer).Weapon!, body, new System.Numerics.Vector3(0, 0, 2000), at, flight);
        Assert.Equal(MissileKind.Homing, missile.Kind);
        Fly(session, at += 0.001);

        int opened = session.Sent.FindIndex(bunch => bunch.Opened && session.Raid.Channels.Missiles.Contains(bunch.Channel));
        Assert.True(opened > 0);
        Assert.Contains(session.Sent.Take(opened), bunch => bunch.PackageExports && ObjectExports.Read(Reader(bunch)).Roots.SequenceEqual([missile.Prediction]));
        int channel = session.Sent[opened].Channel;
        session.Sent.Clear();
        for (int frame = 0; frame < 12; frame++)
        {
            Fly(session, at += Step);
        }

        // The client takes a new place only with a later time in the missile's component.
        double last = 0;
        ChannelBunch[] moves = [.. session.Sent.Where(bunch => bunch.Channel == channel)];
        Assert.InRange(moves.Length, 3, 5);
        foreach (ChannelBunch move in moves)
        {
            Assert.Null(move.Sequence);
            BitReader reader = Reader(move);
            Dictionary<string, object?> values = PlayerShellTests.Values(ActorContentBlock.Read(reader), arc);
            Assert.IsType<RepMovement>(values[PropertyNames.ReplicatedMovement]);
            StableSubobjectContent component = StableSubobjectContent.Read(reader);
            Assert.Equal((missile.Prediction, 0), (component.Guid, reader.Remaining));
            (double speed, double time) = Flight(component.Content);
            Assert.Equal(2000, speed);
            Assert.True(time > last);
            last = time;
        }

        // A bullet at another actor does nothing to it, nor does one that hurts nobody.
        IBulletHitSink sink = session.Raid.BulletHits.Sink!;
        BulletHit hit = Hit(session, missile, at);
        sink.Hit(hit with { Actor = missile.Prediction });
        sink.Hit(hit with { Shot = null });
        Fly(session, at += Step);
        Assert.Null(missile.EndedAt);
        session.Sent.Clear();
        sink.Hit(hit);
        while (session.Channels.MissileChannelsInUse > 0)
        {
            Fly(session, at += Step);
            Assert.True(at < missile.FiredAt + 5);
        }

        Assert.True(missile.Exploded);
        ChannelBunch[] end = [.. session.Sent.Where(bunch => bunch.Channel == channel && bunch.Sequence is not null)];
        Assert.Equal(2, end.Length);
        (string function, Dictionary<string, object?> parameters) = session.Raid.State.Replication.Calls()
            .ReadCall(ArcShells.ActorClass, ActorContentBlock.Read(Reader(end[0])), RpcDirection.Multicast);
        Assert.Equal(ArcShells.Hit, function);
        Assert.InRange(ArcRoutes.Distance(missile.Location, Assert.IsType<HitResult>(parameters[PropertyNames.Impact]).ImpactPoint), 0, 1);
        Assert.Equal(Bunches.Destroyed, end[1].CloseReason);
    }

    [Theory]
    [InlineData(double.NaN, 1)]
    [InlineData(1, double.PositiveInfinity)]
    public void A_client_is_never_told_a_speed_or_time_that_is_no_number(double speed, double time) =>
        Assert.Throws<InvalidPacketException>(() => ArcHomingMissiles.Movement(speed, time));

    [Fact]
    public void Right_over_its_target_or_without_one_it_keeps_places_and_speeds_that_are_numbers()
    {
        Vector3D start = new(0, 0, 2000);
        foreach (Vector3D target in (ReadOnlySpan<Vector3D>)[start, default])
        {
            ArcHomingFlight flight = new(ArcHomingFlightTests.Homing, 2000, 2, new ArcTargetBody(100, 35, 90), start, new Vector3D(0, 0, 1), 77, target, null);
            MissileEnd? end = null;
            for (int frame = 1; end is null; frame++)
            {
                end = flight.Advance(frame * Step, []);
                Assert.True(double.IsFinite(flight.Location.X + flight.Location.Y + flight.Location.Z + flight.Velocity.X + flight.Velocity.Y + flight.Velocity.Z));
                Assert.InRange(Double3Length(flight.Velocity), 0, 10001);
            }

            // Nothing in the way: it is gone at the end of its time.
            Assert.Equal((MissileEnding.Gone, ArcWeaponDefaults.MissileLifetime), (end.Value.Ending, end.Value.Seconds));
        }
    }

    private static double Double3Length(Vector3D value) => Math.Sqrt((value.X * value.X) + (value.Y * value.Y) + (value.Z * value.Z));

    // What the movement component's content says: the speed (handle 3) and the time (handle 4), both as doubles.
    private static (double Speed, double Time) Flight(ActorContentBlock content)
    {
        BitReader reader = new(content.Payload, content.PayloadBits);
        Assert.False(reader.ReadBit());
        Assert.Equal(3u, reader.ReadPacked());
        double speed = BitConverter.UInt64BitsToDouble(reader.ReadBits(64));
        Assert.Equal(4u, reader.ReadPacked());
        double time = BitConverter.UInt64BitsToDouble(reader.ReadBits(64));
        Assert.Equal(0u, reader.ReadPacked());
        return (speed, time);
    }

    private static BulletHit Hit(ScriptedPlayer session, WorldMissile missile, double at)
    {
        Vector3D there = missile.Location;
        HitResult result = new()
        {
            BlockingHit = true,
            Location = there,
            ImpactPoint = there,
            TraceStart = there with { X = there.X - 500 },
            TraceEnd = there with { X = there.X + 500 },
        };
        return new BulletHit(session.Member.Id, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.World, missile.Guid, null, result, 19000, there, at) { Shot = ArcDamageSamples.FerroI };
    }

    private static void Fly(ScriptedPlayer session, double at)
    {
        session.Raid.Arcs.Advance(at);
        session.Service(at);
    }

    private static BitReader Reader(ChannelBunch bunch) => new(bunch.Payload, bunch.PayloadBits);
}
