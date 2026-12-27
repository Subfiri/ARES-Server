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
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>What a client is sent about the shell of an ARC's mortar.</summary>
public sealed class PlayerShellTests
{
    private const double Step = 1.0 / 30;

    private static ArcWeapon Mortar { get; } = ArcMortarTests.Weapon(ArcMortarAimTests.Mortar);

    [Fact]
    public void A_shell_opens_with_its_velocity_moves_and_tells_what_it_hit_before_it_is_destroyed()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready();
        ReplicationContext replication = session.Raid.State.Replication;
        WorldMissile shell = Launch(session, arc, at, 2000);
        Fly(session, at += 0.001);

        // The component is named before the open, whose content already gives it the velocity.
        int opened = session.Sent.FindIndex(bunch => bunch.Opened && session.Raid.Channels.Missiles.Contains(bunch.Channel));
        Assert.True(opened > 0);
        Assert.Contains(session.Sent.Take(opened), bunch => bunch.PackageExports && ObjectExports.Read(Reader(bunch)).Roots.SequenceEqual([shell.Prediction]));
        ChannelBunch open = session.Sent[opened];
        BitReader reader = Reader(open);
        if (open.MustBeMapped)
        {
            MustMapGuids.Read(reader);
        }

        Assert.Equal((shell.Guid, session.Raid.ArcProjectiles.Default(Mortar.Ability.ProjectileClass), 0UL), (NetGuid.Read(reader), NetGuid.Read(reader), NetGuid.Read(reader)));
        Assert.InRange(ArcRoutes.Distance(shell.Muzzle, PlayerMissileTests.Vector(reader)!.Value), 0, 10);
        Assert.False(reader.ReadBit());
        Assert.False(reader.ReadBit());
        Assert.InRange(PlayerMissileTests.Vector(reader)!.Value.X, 3990, 4010);
        Dictionary<string, object?> spawned = Values(ActorContentBlock.Read(reader), arc);
        Assert.Equal((arc.Guid, ArcShells.CollisionEnabled), (spawned[PropertyNames.Instigator], spawned[PropertyNames.MyRepCollisionEnabled]));
        Assert.InRange(Assert.IsType<RepMovement>(spawned[PropertyNames.ReplicatedMovement]).LinearVelocity.X, 3990, 4010);
        StableSubobjectContent component = StableSubobjectContent.Read(reader);
        ActorContentBlock launch = ArcShells.Launch(shell.Velocity);
        Assert.Equal((shell.Prediction, launch.PayloadBits), (component.Guid, component.Content.PayloadBits));
        Assert.Equal(launch.Payload, component.Content.Payload);
        Assert.Equal(0, reader.Remaining);

        // It moves on unreliably, about ten times a second.
        session.Sent.Clear();
        for (int frame = 0; frame < 12; frame++)
        {
            Fly(session, at += Step);
        }

        ChannelBunch[] moves = [.. session.Sent.Where(bunch => bunch.Channel == open.Channel)];
        Assert.InRange(moves.Length, 3, 5);
        Assert.All(moves, move => Assert.Null(move.Sequence));

        // Its end is the call that it hit, reliable, and the channel closes after it.
        session.Sent.Clear();
        while (session.Channels.MissileChannelsInUse > 0)
        {
            Fly(session, at += Step);
            Assert.True(at < shell.FiredAt + 5);
        }

        ChannelBunch[] end = [.. session.Sent.Where(bunch => bunch.Channel == open.Channel && bunch.Sequence is not null)];
        Assert.Equal(2, end.Length);
        BitReader call = Reader(end[0]);
        (string function, Dictionary<string, object?> parameters) = replication.Calls().ReadCall(ArcShells.ActorClass, ActorContentBlock.Read(call), RpcDirection.Multicast);
        Assert.Equal((ArcShells.Hit, 0), (function, call.Remaining));
        HitResult hit = Assert.IsType<HitResult>(parameters[PropertyNames.Impact]);
        Assert.True(hit.BlockingHit);
        Assert.InRange(ArcRoutes.Distance(shell.Location, hit.ImpactPoint), 0, 1);
        Assert.InRange(hit.ImpactNormal.X, -1.01, -0.99);
        Assert.Equal(Bunches.Destroyed, end[1].CloseReason);
    }

    /// <summary>A client that has an ARC with a mortar nearby.</summary>
    internal static (ScriptedPlayer Session, WorldArc Arc, double At) Ready()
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
        session.Sent.Clear();
        return (session, arc, at);
    }

    // Fires a shell along +X from the ARC into something a distance away.
    private static WorldMissile Launch(ScriptedPlayer session, WorldArc arc, double at, float distance)
    {
        Vector3D body = session.Raid.Arcs.Pose(arc).Location;
        Vector3D muzzle = new(Math.Round(body.X), Math.Round(body.Y), Math.Round(body.Z));
        Vector3 velocity = new(4000, 0, 0);
        ArcBulletImpact impact = new(muzzle with { X = muzzle.X + distance }, new Vector3(-1, 0, 0), new Vector3(1, 0, 0), distance / 4000);
        return session.Raid.Arcs.LaunchMissile(arc, Mortar, muzzle, velocity, at,
            new ArcBulletFlight(muzzle, velocity, Mortar.Ability.Range, 0, impact, TestGameData.Arc(Arcs.Rocketeer).Profile.Shooting!));
    }

    private static void Fly(ScriptedPlayer session, double at)
    {
        session.Raid.Arcs.Advance(at);
        session.Service(at);
    }

    private static BitReader Reader(ChannelBunch bunch) => new(bunch.Payload, bunch.PayloadBits);

    /// <summary>The values a shell or a grenade opens with.</summary>
    internal static Dictionary<string, object?> Values(ActorContentBlock block, WorldArc arc, string layout = ArcShells.ActorClass) =>
        new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole, HatchClasses.CollisionEnum], new Dictionary<ulong, string> { [arc.Guid] = Arcs.ActorClass }))
            .Decode(new PropertyLayout(GameReplication.Catalog, layout), block, swapActorRoles: false);
}
