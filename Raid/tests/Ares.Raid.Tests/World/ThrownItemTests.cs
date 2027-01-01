using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Throwables with a class of their own: when they go off, what they do and what clients are sent.</summary>
public sealed class ThrownItemTests
{
    private const long Self = 42;
    private const long Other = 43;
    private const long Late = 44;
    private const double Step = 0.05;

    private static readonly ThrowableDefinition s_snapBlast = new(ThrownItems.SnapBlast.TechnicalName, "BP_Item_BasicStickyGrenade_C", 1001,
        "BP_WItem_BasicStickyGrenade_C", false, 1, 2160, 0.05, true);

    [RealDataFact]
    public void A_gas_grenade_turns_into_a_cloud_where_it_hits_and_everyone_near_sees_and_breathes_it()
    {
        ScriptedPlayer session = Ready(out double at);
        ScriptedPlayer other = new(session, Other);
        other.Possess();
        (_, at) = other.Settle(30, at);
        session.Sent.Clear();
        other.Sent.Clear();
        RaidGrenade thrown = ThrowDown(session, ThrownItems.GasGrenade, at, beside: 500);
        Assert.False(thrown.Detonated);

        Run(session, other, ref at, 2);

        Assert.True(thrown.Detonated);
        RaidGasCloud cloud = Assert.Single(session.Raid.Gas.Live);
        Assert.Equal((GasClouds.GasGrenade, thrown.Location with { Z = thrown.Location.Z + 50 }), (cloud.Kind, cloud.Location));
        Assert.True(session.Channels.MovementLoad.Gassed);

        foreach (ScriptedPlayer client in (ScriptedPlayer[])[session, other])
        {
            ChannelBunch flying = Assert.Single(client.Sent, bunch => bunch.Opened && session.Raid.Channels.Grenades.Contains(bunch.Channel));
            Assert.Contains(client.Sent, bunch => bunch.Channel == flying.Channel && bunch.CloseReason is not null);
            Assert.Single(client.Sent, bunch => bunch.Opened && session.Raid.Channels.GasClouds.Contains(bunch.Channel));
        }
    }

    public static TheoryData<string, string, double, double> Smokes => new()
    {
        { ThrownItems.Smoke.TechnicalName, GameNames.GasClouds.SmokeGrenade, 350, 20 },
        { ThrownItems.SmallSmoke.TechnicalName, GameNames.GasClouds.SmallSmokeGrenade, 250, 6 },
    };

    [RealDataTheory]
    [MemberData(nameof(Smokes))]
    public void A_smoke_grenade_hides_raiders_from_arcs_in_its_cloud_which_latecomers_see_too(string item, string cloudClass, double radius, double seconds)
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D spawn = session.Member.Spawn.Location;

