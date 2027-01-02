using System.Globalization;
using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Abilities.Hazards;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>What a client is sent about the mines, the pods and the seekers of a Turbine.</summary>
public sealed class PlayerArcHazardTests
{
    private const double Step = 1.0 / 30;
    private const int Seekers = 4;

    [Fact]
    public void A_client_sees_a_pod_burst_into_seekers_whose_trails_grow_and_light_up()
    {
        (ScriptedPlayer session, WorldArc arc, double at) = Ready();
        ArcTrailStrike strike = TestGameData.Data.ArcHazards.ByClass[Arcs.Turbine.Class.Class].Strike!;
        Vector3D head = session.Raid.Arcs.Pose(arc).Location;
        IArcSurroundings world = session.Raid.Arcs;
        world.ThrowPod(arc, strike, head, new Vector3D(0, 0, strike.PodSpeed), 0, head with { X = head.X + 6000, Z = head.Z - 2000 }, at);
        WorldArcHazard pod = Assert.Single(session.Raid.Arcs.Hazards);

        // The pod opens as an actor of its own class, thrown up, and ends with the reason that it burst.
        ChannelBunch[] sent = Advance(session, ref at, strike.BurstSeconds + 0.2);
        ActorSpawnSeen opened = Opened(sent, pod.Guid);
        Assert.Equal(session.Raid.ArcProjectiles.Default(strike.PodClass), opened.Archetype);
        (string call, Dictionary<string, object?> parameters) = Calls(session, sent, opened.Channel, pod.ActorClass).Single();
        Assert.Equal(ArcGrenades.Destroy, call);
        Assert.Equal(ArcGrenades.Burst, Convert.ToUInt64(parameters[PropertyNames.DestructionTriggerType], CultureInfo.InvariantCulture));

        // Each seeker opens with its first point, not lit.
        ArcSeekerItem[] seekers = [.. session.Raid.Arcs.Hazards.OfType<ArcSeekerItem>()];
        Assert.Equal(Seekers, seekers.Length);
        Assert.Equal(Seekers, seekers.Select(seeker => Opened(sent, seeker.Guid).Channel).Distinct().Count());

        // Its trail grows on the way, and the points and the time of the lightning come reliably in the end.
        int channel = Opened(sent, seekers[0].Guid).Channel;
        sent = Advance(session, ref at, strike.Seeker.IgnitionSeconds + 0.2);
        ChannelBunch[] own = [.. sent.Where(bunch => bunch.Channel == channel)];
        Assert.Contains(own, bunch => bunch.Sequence is null);
        ChannelBunch lit = own.Last(bunch => bunch.Sequence is not null && bunch.CloseReason is null);
        Dictionary<string, object?> values = PlayerShellTests.Values(ActorContentBlock.Read(Reader(lit)), arc, ClassPaths.TrailblazerWorldItem);
        Assert.Equal(seekers[0].Trail.Count, Assert.IsType<object?[]>(values[ArcWorldHazards.TrailPoints]).Length);
        Assert.Equal(session.Raid.WorldSeconds(seekers[0].IgnitedAt!.Value), Convert.ToDouble(values[ArcWorldHazards.IgnitionTime], CultureInfo.InvariantCulture), 0.01);

        // All of it goes away.
        _ = Advance(session, ref at, 8);
        Assert.Empty(session.Raid.Arcs.Hazards);
        Assert.Equal(0, session.Channels.ArcHazardChannelsInUse);
    }

