using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Raid.Tests.Quests;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The Seeker Grenade: which ARC its missile goes for, what it does there and what clients are sent.</summary>
public sealed class SeekerGrenadeTests
{
    private const long Self = 42;
    private const long Other = 43;
    private const long Late = 44;
    private const double Step = 0.05;

    private static ThrowableDefinition? Seeker =>
        TestGameData.Data.Items.ThrowablesByTechnicalName.GetValueOrDefault(ThrownItems.Seeker.TechnicalName) is { Missiles.Seeking: not null } seeker ? seeker : null;

    [RealDataFact]
    public void It_sends_a_missile_at_an_arc_near_it_which_everybody_near_sees_hit()
    {
        ScriptedPlayer session = Ready(out double at);
        ScriptedPlayer other = new(session, Other);
        other.Possess();
        (_, at) = other.Settle(30, at);
        session.Sent.Clear();
        other.Sent.Clear();
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc wasp = Arc(session, Arcs.Wasp, 3000, 900);
        RaidGrenade thrown = Throw(session, at, 500);
        double thrownAt = at;
        ThrownMissile missile = UntilMissile(ref at, session, other);
        Assert.InRange(at - thrownAt, 0.6, 0.75);
        Assert.Equal((thrown, false), (missile.Grenade, thrown.Detonated));
        Until(() => missile.EndedAt is not null, ref at, 4, session, other);
        Assert.Equal(ArcLife.Dead, arcs.Health(wasp)!.Life);
        Until(() => false, ref at, 1.5, session, other);

        Assert.Equal((ThrownMissileEnding.Exploded, true, true), (missile.Ending, missile.Armed, thrown.Detonated));
        Assert.Equal([missile], session.Raid.ThrownMissiles.All);
        Assert.Contains($"hit arc #{wasp.Index}", Assert.Single(session.Raid.ThrownMissiles.Events), StringComparison.Ordinal);
        foreach (ScriptedPlayer client in (ScriptedPlayer[])[session, other])
        {
            int item = Assert.Single(client.Sent, bunch => bunch.Opened && session.Raid.Channels.Grenades.Contains(bunch.Channel)).Channel;
            Assert.Single(client.Sent, bunch => Is(bunch, session.Raid.GrenadeBunches.SearchBunch(thrown, item)!));
            int channel = Assert.Single(client.Sent, bunch => bunch.Opened && session.Raid.Channels.ThrownMissiles.Contains(bunch.Channel)).Channel;
            Assert.Single(client.Sent, bunch => Is(bunch, session.Raid.ThrownMissileBunches.HitBunch(missile, channel)));
            Assert.Single(client.Sent, bunch => bunch.Channel == channel && bunch.CloseReason is not null);
        }
    }

    [RealDataFact]
    public void Its_missile_hits_an_arc_that_moves()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc wasp = Arc(session, Arcs.Wasp, 4500, 900);
        Assert.True(arcs.ForceAlertness(wasp, new ArcForcedAlertness(ArcAiState.Combat, session.Player.AiTarget)));
        Until(() => Distance(arcs.Pose(wasp).Velocity, default) > 400, ref at, 15, session);

        Vector3D spawn = session.Member.Spawn.Location;
        Vector3D below = arcs.Pose(wasp).Location with { Z = spawn.Z + 300 };
        _ = Throw(session, at, below.X - spawn.X, below.Y - spawn.Y);
        ThrownMissile missile = UntilMissile(ref at, session);
        Vector3D before = arcs.Pose(wasp).Location;
        Until(() => missile.EndedAt is not null, ref at, 4, session);

