using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>What a client is sent about the fire a dead Fireball leaves on the ground, and what it does to its player.</summary>
public sealed class PlayerFirePatchTests
{
    private const double Step = 1.0 / 30;

    private static readonly ArcTargetBody s_body = new(88, 40, 88);

    [Fact]
    public void A_patch_opens_where_its_arc_died_tells_of_each_flame_once_and_is_destroyed()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready(2000);
        WorldFirePatch patch = Kill(session, arc);
        double lit = patch.LitAt;
        while (session.Raid.Arcs.Fires.Count > 0 || session.Channels.FirePatchChannelsInUse > 0)
        {
            Advance(session, at += Step);
            Assert.InRange(at - lit, 0, ArcFirePatches.Seconds + 1);
        }

        ChannelBunch export = Assert.Single(session.Sent, bunch => bunch.PackageExports && Roots(bunch).Contains(ArcFireLook.Patch.Archetype));
        ChannelBunch[] sent = [.. session.Sent.Where(bunch => session.Raid.Channels.FirePatches.Contains(bunch.Channel))];
        Assert.True(session.Sent.IndexOf(export) < session.Sent.IndexOf(sent[0]));

        // The actor names the ARC that left it, and collides.
        BitReader reader = new(sent[0].Payload, sent[0].PayloadBits);
        if (sent[0].MustBeMapped)
        {
            MustMapGuids.Read(reader);
        }

        Assert.True(sent[0].Opened);
        Assert.Equal((patch.Guid, ArcFireLook.Patch.Archetype, 0UL), (NetGuid.Read(reader), NetGuid.Read(reader), NetGuid.Read(reader)));
        Dictionary<string, object?> values = Opened(sent[0], arc);
        Assert.Equal((arc.Guid, ArcFirePatches.CollisionEnabled), (values[PropertyNames.Instigator], values[PropertyNames.MyRepCollisionEnabled]));

