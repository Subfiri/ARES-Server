using System.Numerics;
using Ares.Common.GameData;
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

/// <summary>What a client is sent about an ARC's missile.</summary>
public sealed class PlayerMissileTests
{
    private const double Step = 1.0 / 30;

    private static ArcWeapon Launcher => TestGameData.Arc(Arcs.Rocketeer).Weapon!;

    [Fact]
    public void A_missile_opens_flying_moves_stops_at_its_impact_and_is_destroyed()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready();
        ulong archetype = session.Raid.ArcProjectiles.Default(Launcher.Ability.ProjectileClass);
        Assert.Contains(session.Sent, bunch => bunch.PackageExports && Roots(bunch).SequenceEqual([archetype]));
        session.Sent.Clear();
        WorldMissile missile = Launch(session, arc, at, 2000);
        session.Service(at += 0.001);

        // The component is named before the open, whose content already fills it.
        int opened = session.Sent.FindIndex(bunch => bunch.Opened && session.Raid.Channels.Missiles.Contains(bunch.Channel));
        Assert.True(opened > 0);
        Assert.Contains(session.Sent.Take(opened), bunch => bunch.PackageExports && Roots(bunch).SequenceEqual([missile.Prediction]));
        ChannelBunch open = session.Sent[opened];
        BitReader reader = new(open.Payload, open.PayloadBits);
        if (open.MustBeMapped)
        {
            MustMapGuids.Read(reader);
        }

        Assert.Equal((missile.Guid, archetype), (NetGuid.Read(reader), NetGuid.Read(reader)));
        Assert.Equal(0UL, NetGuid.Read(reader));
        Assert.InRange(ArcRoutes.Distance(missile.Muzzle, Vector(reader)!.Value), 0, 10);

        // Fired along +X, it has no rotation.
        Assert.False(reader.ReadBit());
        Assert.Equal(ArcMissiles.Scale, Vector(reader));
        Assert.NotNull(Vector(reader));
        Dictionary<string, object?> spawned = Values(session, ActorContentBlock.Read(reader), arc);
        Assert.Equal(arc.Guid, Assert.IsType<ulong>(spawned[PropertyNames.Owner]));
        StableSubobjectContent component = StableSubobjectContent.Read(reader);
        MissilePrediction prediction = MissilePrediction.FromBlock(component.Content);
        Assert.Equal((4, 4000.0), (prediction.Socket, Math.Round(prediction.InitialVelocity.X)));
        Assert.Equal(0, reader.Remaining);

        // It moves on unreliably, thirty times a second.
        session.Sent.Clear();
        for (int frame = 0; frame < 6; frame++)
        {
            Fly(session, at += Step);
        }

        ChannelBunch[] moves = [.. session.Sent.Where(bunch => bunch.Channel == open.Channel)];
        Assert.InRange(moves.Length, 5, 6);
        Assert.All(moves, move => Assert.Null(move.Sequence));
        Assert.InRange(Movement(session, moves[^1], arc).LinearVelocity.X, 3990, 4010);

        // Its end is one reliable stop where it hit, and the channel closes half a second later.
        session.Sent.Clear();
        while (missile.EndedAt is null)
        {
            Fly(session, at += Step);
        }

        double ended = at;
        ChannelBunch stop = Assert.Single(session.Sent, bunch => bunch.Channel == open.Channel && bunch.Sequence is not null);
        RepMovement stopped = Movement(session, stop, arc);
        Assert.Equal(default, stopped.LinearVelocity);
        Assert.InRange(ArcRoutes.Distance(stopped.Location, missile.Location), 0, 2);
        session.Sent.Clear();
        while (session.Channels.MissileChannelsInUse > 0 && at < ended + 2)
        {
            Fly(session, at += Step);
        }