        // A raider stands where no bush hides them from a Wasp, for as long as it takes to be seen as well as anybody.
        ArcSightProfile sight = ArcAiStates.Wasp.Sight;
        SightLines lines = new(null, arcs.SightBlockers);
        Vector3D stands = Enumerable.Range(1, 30).Select(step => spawn with { X = spawn.X + (step * 500) })
            .First(feet => lines.Clearness(Eye(feet), feet with { Z = feet.Z + sight.StandingHeight }, sight.ConcealmentLength) >= 1);
        ScriptedPlayer hidden = new(session, Other);
        hidden.Possess();
        (_, at) = hidden.Settle(30, at, stands);
        at += sight.Visibility.SpawnRampSeconds;
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, Eye(stands), default)!;
        arcs.Provoke(wasp, hidden.Player.AiTarget, stands, at);
        Run(session, hidden, ref at, 0.5);
        Assert.True(arcs.Perception(wasp).TargetVisible);

        RaidGrenade thrown = ThrowDown(session, ThrownItems.Of(item)!, at, beside: stands.X - spawn.X + 50);
        while (!thrown.Detonated)
        {
            session.Service(at += Step);
        }

        RaidGasCloud cloud = Assert.Single(session.Raid.Gas.Live);
        double opened = at;
        Assert.Equal((cloudClass, radius, thrown.Location), (cloud.Kind.CloudClass, cloud.Kind.Radius, cloud.Location));
        Run(session, hidden, ref at, 0.25);
        Assert.False(arcs.Perception(wasp).TargetVisible);

        ScriptedPlayer late = new(session, Late);
        late.Possess();
        (_, at) = late.Settle(30, at, stands);
        Run(session, late, ref at, 1);
        Assert.Single(late.Sent, bunch => bunch.Opened && session.Raid.Channels.GasClouds.Contains(bunch.Channel));
        Assert.False(hidden.Channels.MovementLoad.Gassed);
        while (at < opened + seconds - 0.5)
        {
            session.Service(at += Step);
        }

        Assert.Single(session.Raid.Gas.Live);
        session.Service(opened + seconds + 0.5);
        Assert.Empty(session.Raid.Gas.Live);
        return;

        static Vector3D Eye(Vector3D feet) => new(feet.X - 1500, feet.Y, feet.Z + 400);
    }

    [RealDataFact]
    public void A_blaze_grenade_sets_fire_to_where_it_hits_which_burns_raiders_and_arcs_for_its_thrower()
    {
        ScriptedPlayer session = Ready(out double at);
        ScriptedPlayer other = new(session, Other);
        other.Possess();
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D there = session.Member.Spawn.Location with { X = session.Member.Spawn.Location.X + 3000 };
        (_, at) = other.Settle(30, at, there);
        at += SpawnInEffect.Seconds;
        WorldArc tick = arcs.Spawn(Arcs.Tick, there with { Y = there.Y + 60, Z = there.Z + 10 }, default)!;
        Run(session, other, ref at, 0.5);
        double whole = arcs.Health(tick)!.Health.Sum();
        RaidGrenade thrown = ThrowDown(session, ThrownItems.Blaze, at, beside: 3100);

        Run(session, other, ref at, 1);

        Assert.True(thrown.Detonated);
        WorldFirePatch fire = Assert.Single(arcs.Fires.OfType<WorldFirePatch>());
        Assert.Equal((thrown.Definition.Leaves, ThrownItems.Blaze.TechnicalName, Self), (fire.Definition.FireClass, fire.Raider!.Item, fire.Raider.By.Id));
        Assert.Single(other.Sent, bunch => bunch.Opened && session.Raid.Channels.FirePatches.Contains(bunch.Channel));
        Run(session, other, ref at, 2);
        Assert.True(arcs.Health(tick)!.Health.Sum() < whole);
        BurnSource source = Assert.Single(other.Member.Burning.Burns).Source;
        Assert.Equal((ThrownItems.Blaze.TechnicalName, Self), (source.Shown.Item, source.Attacker));
    }

    [RealDataTheory]
    [InlineData(0.9, true)]
    [InlineData(1.1, false)]
    public void Arcs_hear_a_grenade_open_from_a_third_as_far_as_a_gun(double share, bool heard)
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D spawn = session.Member.Spawn.Location;
        double reach = ArcAiStates.Wasp.Hearing.GunshotRange * GunshotLoudness.Reach(GameNames.DetonationTags.Air);
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + (reach * share), spawn.Y, spawn.Z + 300), default)!;
        RaidGrenade thrown = ThrowDown(session, ThrownItems.GasGrenade, at, beside: 0);
        while (!thrown.Detonated)
        {
            session.Service(at += Step);
        }

        session.Service(at + Step);
        Assert.Equal(heard, arcs.AlertnessEvents.Any(entry => entry.Arc == wasp.Index && entry.Change.Cause.Sense == ArcSense.WorldNoise));
    }

    [Fact]
    public void A_sticky_grenade_goes_along_with_what_it_met_and_goes_off_a_while_after_the_touch()
    {
        // Where what it sticks to is; nothing once it is gone.
        Queue<double> holder = new([500]);
        List<RaidGrenade> gone = [];
        WorldGrenades world = new(null, gone.Add,
            stick: (_, to, _) => to.X >= 500 ? new StuckTo(new Vector3D(500, 0, 0), () => holder.TryPeek(out double x) ? new Vector3D(x, 0, 0) : null) : null);
        RaidGrenade thrown = world.Throw(new RoundShooter(Self, 100, 1, default, false), s_snapBlast, default, new Vector3D(1, 0, 0), 7, 0);

        world.Tick(0.2);
        Assert.Null(thrown.StuckAt);
        world.Tick(1);
        double touched = Assert.NotNull(thrown.StuckAt);
        Assert.InRange(touched, 500 / 2160.0, 0.3);
        Assert.Equal((500.0, default(Vector3D)), (thrown.Location.X, thrown.Velocity));

        holder.Enqueue(900);
        holder.Dequeue();
        world.Tick(2);
        Assert.Equal(900, thrown.Location.X);
        holder.Clear();
        world.Tick(touched + 2.99);
        Assert.Equal(900, thrown.Location.X);
        Assert.Empty(gone);
        world.Tick(touched + 3.01);
        Assert.Same(thrown, Assert.Single(gone));
    }

    [Fact]
    public void A_sticky_grenade_that_touches_nothing_is_gone_after_a_while()
    {
        List<RaidGrenade> gone = [];
        WorldGrenades world = new(null, gone.Add);
        RaidGrenade thrown = world.Throw(new RoundShooter(Self, 100, 1, default, false), s_snapBlast, default, new Vector3D(1, 0, 0), 7, 0);

        world.Tick(WorldGrenades.MaxFlightSeconds + 0.1);

        Assert.Equal((true, 0), (thrown.Expired, gone.Count));
    }

    [RealDataFact]
    public void A_snap_blast_grenade_sticks_to_the_ground_counts_down_for_everyone_near_and_hurts_its_thrower()
    {
        ScriptedPlayer session = Ready(out double at);
        ScriptedPlayer other = new(session, Other);
        other.Possess();
        (_, at) = other.Settle(30, at);
        RaidGrenade thrown = ThrowDown(session, ThrownItems.SnapBlast, at, beside: 300);

        Run(session, other, ref at, 1);
        Assert.NotNull(thrown.StuckAt);
        Vector3D rests = thrown.Location;
        Assert.False(thrown.Detonated);
        Assert.True(session.Member.Vitals.IsFullHealth);

        Run(session, other, ref at, 4);
        Assert.Equal((true, rests), (thrown.Detonated, thrown.Location));
        Assert.False(session.Member.Vitals.IsFullHealth);
        foreach (ScriptedPlayer client in (ScriptedPlayer[])[session, other])
        {
            int channel = Assert.Single(client.Sent, bunch => bunch.Opened && session.Raid.Channels.Grenades.Contains(bunch.Channel)).Channel;
            Assert.Single(client.Sent, bunch => Is(bunch, session.Raid.GrenadeBunches.StuckBunch(thrown, channel)));
            Assert.Single(client.Sent, bunch => Is(bunch, session.Raid.GrenadeBunches.CountdownBunch(thrown, channel)!));
            Assert.Single(client.Sent, bunch => Is(bunch, session.Raid.GrenadeBunches.EndBunch(thrown, channel)!));
        }
    }

    [RealDataFact]
    public void A_snap_blast_grenade_sticks_to_an_arc_goes_along_with_it_and_hurts_it()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 1500, spawn.Y, spawn.Z + 400), default)!;
        double whole = arcs.Health(wasp)!.Health.Sum();
        Vector3D centre = arcs.Bodies.First(body => body.Index == wasp.Index).Centre;
        RaidGrenade thrown = Throw(session, ThrownItems.SnapBlast, at, centre with { Z = centre.Z + 250 });

        double until = at + 1;
        while (thrown.StuckAt is null && at < until)
        {
            session.Service(at += Step);
        }

        Assert.NotNull(thrown.StuckAt);
        Assert.Equal(session.Player.AiTarget, arcs.Perception(wasp).Target);
        double apart = Distance(thrown.Location, arcs.Pose(wasp).Location);
        Assert.InRange(apart, 0, 250);
        while (at < until + 1)
        {
            session.Service(at += Step);
            Assert.Equal(apart, Distance(thrown.Location, arcs.Pose(wasp).Location), 0);
        }

        while (!thrown.Detonated && at < until + 5)
        {
            session.Service(at += Step);
        }

        Assert.True(thrown.Detonated);
        Assert.True(arcs.Health(wasp)!.Health.Sum() < whole);
    }

    [RealDataTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_snap_blast_grenade_sticks_to_raiders_of_other_squads_only(bool squad)
    {
        ScriptedPlayer session = RaiderFireTests.OnFloor(squad ? [Self, Other] : null, out double at);
        ScriptedPlayer other = squad ? new ScriptedPlayer(session, Other, reserved: true) : new ScriptedPlayer(session, Other);
        other.Possess();
        Vector3D there = session.Member.Spawn.Location with { X = session.Member.Spawn.Location.X + 2000 };
        (_, at) = other.Settle(30, at, there);

        RaidGrenade thrown = Throw(session, ThrownItems.SnapBlast, at, there with { Z = there.Z + 400 });
        session.Raid.Grenades.Tick(session.Raid.WorldSeconds(at) + 1);

        Assert.NotNull(thrown.StuckAt);
        Assert.Equal((squad, squad), (thrown.Holder is null, thrown.Location.Z < there.Z + 100));
    }

    [RealDataFact]
    public void A_snap_blast_grenade_on_a_raider_turns_with_them()
    {
        ScriptedPlayer session = Ready(out double at);
        ScriptedPlayer other = new(session, Other);
        other.Possess();
        Vector3D there = session.Member.Spawn.Location with { X = session.Member.Spawn.Location.X + 2000 };
        (_, at) = other.Settle(30, at, there);
        PlayerMotion motion = other.Member.Motion!;
        Assert.InRange(Distance(there, motion.Motion.Position), 0, 5);
        RaidGrenade thrown = Throw(session, ThrownItems.SnapBlast, at, there with { X = there.X + 20, Z = there.Z + 400 });
        double world = session.Raid.WorldSeconds(at);
        session.Raid.Grenades.Tick(world + 1);
        Assert.NotNull(thrown.Holder);
        double beside = thrown.Location.X - motion.Motion.Position.X;
        Assert.InRange(beside, 10, 30);

        other.Member.Publish(motion with { Motion = motion.Motion with { Position = there with { Y = there.Y + 500 }, Yaw = (motion.Motion.Yaw ?? 0) + Math.PI } });
        session.Raid.Grenades.Tick(world + 1.1);

        Assert.Equal(there.X - beside, thrown.Location.X, 1);
        Assert.InRange(thrown.Location.Y, there.Y + 490, there.Y + 510);
    }

    [RealDataFact]
    public void An_arc_does_not_learn_of_a_grenade_that_a_vanished_raider_sticks_to_it()
    {
        ScriptedPlayer session = Ready(out double at);
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArc wasp = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 9000, spawn.Y, spawn.Z + 400), default)!;
        Vector3D centre = arcs.Bodies.First(body => body.Index == wasp.Index).Centre;
        ThrowableDefinition definition = TestGameData.Data.Items.ThrowablesByTechnicalName[ThrownItems.SnapBlast.TechnicalName];

        RaidGrenade thrown = session.Raid.Grenades.Throw(new RoundShooter(Self, 0, session.Player.AiTarget, spawn, true), definition, centre with { Z = centre.Z + 250 },
            new Vector3D(0, 0, -1), session.Raid.Radius(definition), session.Raid.WorldSeconds(at));
        session.Raid.Grenades.Tick(session.Raid.WorldSeconds(at) + 0.5);

        Assert.NotNull(thrown.Holder);
        Assert.Equal(0UL, arcs.Perception(wasp).Target);
    }

    [RealDataFact]
    public void A_shrapnel_grenade_goes_off_two_seconds_after_the_throw_and_hurts_raiders_half_as_much_again()
    {
        double plain = Lost(definition => definition with { PlayerDamageFactor = null });
        double shrapnel = Lost(definition => definition);

        Assert.True(plain > 0);
        Assert.Equal(plain * 1.5, shrapnel, 1);
        return;

        static double Lost(Func<ThrowableDefinition, ThrowableDefinition> change)
        {
            ScriptedPlayer session = Ready(out double at);
            RaidWorld raid = session.Raid;
            Vector3D spawn = session.Member.Spawn.Location;
            ThrowableDefinition definition = change(TestGameData.Data.Items.ThrowablesByTechnicalName[ThrownItems.Shrapnel.TechnicalName]);
            RaidGrenade thrown = raid.Grenades.Throw(new RoundShooter(Self, 0, session.Player.AiTarget, spawn, false), definition,
                new Vector3D(spawn.X + 400, spawn.Y, spawn.Z + 100), new Vector3D(0, 0, -1), raid.Radius(definition), raid.WorldSeconds(at));
            double before = session.Member.Vitals.Health;
            double start = at;
            while (at < start + 1.9)
            {
                session.Service(at += Step);
            }

            Assert.False(thrown.Detonated);
            session.Service(at + 0.2);
            Assert.True(thrown.Detonated);
            int channel = Assert.Single(session.Sent, bunch => bunch.Opened && raid.Channels.Grenades.Contains(bunch.Channel)).Channel;
            Assert.Single(session.Sent, bunch => Is(bunch, raid.GrenadeBunches.EndBunch(thrown, channel)!));
            return before - session.Member.Vitals.Health;
        }
    }

    [RealDataFact]
    public void Raiders_can_throw_every_item_with_a_class_of_its_own()
    {
        ThrowableDefinition[] thrown = [.. TestGameData.Data.Items.Throwables.Where(throwable => ThrownItems.Of(throwable.TechnicalName) is not null)];

        Assert.NotEmpty(thrown);
        Assert.All(thrown, throwable => Assert.NotNull(HandItemUse.Of(new ItemTraits(1) { Throwable = throwable })?.Throwable));
    }

    private static ScriptedPlayer Ready(out double at) => RaiderFireTests.OnFloor(null, out at);

    private static bool Is(ChannelBunch bunch, ChannelBunch expected) => bunch.Channel == expected.Channel && bunch.Payload.AsSpan().SequenceEqual(expected.Payload);

    private static double Distance(Vector3D a, Vector3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    // Throws an item straight down from a little above the ground beside the raider.
    private static RaidGrenade ThrowDown(ScriptedPlayer session, ThrownItem item, double at, double beside)
    {
        Vector3D spawn = session.Member.Spawn.Location;
        return Throw(session, item, at, new Vector3D(spawn.X + beside, spawn.Y, spawn.Z + 200));
    }

    // Throws an item straight down from a place.
    private static RaidGrenade Throw(ScriptedPlayer session, ThrownItem item, double at, Vector3D from)
    {
        RaidWorld raid = session.Raid;
        ThrowableDefinition definition = TestGameData.Data.Items.ThrowablesByTechnicalName[item.TechnicalName];
        RoundShooter thrower = new(Self, 0, raid.State.FindPlayer(Self)!.AiTarget, session.Member.Spawn.Location, false);
        return raid.Grenades.Throw(thrower, definition, from, new Vector3D(0, 0, -1), raid.Radius(definition), raid.WorldSeconds(at));
    }

    private static void Run(ScriptedPlayer session, ScriptedPlayer other, ref double at, double seconds)
    {
        for (double until = at + seconds; at < until;)
        {
            at += Step;
            session.Service(at);
            other.Service(at);
        }
    }
}