        Assert.Contains($"hit arc #{wasp.Index}", Assert.Single(session.Raid.ThrownMissiles.Events), StringComparison.Ordinal);
        Assert.True(Distance(before, arcs.Pose(wasp).Location) > 50);
    }

    [RealDataFact]
    public void An_arc_it_hurts_goes_after_its_thrower()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc queen = Arc(session, Arcs.Queen, 4000, 0);
        double whole = arcs.Health(queen)!.Health.Sum();
        _ = Throw(session, at, arcs.Pose(queen).Location.X - session.Member.Spawn.Location.X - 3000);
        ThrownMissile missile = UntilMissile(ref at, session);
        Until(() => missile.EndedAt is not null, ref at, 4, session);
        Until(() => false, ref at, 0.2, session);

        Assert.Contains($"hit arc #{queen.Index} part", Assert.Single(session.Raid.ThrownMissiles.Events), StringComparison.Ordinal);
        Assert.True(arcs.Health(queen)!.Health.Sum() < whole);
        Assert.Equal(session.Player.AiTarget, arcs.Perception(queen).Target);
    }

    [RealDataFact]
    public void It_goes_for_the_nearest_arc_of_those_near_it()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArc far = Arc(session, Arcs.Wasp, 4000, 900);
        WorldArc near = Arc(session, Arcs.Wasp, -2500, 900);
        WorldArc outside = Arc(session, Arcs.Wasp, 9000, 900);

        RaidGrenade thrown = Throw(session, at, 300);
        ThrownMissile missile = UntilMissile(ref at, session);
        Until(() => missile.EndedAt is not null, ref at, 4, session);

        Assert.Equal([far.Index, near.Index], thrown.Found.Order());
        Assert.DoesNotContain(outside.Index, thrown.Found);
        Assert.Contains($"hit arc #{near.Index}", Assert.Single(session.Raid.ThrownMissiles.Events), StringComparison.Ordinal);
    }

    [RealDataFact]
    public void Without_an_arc_near_it_it_gives_up_after_three_seconds()
    {
        ScriptedPlayer session = Ready(out double at);
        RaidGrenade thrown = Throw(session, at, 500);
        double start = at;
        Until(() => thrown.GaveUpAt is not null, ref at, 4, session);
        Assert.InRange(at - start, 2.95, 3.1);
        Until(() => thrown.Detonated, ref at, 1, session);
        Assert.InRange(at - start, 3.45, 3.65);
        Until(() => false, ref at, 1, session);

        Assert.Empty(session.Raid.ThrownMissiles.All);
        int channel = Assert.Single(session.Sent, bunch => bunch.Opened && session.Raid.Channels.Grenades.Contains(bunch.Channel)).Channel;
        Assert.Single(session.Sent, bunch => Is(bunch, session.Raid.GrenadeBunches.SearchBunch(thrown, channel)!));
        Assert.Single(session.Sent, bunch => bunch.Channel == channel && bunch.CloseReason is not null);
    }

    [RealDataFact]
    public void A_missile_without_a_target_is_a_dud()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc wasp = Arc(session, Arcs.Wasp, 3000, 900);
        RaidGrenade thrown = Throw(session, at, 300);
        Until(() => thrown.FoundAt is not null, ref at, 1, session);
        Assert.True(arcs.Kill(wasp));
        ThrownMissile missile = UntilMissile(ref at, session);
        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth);
        Until(() => missile.EndedAt is not null, ref at, 5, session);
        Until(() => false, ref at, 1, session);

        Assert.Equal((ThrownMissileEnding.Dud, false), (missile.Ending, missile.Armed));
        Assert.True(session.Member.Vitals.IsFullHealth);
        int channel = Assert.Single(session.Sent, bunch => bunch.Opened && session.Raid.Channels.ThrownMissiles.Contains(bunch.Channel)).Channel;
        Assert.Single(session.Sent, bunch => Is(bunch, session.Raid.ThrownMissileBunches.HitBunch(missile, channel)));
    }

    [RealDataFact]
    public void A_raider_who_joins_while_the_missile_flies_sees_it_too()
    {
        ScriptedPlayer session = Ready(out double at);
        _ = Arc(session, Arcs.Wasp, 4900, 900);
        _ = Throw(session, at, 50);
        ThrownMissile missile = UntilMissile(ref at, session);
        ScriptedPlayer late = new(session, Late);
        late.Possess();
        (_, at) = late.Settle(30, at);
        Until(() => missile.EndedAt is not null, ref at, 4, session, late);
        Until(() => false, ref at, 1, session, late);

        int channel = Assert.Single(late.Sent, bunch => bunch.Opened && session.Raid.Channels.ThrownMissiles.Contains(bunch.Channel)).Channel;
        Assert.Single(late.Sent, bunch => Is(bunch, session.Raid.ThrownMissileBunches.HitBunch(missile, channel)));
    }

    [RealDataFact]
    public void Its_explosion_hurts_raiders_near_it_and_its_thrower_too()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArc wasp = Arc(session, Arcs.Wasp, 100, 250);
        _ = Throw(session, at, 1500);
        ThrownMissile missile = UntilMissile(ref at, session);
        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth);
        Until(() => missile.EndedAt is not null, ref at, 4, session);

        Assert.Equal(ThrownMissileEnding.Exploded, missile.Ending);
        Assert.NotNull(wasp);
        Assert.False(session.Member.Vitals.IsFullHealth);
    }

    /// <summary>"Sparks Fly": destroy a Hornet with any grenade.</summary>
    [RealDataFact]
    public void A_hornet_it_destroys_counts_for_a_quest_that_asks_for_a_grenade()
    {
        ScriptedPlayer session = Ready(out double at, WeaponTests.WithWeapons() with { Quests = [new AcceptedQuest(370879218, [])] });
        WorldArc hornet = Arc(session, Arcs.Hornet, 3000, 900);
        _ = Throw(session, at, 500);
        ThrownMissile missile = UntilMissile(ref at, session);
        Until(() => missile.EndedAt is not null, ref at, 4, session);

        Assert.Equal(ArcLife.Dead, session.Raid.Arcs.Health(hornet)!.Life);
        Assert.Equal(1, session.Member.Quests.Amount(142010260).Total);
    }

    [RealDataFact]
    public void The_dome_of_an_arc_that_stops_what_raiders_throw_takes_its_missile()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc vaporizer = Arc(session, Arcs.Vaporizer, 3500, 900);
        Assert.True(arcs.ForceAlertness(vaporizer, new ArcForcedAlertness(ArcAiState.Combat, session.Player.AiTarget)));
        Until(() => false, ref at, 2, session);
        double whole = arcs.Health(vaporizer)!.Health.Sum();
        Vector3D spawn = session.Member.Spawn.Location;
        Vector3D there = arcs.Pose(vaporizer).Location;
        _ = Throw(session, at, there.X - spawn.X - 1500, there.Y - spawn.Y);
        ThrownMissile missile = UntilMissile(ref at, session);
        Until(() => missile.EndedAt is not null, ref at, 4, session);

        Assert.Equal(ThrownMissileEnding.Gone, missile.Ending);
        Assert.Equal(whole, arcs.Health(vaporizer)!.Health.Sum());
        Assert.Contains("shield dome", Assert.Single(session.Raid.ThrownMissiles.Events), StringComparison.Ordinal);
    }

    private static ScriptedPlayer Ready(out double at, PlayerLoadout? loadout = null)
    {
        Assert.SkipWhen(Seeker is null, "The game data was extracted before it held how the missile flies.");
        return RaiderFireTests.OnFloor(null, out at, loadout);
    }

    private static WorldArc Arc(ScriptedPlayer session, ArcClass kind, double beside, double above)
    {
        Vector3D spawn = session.Member.Spawn.Location;
        return session.Raid.Arcs.Spawn(kind, new Vector3D(spawn.X + beside, spawn.Y, spawn.Z + above), default)!;
    }

    private static bool Is(ChannelBunch bunch, ChannelBunch expected) => bunch.Channel == expected.Channel && bunch.Payload.AsSpan().SequenceEqual(expected.Payload);

    private static double Distance(Vector3D a, Vector3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    // Throws one straight up beside the raider, so that it is in the air when its missile leaves.
    private static RaidGrenade Throw(ScriptedPlayer session, double at, double beside, double aside = 0)
    {
        RaidWorld raid = session.Raid;
        Vector3D spawn = session.Member.Spawn.Location;
        RoundShooter thrower = new(Self, (uint)raid.State.FindPlayer(Self)!.Pawn, raid.State.FindPlayer(Self)!.AiTarget, spawn, false);
        return raid.Grenades.Throw(thrower, Seeker!, new Vector3D(spawn.X + beside, spawn.Y + aside, spawn.Z + 200), new Vector3D(0, 0, 1), raid.Radius(Seeker!), raid.WorldSeconds(at), 0.3);
    }

    private static ThrownMissile UntilMissile(ref double at, params ReadOnlySpan<ScriptedPlayer> players)
    {
        RaidWorld raid = players[0].Raid;
        Until(() => raid.ThrownMissiles.All.Count > 0, ref at, 4, players);
        return Assert.Single(raid.ThrownMissiles.All);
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
