using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Raid.Tests.Quests;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The Wolfpack: how it shares its missiles out, what they hit, what clients are sent and what counts as done with a single one.</summary>
public sealed class WolfpackTests
{
    private const long Self = 42;
    private const long Other = 43;
    private const double Step = 0.05;

    // The feat of destroying three ARCs with a single one, and its goal.
    private const int Feat = 527011308;
    private const int FeatGoal = 595330427;

    private static ThrowableDefinition? Wolfpack =>
        TestGameData.Data.Items.ThrowablesByTechnicalName.GetValueOrDefault(ThrownItems.Wolfpack.TechnicalName) is { Missiles.Flight: not null } wolfpack ? wolfpack : null;

    [Fact]
    public void Each_arc_gets_a_missile_in_turn_and_a_big_one_four()
    {
        MissileScatterTarget wasp = new(3, Big: false, []);
        MissileScatterTarget bastion = new(5, Big: true, [1, 2, 7, 8, 9]);

        IReadOnlyList<ThrownMissileTarget> shared = MissileScatter.Share(12, 4, [wasp, bastion], new Random(1));

        Assert.Equal([3, 5, 5, 5, 5, 3, 5, 5, 5, 5, 3, 5], shared.Select(target => target.Arc));
        Assert.All(shared.Where(target => target.Arc == 3), target => Assert.Null(target.Part));
        int[] parts = [.. shared.Where(target => target.Arc == 5).Select(target => target.Part!.Value)];
        Assert.Equal([1, 2, 7, 8, 9], parts.Take(5).Order());
        Assert.Equal(4, parts.Skip(5).Distinct().Count());
        Assert.Empty(MissileScatter.Share(12, 4, [], new Random(1)));
    }

    [Fact]
    public void Missiles_fly_off_within_45_degrees_of_the_way_it_flew()
    {
        Random random = new(1);
        foreach (Double3 ahead in (Double3[])[new Double3(1, 0, 0), new Double3(0, 0, 1), new Double3(1, 2, -3).Normalized()])
        {
            double[] off = [.. Enumerable.Range(0, 400).Select(_ => MissileScatter.Way(ahead, random)).Select(way =>
            {
                Assert.Equal(1, way.Length(), 1e-6);
                return double.RadiansToDegrees(Math.Acos(Math.Clamp(Double3.Dot(way, ahead), -1, 1)));
            })];
            Assert.InRange(off.Max(), 40, 45.001);
            Assert.InRange(off.Average(), 19, 26);
        }
    }

    [RealDataFact]
    public void It_bursts_a_second_after_the_throw_into_missiles_that_everybody_near_sees()
    {
        ScriptedPlayer session = Ready(out double at);
        ScriptedPlayer other = new(session, Other);
        other.Possess();
        (_, at) = other.Settle(30, at);
        session.Sent.Clear();
        other.Sent.Clear();
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc near = Arc(session, Arcs.Wasp, 3000, 900);
        WorldArc far = Arc(session, Arcs.Hornet, 7000, 1200);
        WorldArc outside = Arc(session, Arcs.Wasp, 13000, 900);

        RaidGrenade thrown = Throw(session, at, 500);
        double thrownAt = at;
        Until(() => thrown.Detonated, ref at, 3, session, other);
        Assert.InRange(at - thrownAt, 1, 1.1);
        ThrownMissile[] missiles = [.. session.Raid.ThrownMissiles.All];
        Assert.Equal(12, missiles.Length);
        Assert.All(missiles, missile => Assert.Equal((false, thrown), (missile.Armed, missile.Grenade)));
        Until(() => missiles.All(missile => missile.EndedAt is not null), ref at, 30, session, other);
        Until(() => false, ref at, 1.5, session, other);

        Assert.Equal((ArcLife.Dead, ArcLife.Dead, ArcLife.Alive), (arcs.Health(near)!.Life, arcs.Health(far)!.Life, arcs.Health(outside)!.Life));
        Assert.All(missiles, missile => Assert.InRange(ArcSpeed(missile), 0, session.Raid.GameData.ThrownMissiles.WolfpackSpeed + 1));
        foreach (ScriptedPlayer client in (ScriptedPlayer[])[session, other])
        {
            int item = Assert.Single(client.Sent, bunch => bunch.Opened && session.Raid.Channels.Grenades.Contains(bunch.Channel)).Channel;
            Assert.Single(client.Sent, bunch => Is(bunch, session.Raid.GrenadeBunches.EndBunch(thrown, item)!));
            Assert.Equal(12, client.Sent.Count(bunch => bunch.Opened && session.Raid.Channels.ThrownMissiles.Contains(bunch.Channel)));
        }
    }

    [RealDataFact]
    public void Without_an_arc_in_reach_its_missiles_are_duds()
    {
        ScriptedPlayer session = Ready(out double at);
        RaidGrenade thrown = Throw(session, at, 1500);
        Until(() => thrown.Detonated, ref at, 3, session);
        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth);
        Until(() => session.Raid.ThrownMissiles.Flying.Count == 0, ref at, 31, session);