    [Fact]
    public void A_client_is_told_how_much_a_mine_feels_before_it_blows_up()
    {
        Vector3D feet = new ScriptedPlayer().Member.Spawn.Location;
        (ScriptedPlayer session, WorldArc arc, double at) = Ready(TurbineFight.Ground(feet with { Z = feet.Z - 92 }));
        ArcMineLayer layer = TestGameData.Data.ArcHazards.ByClass[Arcs.Turbine.Class.Class].Mines!;
        IArcSurroundings world = session.Raid.Arcs;
        Assert.NotNull(world.LayMine(arc, layer, session.Raid.Arcs.Pose(arc).Location, new Vector3(300, 0, -2000), at));
        ChannelBunch[] sent = Advance(session, ref at, 3);
        ArcMineItem mine = Assert.IsType<ArcMineItem>(Assert.Single(session.Raid.Arcs.Hazards));
        ActorSpawnSeen opened = Opened(sent, mine.Guid);
        Assert.Equal(session.Raid.ArcProjectiles.Default(layer.MineClass), opened.Archetype);
        Assert.Equal(1, session.Channels.ArcHazardChannelsInUse);

        // Nobody moves near it, so nothing more is sent; a hit blows it up.
        Assert.DoesNotContain(sent, bunch => bunch.Channel == opened.Channel && bunch.Sequence is null);
        mine.Hit(layer.Mine.Health);
        sent = [.. Advance(session, ref at, 1).Where(bunch => bunch.Channel == opened.Channel)];
        StableSubobjectContent felt = StableSubobjectContent.Read(Reader(sent[0]));
        Assert.Equal(mine.Component, felt.Guid);
        Dictionary<string, object?> values = new PropertyCodec(new ValueCodec(GameReplication.Catalog, [ArcWorldHazards.MineStateEnum]))
            .Decode(new PropertyLayout(GameReplication.Catalog, ArcWorldHazards.MineSensorClass), felt.Content);
        Assert.Equal((ulong)ArcMineState.High, Convert.ToUInt64(values[PropertyNames.MotionDetectionState], CultureInfo.InvariantCulture));
        Assert.Equal(ArcGrenades.Destroy, Calls(session, sent[1..], opened.Channel, mine.ActorClass).Single().Function);
        Assert.NotNull(sent[^1].CloseReason);
        Assert.Equal(0, session.Channels.ArcHazardChannelsInUse);
    }

    private sealed record ActorSpawnSeen(int Channel, ulong Archetype);

    private static (ScriptedPlayer Session, WorldArc Arc, double At) Ready(MapCollision? ground = null)
    {
        Assert.SkipUnless(TestGameData.Raid.ArcBuilds.ContainsKey(Arcs.Turbine), "The game data was extracted before it had the Turbine");
        ScriptedPlayer session = new(collision: ground);
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        Vector3D feet = session.Member.Spawn.Location;
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Turbine, feet with { Z = feet.Z + 3000 }, default)!;
        for (int step = 0; step < 40; step++)
        {
            session.Service(at += 0.1);
        }

        Assert.True(session.Channels.HasArc(arc.Index));
        session.Sent.Clear();
        return (session, arc, at);
    }

    private static ChannelBunch[] Advance(ScriptedPlayer session, ref double at, double seconds)
    {
        session.Sent.Clear();
        for (double end = at + seconds; at < end;)
        {
            session.Raid.Arcs.Advance(at += Step);
            session.Service(at);
        }

        return [.. session.Sent];
    }

    private static ActorSpawnSeen Opened(ChannelBunch[] sent, ulong guid) =>
        sent.Where(bunch => bunch is { Opened: true, PackageExports: false }).Select(bunch =>
        {
            BitReader reader = Reader(bunch);
            if (bunch.MustBeMapped)
            {
                MustMapGuids.Read(reader);
            }

            return (Guid: NetGuid.Read(reader), Seen: new ActorSpawnSeen(bunch.Channel, NetGuid.Read(reader)));
        }).Single(opened => opened.Guid == guid).Seen;

    // The calls on an actor's channel, its updates left out.
    private static IEnumerable<(string Function, Dictionary<string, object?> Parameters)> Calls(ScriptedPlayer session, ChannelBunch[] sent, int channel, string actorClass) =>
        sent.Where(bunch => bunch.Channel == channel && bunch is { Opened: false, Sequence: not null, CloseReason: null })
            .Select(bunch => session.Raid.State.Replication.Calls().ReadCall(actorClass, ActorContentBlock.Read(Reader(bunch)), RpcDirection.Multicast));

    private static BitReader Reader(ChannelBunch bunch) => new(bunch.Payload, bunch.PayloadBits);
}
