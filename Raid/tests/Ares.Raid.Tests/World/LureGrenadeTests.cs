using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Lure Grenades in a raid: where they stick, which ARCs they draw, what ends them and what clients are sent.</summary>
public sealed class LureGrenadeTests
{
    private const long Self = 42;
    private const long Other = 43;
    private const double Step = 0.05;

    [RealDataFact]
    public void It_sticks_where_it_lands_draws_arcs_and_ends_fifteen_seconds_after_the_throw()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArc near = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 4000, spawn.Y, spawn.Z + 400), default)!;
        WorldArc far = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 12000, spawn.Y, spawn.Z + 400), default)!;
        RaidGrenade lure = Throw(session, ThrownItems.Lure, at, spawn with { X = spawn.X + 1800, Z = spawn.Z + 200 });
        double thrownAt = at;
        ulong component = GrenadeBunches.AiTarget(lure.Index);

        Run(session, ref at, 1);
        Assert.Same(lure, Assert.Single(session.Raid.Grenades.Lures));
        Assert.NotNull(lure.StuckAt);
        Assert.InRange(lure.Location.Z, spawn.Z - 5, spawn.Z + 30);
        Assert.Equal((component, ArcAiState.Combat), (arcs.Target(near), arcs.AiState(near).Alertness));
        Assert.Equal((0UL, ArcAiState.Idle), (arcs.Target(far), arcs.AiState(far).Alertness));

        // It stays solid, so that shots of clients hit it.
        ChannelBunch opened = Assert.Single(session.Sent, bunch => bunch.Opened && session.Raid.Channels.Grenades.Contains(bunch.Channel));
        Assert.Single(session.Sent, bunch => Is(bunch, session.Raid.GrenadeBunches.StuckBunch(lure, opened.Channel)));
        Assert.Contains(session.Sent, bunch => bunch.Payload.AsSpan().SequenceEqual(Bunches.Exports(WorldState.AiTargetExports(GrenadeBunches.Guid(lure.Index), component), [component]).Payload));

        session.Raid.Grenades.Tick(session.Raid.WorldSeconds(thrownAt) + 14.9);
        Assert.False(lure.Detonated);
        session.Raid.Grenades.Tick(session.Raid.WorldSeconds(thrownAt) + 15.1);
        Assert.True(lure.Detonated);
        at = thrownAt + 15.1;
        Run(session, ref at, 0.5);
        Assert.Empty(session.Raid.Grenades.Lures);
        Assert.NotEqual(component, arcs.Target(near));
        Assert.Contains(session.Sent, bunch => bunch.Channel == opened.Channel && bunch.CloseReason is not null);
    }

    [Fact]
    public void It_calls_as_it_is_thrown_and_every_second_after_that()
    {
        List<double> calls = [];
        int called = 0;
        WorldGrenades world = new(null, _ => Assert.Fail("A lure does not go off."), call: _ => called++);
        ThrowableDefinition definition = new(ThrownItems.Lure.TechnicalName, "BP_Item_ThrowableDecoy_C", 1001, "BP_WItem_ThrowableDecoy_C", false, 1, 2160, 0.05, true) { FuseSeconds = 15 };
        world.Throw(new RoundShooter(Self, 100, 1, default, false), definition, default, new Vector3D(1, 0, 0), 7, 0);

        for (int step = 0; step <= 64; step++)
        {
            int before = called;
            world.Tick(step * 0.25);
            calls.AddRange(Enumerable.Repeat(step * 0.25, called - before));
        }

        Assert.Equal(Enumerable.Range(0, 15).Select(second => (double)second), calls);
    }

    [RealDataFact]
    public void Shots_of_any_raider_break_it_and_so_does_an_explosion()
    {
        ScriptedPlayer session = RaiderFireTests.OnFloor(null, out double at, WeaponTests.WithWeapons());
        Vector3D spawn = session.Member.Spawn.Location;
        RaidGrenade shot = Throw(session, ThrownItems.Lure, at, spawn with { X = spawn.X + 500, Z = spawn.Z + 200 });
        RaidGrenade blasted = Throw(session, ThrownItems.Lure, at, spawn with { X = spawn.X + 4000, Z = spawn.Z + 200 });
        Run(session, ref at, 1);

        session.Raid.BulletHits.Sink!.Hit(Bullet(session, shot, at));
        Assert.InRange(shot.Health, 0, LureGrenades.Health - 1);
        for (int more = 0; more < 20 && !shot.Detonated; more++)
        {
            session.Raid.BulletHits.Sink!.Hit(Bullet(session, shot, at));
        }

        Assert.Equal((true, false), (shot.Detonated, blasted.Detonated));
        Throw(session, TestGameData.Data.Items.Throwables.First(WorldGrenades.IsStandardTimed).TechnicalName, at, blasted.Location with { X = blasted.Location.X + 100, Z = blasted.Location.Z + 50 });
        Run(session, ref at, 6);
        Assert.True(blasted.Detonated);
        Assert.InRange(blasted.DetonatedAt!.Value - blasted.ThrownAt, 0, 10);
    }

    [RealDataFact]
    public void An_arc_aims_at_the_lure_itself()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 6000, spawn.Y, spawn.Z + 400), default)!;
        RaidGrenade lure = Throw(session, ThrownItems.Lure, at, spawn with { X = spawn.X + 4500, Z = spawn.Z + 200 });

        Run(session, ref at, 14);

        ArcShotMessage[] shots = [.. arcs.FireLog(wasp).Since(0).OfType<ArcShotMessage>()];
        Assert.NotEmpty(shots);
        Assert.All(shots, shot =>
        {
            Double3 way = Double3.From(lure.Location) - Double3.From(shot.Start);
            double off = Math.Acos(Math.Clamp(Double3.Dot(way.Normalized(), Double3.From(shot.Velocity).Normalized()), -1, 1)) * 180 / Math.PI;
            Assert.InRange(off, 0, 2);
        });
    }

    [RealDataFact]
    public void An_arcs_bullets_hurt_it_when_they_meet_it_on_their_way()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D spawn = session.Member.Spawn.Location;
        RaidGrenade lure = Throw(session, ThrownItems.Lure, at, spawn with { X = spawn.X + 500, Z = spawn.Z + 200 });
        Run(session, ref at, 1);
        ArcWeapon rifle = session.Raid.GameData.ArcBuilds[Arcs.Wasp].Weapon!;
        Vector3D behind = lure.Location with { X = lure.Location.X + 300 };

        Strike(behind with { Y = behind.Y + 50 });
        Assert.Equal(LureGrenades.Health, lure.Health);
        Strike(behind);
        Assert.Equal(Math.Max(0, LureGrenades.Health - rifle.Damage.Amount), lure.Health);
        for (int more = 0; more < 30 && !lure.Detonated; more++)
        {
            Strike(behind);
        }

        Assert.True(lure.Detonated);
        return;

        // A bullet flies along the X axis and ends there.
        void Strike(Vector3D place) => arcs.BulletFlew!(rifle, place with { X = place.X - 1000 }, place);
    }

    [RealDataFact]
    public void It_sticks_to_an_arc_which_does_not_learn_whose_it_is()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 9000, spawn.Y, spawn.Z + 400), default)!;
        Vector3D centre = arcs.Bodies.First(body => body.Index == wasp.Index).Centre;
        RaidGrenade lure = Throw(session, ThrownItems.Lure, at, centre with { Z = centre.Z + 250 });

        Run(session, ref at, 1);

        Assert.Equal(wasp.Index, lure.Holder?.Arc);
        Assert.InRange(ArcRoutes.Distance(lure.Location, arcs.Pose(wasp).Location), 0, 250);
        Assert.NotEqual(session.Player.AiTarget, arcs.Target(wasp));
    }

    [RealDataFact]
    public void It_falls_past_raiders()
    {
        ScriptedPlayer session = Ready(out double at);
        ScriptedPlayer other = new(session, Other);
        other.Possess();
        Vector3D there = session.Member.Spawn.Location with { X = session.Member.Spawn.Location.X + 2000 };
        (_, at) = other.Settle(30, at, there);

        RaidGrenade lure = Throw(session, ThrownItems.Lure, at, there with { Z = there.Z + 400 });
        session.Raid.Grenades.Tick(session.Raid.WorldSeconds(at) + 1);

        Assert.NotNull(lure.StuckAt);
        Assert.Null(lure.Holder);
        Assert.InRange(lure.Location.Z, there.Z - 50, there.Z + 50);
    }

    private static ScriptedPlayer Ready(out double at) => RaiderFireTests.OnFloor(null, out at);

    private static bool Is(ChannelBunch bunch, ChannelBunch expected) => bunch.Channel == expected.Channel && bunch.Payload.AsSpan().SequenceEqual(expected.Payload);

    private static RaidGrenade Throw(ScriptedPlayer session, ThrownItem item, double at, Vector3D from) => Throw(session, item.TechnicalName, at, from);

    // Throws an item straight down from a place.
    private static RaidGrenade Throw(ScriptedPlayer session, string item, double at, Vector3D from)
    {
        RaidWorld raid = session.Raid;
        ThrowableDefinition definition = TestGameData.Data.Items.ThrowablesByTechnicalName[item];
        RoundShooter thrower = new(Self, 0, session.Player.AiTarget, session.Member.Spawn.Location, false);
        return raid.Grenades.Throw(thrower, definition, from, new Vector3D(0, 0, -1), raid.Radius(definition), raid.WorldSeconds(at));
    }

    // A rifle bullet that a client says hit a lure.
    private static BulletHit Bullet(ScriptedPlayer session, RaidGrenade lure, double at)
    {
        HitResult result = new()
        {
            BlockingHit = true,
            Location = lure.Location,
            ImpactPoint = lure.Location,
            TraceStart = lure.Location with { X = lure.Location.X - 500 },
            TraceEnd = lure.Location with { X = lure.Location.X + 500 },
        };
        return new BulletHit(Self, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.World, GrenadeBunches.Guid(lure.Index), null, result, 19000, lure.Location, at)
            .FromHand(session.Raid);
    }

    private static void Run(ScriptedPlayer session, ref double at, double seconds)
    {
        for (double until = at + seconds; at < until;)
        {
            session.Service(at += Step);
        }
    }
}