        // Then its flames in the order they settled, its end and the close.
        RpcCodec calls = session.Raid.State.Replication.Calls();
        (string Function, Dictionary<string, object?> Parameters)[] called = [.. sent[1..^1].Select(bunch => Call(calls, bunch))];
        Assert.InRange(patch.Flames.Count, 10, ArcFirePatches.MaxFlames);
        Assert.Equal(patch.Flames.Cast<object?>(), called[..^1].Select(call => call.Parameters[PropertyNames.Location]));
        Assert.All(called[..^1], call => Assert.Equal(ArcFirePatches.AddFlame, call.Function));
        Assert.Equal((FunctionNames.MulticastDestroyReason, ArcFirePatches.BurnedOut), (called[^1].Function, called[^1].Parameters[PropertyNames.DestructionTriggerType]));
        Assert.Equal(Bunches.Destroyed, sent[^1].CloseReason);
        Assert.All(sent, bunch => Assert.NotNull(bunch.Sequence));
    }

    [Fact]
    public void A_patch_is_seen_from_farther_away_than_its_arc()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready(15000, hasArc: false);
        Kill(session, arc);
        for (int step = 0; step < 20; step++)
        {
            Advance(session, at += Step);
        }

        Assert.False(session.Channels.HasArc(arc.Index));
        Assert.Equal(1, session.Channels.FirePatchChannelsInUse);
        Assert.Contains(session.Sent, bunch => bunch.Opened && session.Raid.Channels.FirePatches.Contains(bunch.Channel));
    }

    [Fact]
    public void The_calls_have_the_bits_the_client_reads()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready(2000);
        WorldFirePatch patch = Kill(session, arc);
        while (patch.Flames.Count == 0)
        {
            Advance(session, at += Step);
        }

        ReplicationContext replication = session.Raid.State.Replication;
        NetFieldTable fields = replication.Calls().Fields(ArcFirePatches.ActorClass);
        Assert.Equal((24, 19, 22), (fields.Count, fields.Field(FunctionNames.MulticastDestroyReason).Index, fields.Field(ArcFirePatches.AddFlame).Index));

        Assert.Equal((19, 4, 0xB), Payload(ArcFirePatchBunches.EndBunch(replication, 1)));
        (int field, long bits, _) = Payload(ArcFirePatchBunches.FlameBunch(replication, patch, 0, 1));
        Assert.Equal((22, 193), (field, bits));
        return;

        static (int Field, long Bits, int First) Payload(ChannelBunch bunch)
        {
            ActorContentBlock block = ActorContentBlock.Read(new BitReader(bunch.Payload, bunch.PayloadBits));
            ActorFieldPayload payload = ActorFieldPayload.Read(new BitReader(block.Payload, block.PayloadBits), 24);
            return (payload.Index, payload.PayloadBits, payload.Payload[0]);
        }
    }

    [Fact]
    public void A_player_who_stands_in_it_burns()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready(0);
        Kill(session, arc);
        for (int step = 0; step < 20; step++)
        {
            Advance(session, at += Step);
        }

        Assert.Equal("fireball 0 ground fire", Assert.Single(session.Member.Burning.Burns).Source.Name);
    }

    [Fact]
    public void Scorched_ground_opens_as_its_own_actor_and_tells_only_of_places_that_burn()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready(2000);
        ArcLaserScorch scorch = new("/Game/BP.BP_C", BurningEffects.LaserScorch.Definition.EffectClass, 400, 5, 45);
        IArcSurroundings world = session.Raid.Arcs;
        Vector3D far = arc.Location with { X = arc.Location.X + (2 * arc.Class.NetCullDistance) };
        Assert.Null(world.Scorch(arc, scorch with { Effect = "/Game/GE.GE_C" }, s_body, far, new Double3(0, 0, 1), at));
        WorldScorch ground = world.Scorch(arc, scorch, s_body, session.Member.Spawn.Location with { X = arc.Location.X }, new Double3(0, 0, 1), at)!;
        for (int step = 0; step < 100; step++)
        {
            Advance(session, at += Step);
        }

        ground.Add(ground.Location with { X = ground.Location.X + 500 }, new Double3(0, 0, 1), at);
        ground.Finish();
        double last = at;
        while (session.Raid.Arcs.Fires.Count > 0 || session.Channels.FirePatchChannelsInUse > 0)
        {
            Advance(session, at += Step);
            Assert.InRange(at - last, 0, scorch.Seconds + 1);
        }

        Assert.Single(session.Sent, bunch => bunch.PackageExports && Roots(bunch).Contains(ArcFireLook.Scorch.Archetype));
        ChannelBunch[] sent = [.. session.Sent.Where(bunch => session.Raid.Channels.FirePatches.Contains(bunch.Channel))];
        BitReader reader = new(sent[0].Payload, sent[0].PayloadBits);
        if (sent[0].MustBeMapped)
        {
            MustMapGuids.Read(reader);
        }

        Assert.Equal((ground.Guid, ArcFireLook.Scorch.Archetype), (NetGuid.Read(reader), NetGuid.Read(reader)));

        // Straight up is the way out of level ground. No reason comes before the close, unlike with a world item.
        RpcCodec calls = session.Raid.State.Replication.Calls();
        (string Function, Dictionary<string, object?> Parameters)[] called = [.. sent[1..^1].Select(bunch => Call(calls, bunch, ArcScorches.ActorClass))];
        Assert.Equal(ground.Flames.Cast<object?>(), called.Select(call => call.Parameters[PropertyNames.Location]));
        Assert.All(called, call => Assert.Equal((ArcScorches.AddPlace, new Rotator(90, 0, 0)), (call.Function, (Rotator)call.Parameters[PropertyNames.Rotation]!)));
        Assert.Equal(Bunches.Destroyed, sent[^1].CloseReason);
        Assert.False(ground.Shows(0, last + 2));
        Assert.True(ground.Shows(1, last + 2));
    }

    [Fact]
    public void Scorched_ground_burns_who_stays_on_it()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready(2000);
        ArcLaserScorch scorch = new("/Game/BP.BP_C", BurningEffects.LaserScorch.Definition.EffectClass, 400, 5, 45);
        ((IArcSurroundings)session.Raid.Arcs).Scorch(arc, scorch, s_body, session.Member.Spawn.Location, new Double3(0, 0, 1), at);
        for (int step = 0; step < 14; step++)
        {
            Advance(session, at += Step);
        }

        Assert.Empty(session.Member.Burning.Burns);
        for (int step = 0; step < 8; step++)
        {
            Advance(session, at += Step);
        }

        Assert.Equal("fireball 0 scorched ground", Assert.Single(session.Member.Burning.Burns).Source.Name);
    }

    // A client with a Fireball on a floor some way from its player, or one too far away for the client to have it.
    private static (ScriptedPlayer Session, WorldArc Arc, double At) Ready(double away, bool hasArc = true)
    {
        Vector3D feet = new ScriptedPlayer().Member.Spawn.Location;
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))])),
            builder.AddCell("/Game/Cell", []), SyntheticMaps.At(feet.X, feet.Y, feet.Z - 10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        ScriptedPlayer session = new(collision: builder.Build());
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Fireball, feet with { X = feet.X + away, Z = feet.Z + 40 }, default)!;
        for (int step = 0; step < 20; step++)
        {
            Advance(session, at += Step);
        }

        Assert.Equal(hasArc, session.Channels.HasArc(arc.Index));
        session.Sent.Clear();
        return (session, arc, at);
    }

    private static WorldFirePatch Kill(ScriptedPlayer session, WorldArc arc)
    {
        Assert.NotNull(session.Raid.Arcs.Break(arc, "Frame_01"));
        return Assert.IsType<WorldFirePatch>(Assert.Single(session.Raid.Arcs.Fires));
    }

    private static void Advance(ScriptedPlayer session, double at)
    {
        session.Raid.Arcs.Advance(at);
        session.Service(at);
    }

    // What the actor opens with, after its ids and its place.
    private static Dictionary<string, object?> Opened(ChannelBunch bunch, WorldArc arc) =>
        Opened(bunch, ArcFirePatches.ActorClass, new Dictionary<ulong, string> { [arc.Guid] = Arcs.ActorClass });

    internal static Dictionary<string, object?> Opened(ChannelBunch bunch, string actorClass, IReadOnlyDictionary<ulong, string> objects)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        if (bunch.MustBeMapped)
        {
            MustMapGuids.Read(reader);
        }

        for (int id = 0; id < 3; id++)
        {
            NetGuid.Read(reader);
        }

        Assert.NotNull(PlayerMissileTests.Vector(reader));
        if (reader.ReadBit())
        {
            for (int axis = 0; axis < 3; axis++)
            {
                if (reader.ReadBit())
                {
                    reader.ReadBits(16);
                }
            }
        }

        Assert.Null(PlayerMissileTests.Vector(reader));
        Assert.Null(PlayerMissileTests.Vector(reader));
        ActorContentBlock block = ActorContentBlock.Read(reader);
        Assert.Equal(0, reader.Remaining);
        return new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole, HatchClasses.CollisionEnum], objects))
            .Decode(new PropertyLayout(GameReplication.Catalog, actorClass), block, swapActorRoles: false);
    }

    private static (string Function, Dictionary<string, object?> Parameters) Call(RpcCodec calls, ChannelBunch bunch, string actorClass = ArcFirePatches.ActorClass)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        ActorContentBlock block = ActorContentBlock.Read(reader);
        Assert.Equal(0, reader.Remaining);
        return calls.ReadCall(actorClass, block, RpcDirection.Multicast);
    }

    private static IReadOnlyList<ulong> Roots(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Roots;
}