        Assert.Equal(12, session.Raid.ThrownMissiles.All.Count);
        Assert.All(session.Raid.ThrownMissiles.All, missile => Assert.Contains(missile.Ending, (ThrownMissileEnding[])[ThrownMissileEnding.Dud, ThrownMissileEnding.Gone]));
        Assert.Contains(session.Raid.ThrownMissiles.All, missile => missile.Ending == ThrownMissileEnding.Dud);
        Assert.True(session.Member.Vitals.IsFullHealth);
    }

    [RealDataFact]
    public void Its_missiles_go_for_different_parts_of_a_big_arc_and_push_it()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc queen = Arc(session, Arcs.Queen, 4000, 0);
        double whole = arcs.Health(queen)!.Health.Sum();
        RaidGrenade thrown = Throw(session, at, arcs.Pose(queen).Location.X - session.Member.Spawn.Location.X - 3000);
        Until(() => thrown.Detonated, ref at, 3, session);
        Until(() => session.Raid.ThrownMissiles.Flying.Count == 0, ref at, 31, session);

        string[] hits = [.. session.Raid.ThrownMissiles.Events.Where(line => line.Contains($"hit arc #{queen.Index} part", StringComparison.Ordinal))];
        Assert.InRange(hits.Length, 6, 12);
        Assert.True(hits.Select(line => line.Split(" part ")[1].Split(' ')[0]).Distinct().Count() > 2);
        Assert.True(arcs.Health(queen)!.Health.Sum() < whole);
    }

    [RealDataTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Three_arcs_destroyed_with_a_single_one_do_the_feat_but_not_with_two(bool single)
    {
        ScriptedPlayer session = Ready(out double at, WeaponTests.WithWeapons() with { Quests = [new AcceptedQuest(Feat, [])] });
        WorldArcs arcs = session.Raid.Arcs;

        // The far ones take the missiles much longer to reach.
        WorldArc[] wasps = single
            ? [Arc(session, Arcs.Wasp, 2500, 900), Arc(session, Arcs.Wasp, 5500, 900), Arc(session, Arcs.Wasp, 8500, 900)]
            : [Arc(session, Arcs.Wasp, 2500, 900), Arc(session, Arcs.Wasp, 5500, 900), Arc(session, Arcs.Wasp, 16000, 900)];
        _ = Throw(session, at, 500);
        if (!single)
        {
            _ = Throw(session, at, 14000);
        }

        Until(() => wasps.All(wasp => arcs.Health(wasp)!.Life == ArcLife.Dead), ref at, 30, session);
        Assert.All(wasps, wasp => Assert.Equal(ArcLife.Dead, arcs.Health(wasp)!.Life));
        Assert.Equal(single ? 3 : 2, session.Member.Quests.Amount(FeatGoal).Total);
    }

    private static double ArcSpeed(ThrownMissile missile) => Double3.From(missile.Flew).Length();

    private static ScriptedPlayer Ready(out double at, PlayerLoadout? loadout = null)
    {
        Assert.SkipWhen(Wolfpack is null, "The game data was extracted before it held how the missiles fly.");
        return RaiderFireTests.OnFloor(null, out at, loadout);
    }

    private static WorldArc Arc(ScriptedPlayer session, ArcClass kind, double beside, double above)
    {
        Vector3D spawn = session.Member.Spawn.Location;
        return session.Raid.Arcs.Spawn(kind, new Vector3D(spawn.X + beside, spawn.Y, spawn.Z + above), default)!;
    }

    private static bool Is(ChannelBunch bunch, ChannelBunch expected) => bunch.Channel == expected.Channel && bunch.Payload.AsSpan().SequenceEqual(expected.Payload);

    // Throws one straight up beside the raider, so that it bursts in the air.
    private static RaidGrenade Throw(ScriptedPlayer session, double at, double beside)
    {
        RaidWorld raid = session.Raid;
        Vector3D spawn = session.Member.Spawn.Location;
        RoundShooter thrower = new(Self, (uint)raid.State.FindPlayer(Self)!.Pawn, raid.State.FindPlayer(Self)!.AiTarget, spawn, false);
        return raid.Grenades.Throw(thrower, Wolfpack!, new Vector3D(spawn.X + beside, spawn.Y, spawn.Z + 200), new Vector3D(0, 0, 1), raid.Radius(Wolfpack!), raid.WorldSeconds(at), 0.4);
    }

    // Goes on until something happened, or for a while when it is not to.
    private static void Until(Func<bool> done, ref double at, double seconds, params ReadOnlySpan<ScriptedPlayer> players)
    {
        for (double until = at + seconds; at < until && !done();)
        {
            at += Step;
            foreach (ScriptedPlayer player in players)
            {
                player.Service(at);
            }
        }
    }
}
