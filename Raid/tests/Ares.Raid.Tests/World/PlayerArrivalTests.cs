using Ares.Raid.World.Enemies;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>What a client is sent about an ARC that drops in.</summary>
public sealed class PlayerArrivalTests
{
    private const double Step = 1.0 / 30;
    private const double Seconds = 5;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_trail_opens_where_the_arc_will_be_starts_at_once_and_is_destroyed_after_its_impact(bool heavy)
    {
        ArcClass arc = heavy ? Arcs.Rocketeer : Arcs.Wasp;
        (ScriptedPlayer session, double at) = Ready();
        WorldArrival arrival = session.Raid.Arcs.Announce(arc, Place(session, 2000), at, Seconds);
        double landed = arrival.LandsAt;
        while (session.Sent.All(bunch => !Trail(session, bunch)) && at < landed)
        {
            Advance(session, at += Step);
        }

        ulong archetype = ArcArrivalBunches.Archetype(arc);
        Assert.Contains(session.Sent, bunch => bunch.PackageExports && Roots(bunch).SequenceEqual([archetype]));
        ChannelBunch[] sent = [.. session.Sent.Where(bunch => Trail(session, bunch)).OrderBy(bunch => bunch.Sequence)];
        Assert.Equal(2, sent.Length);

        // The component is named before the open, whose content already fills it.
        int opened = session.Sent.IndexOf(sent[0]);
        Assert.Contains(session.Sent.Take(opened), bunch => bunch.PackageExports && Roots(bunch).SequenceEqual([arrival.Spline]));
        BitReader reader = new(sent[0].Payload, sent[0].PayloadBits);
        if (sent[0].MustBeMapped)
        {
            MustMapGuids.Read(reader);
        }

        Assert.True(sent[0].Opened);
        Assert.Equal((arrival.Guid, archetype), (NetGuid.Read(reader), NetGuid.Read(reader)));

        // The start follows it at once, with what is left of the fall.
        Assert.Equal(sent[0].Sequence + 1, sent[1].Sequence);
        BitReader start = new(sent[1].Payload, sent[1].PayloadBits);
        Assert.Equal(landed - at, ArcArrivals.StartSeconds(ActorContentBlock.Read(start)), 6);
        Assert.Equal(0, start.Remaining);

        // Then nothing until it is over.
        session.Sent.Clear();
        while (session.Channels.ArrivalChannelsInUse > 0 && at < landed + 3)
        {
            Advance(session, at += Step);
        }

        ChannelBunch close = Assert.Single(session.Sent, bunch => Trail(session, bunch));
        Assert.Equal(Bunches.Destroyed, close.CloseReason);
        Assert.InRange(at - landed, ArcArrivals.SecondsAfterImpact, ArcArrivals.SecondsAfterImpact + 0.2);
        Assert.Empty(session.Raid.Arcs.Arrivals);
    }

    [Fact]
    public void A_trail_too_far_away_or_already_down_is_not_sent()
    {
        (ScriptedPlayer session, double at) = Ready();
        session.Raid.Arcs.Announce(Arcs.Wasp, Place(session, Arcs.Wasp.NetCullDistance + 5000), at, Seconds);
        session.Raid.Arcs.Announce(Arcs.Wasp, Place(session, 2000), at, 0);
        Advance(session, at + Step);

        Assert.Equal(0, session.Channels.ArrivalChannelsInUse);
    }

    [Fact]
    public void Despawning_the_arcs_takes_a_falling_trail_away()
    {
        (ScriptedPlayer session, double at) = Ready();
        session.Raid.Arcs.Announce(Arcs.Wasp, Place(session, 2000), at, Seconds);
        for (int step = 0; step < 10; step++)
        {
            Advance(session, at += Step);
        }

        Assert.Equal(1, session.Channels.ArrivalChannelsInUse);
        session.Raid.Arcs.DespawnAll();
        for (int step = 0; step < 10; step++)
        {
            Advance(session, at += Step);
        }

        Assert.Equal(0, session.Channels.ArrivalChannelsInUse);
    }

    private static (ScriptedPlayer Session, double At) Ready()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        session.Sent.Clear();
        return (session, at);
    }

    private static Vector3D Place(ScriptedPlayer session, double away)
    {
        Vector3D feet = session.Member.Spawn.Location;
        return feet with { X = feet.X + away };
    }

    private static void Advance(ScriptedPlayer session, double at)
    {
        session.Raid.Arcs.Advance(at);
        session.Service(at);
    }

    private static bool Trail(ScriptedPlayer session, ChannelBunch bunch) => session.Raid.Channels.Arrivals.Contains(bunch.Channel);

    private static IReadOnlyList<ulong> Roots(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Roots;
}