        ChannelBunch close = Assert.Single(session.Sent, bunch => bunch.Channel == open.Channel);
        Assert.Equal(Bunches.Destroyed, close.CloseReason);
        Assert.InRange(at - ended, 0.49, 0.65);
    }

    [Fact]
    public void A_missile_out_of_range_is_not_sent()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready();
        Launch(session, arc, at, 2000, ArcMissiles.NetCullDistance + 5000);
        session.Service(at + 0.001);

        Assert.Equal(0, session.Channels.MissileChannelsInUse);
    }

    [Fact]
    public void Despawning_all_arcs_takes_their_missiles_out_of_the_air()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready();
        WorldMissile missile = Launch(session, arc, at, 20000, 2000);
        Fly(session, at += Step);
        Assert.Equal(1, session.Channels.MissileChannelsInUse);

        Assert.Equal(1, session.Raid.Arcs.DespawnAll());
        Assert.Empty(session.Raid.Arcs.Missiles);
        double until = at + 1;
        while (at < until)
        {
            Fly(session, at += Step);
        }

        Assert.Equal((0, (double?)null), (session.Channels.MissileChannelsInUse, missile.EndedAt));
    }

    [Fact]
    public void Raids_without_an_arc_that_fires_missiles_send_nothing_about_them()
    {
        ScriptedPlayer session = new();
        session.Possess();
        session.Settle(30, 100);
        ulong archetype = session.Raid.ArcProjectiles.Default(Launcher.Ability.ProjectileClass);

        Assert.DoesNotContain(session.Sent, bunch => bunch.PackageExports && Roots(bunch).Contains(archetype));
    }

    [Fact]
    public void A_missile_s_class_is_named_once_and_only_while_an_arc_that_fires_it_is_in_the_raid()
    {
        (ScriptedPlayer early, WorldArc arc, double at) = Ready();
        Vector3D place = arc.Location;
        Assert.Equal(1, Named(early));
        Assert.Equal(1, early.Raid.Arcs.DespawnAll());

        // The raid had a Rocketeer, but has none when this player comes.
        ScriptedPlayer late = new(early, 43);
        late.Possess();
        (_, at) = late.Settle(30, at);
        Assert.Equal(0, Named(late));

        // Two new ones, among other ARCs: the late player gets the name, the early one still has it.
        early.Raid.Arcs.Spawn(Arcs.Wasp, place, default);
        early.Raid.Arcs.Spawn(Arcs.Rocketeer, place with { X = place.X + 2000 }, default);
        early.Raid.Arcs.Spawn(Arcs.Rocketeer, place with { X = place.X - 2000 }, default);
        for (int step = 0; step < 5; step++)
        {
            early.Service(at += 0.1);
            late.Service(at);
        }

        Assert.Equal((1, 1), (Named(early), Named(late)));
        Assert.Equal(Arcs.Rocketeer, Assert.Single(early.Raid.Arcs.Launchers).Class);
    }

    // How often a client was sent the name of the Rocketeer's missile.
    private static int Named(ScriptedPlayer session)
    {
        ulong archetype = session.Raid.ArcProjectiles.Default(Launcher.Ability.ProjectileClass);
        return session.Sent.Count(bunch => bunch.PackageExports && Roots(bunch).Contains(archetype));
    }

    // A client that has a Rocketeer nearby.
    private static (ScriptedPlayer Session, WorldArc Arc, double At) Ready()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        Vector3D feet = session.Member.Spawn.Location;
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Rocketeer, feet with { Z = feet.Z + 3000 }, default)!;
        for (int step = 0; step < 10; step++)
        {
            session.Service(at += 0.1);
        }

        Assert.True(session.Channels.HasArc(arc.Index));
        return (session, arc, at);
    }

    // Fires a missile along +X from beside the ARC, into something a distance away.
    private static WorldMissile Launch(ScriptedPlayer session, WorldArc arc, double at, float distance, double away = 0)
    {
        Vector3D body = session.Raid.Arcs.Pose(arc).Location;
        Vector3D muzzle = new(Math.Round(body.X + away), Math.Round(body.Y), Math.Round(body.Z));
        Vector3 velocity = new(4000, 0, 0);
        ArcBulletImpact impact = new(muzzle with { X = muzzle.X + distance }, new Vector3(-1, 0, 0), new Vector3(1, 0, 0), distance / 4000);
        return session.Raid.Arcs.LaunchMissile(arc, Launcher, muzzle, velocity, at,
            new ArcBulletFlight(muzzle, velocity, Launcher.Ability.Range, 0, impact, TestGameData.Arc(Arcs.Rocketeer).Profile.Shooting!));
    }

    private static void Fly(ScriptedPlayer session, double at)
    {
        session.Raid.Arcs.Advance(at);
        session.Service(at);
    }

    private static IReadOnlyList<ulong> Roots(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Roots;

    private static RepMovement Movement(ScriptedPlayer session, ChannelBunch bunch, WorldArc arc)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        ActorContentBlock block = ActorContentBlock.Read(reader);
        Assert.Equal(0, reader.Remaining);
        return Assert.IsType<RepMovement>(Assert.Single(Values(session, block, arc)).Value);
    }

    private static Dictionary<string, object?> Values(ScriptedPlayer session, ActorContentBlock block, WorldArc arc)
    {
        Dictionary<ulong, string> objects = new() { [arc.Guid] = Arcs.ActorClass, [session.Player.Pawn] = Arcs.ActorClass };
        return new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole], objects))
            .Decode(new PropertyLayout(GameReplication.Catalog, ArcMissiles.ActorClass), block, swapActorRoles: false);
    }

    // An optional vector of a spawn, sent whole.
    internal static Vector3D? Vector(BitReader reader)
    {
        if (!reader.ReadBit())
        {
            return null;
        }

        Assert.False(reader.ReadBit());
        return new Vector3D(Double(reader), Double(reader), Double(reader));

        static double Double(BitReader source) => BitConverter.UInt64BitsToDouble(source.ReadBits(64));
    }
}
