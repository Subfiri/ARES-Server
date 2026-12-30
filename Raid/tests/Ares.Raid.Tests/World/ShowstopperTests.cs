using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The Showstopper: what sets it off besides its fuse, and whom it stuns.</summary>
public sealed class ShowstopperTests
{
    private const long Self = 42;
    private const long Other = 43;

    private const double Gravity = 980;
    private const double UpwardVelocity = 450;

    /// <summary>It stuns whoever threw it too, and hurts nobody.</summary>
    [RealDataFact]
    public void It_goes_off_near_an_arc_and_stuns_it_and_its_thrower()
    {
        (ScriptedPlayer session, double at) = Ready();
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArc near = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 600, spawn.Y, spawn.Z + 100), default)!;
        WorldArc far = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 3000, spawn.Y, spawn.Z + 100), default)!;
        RaidGrenade thrown = Throw(session, at, spawn with { Z = spawn.Z + 100 }, new Vector3D(1, 0, 0), chargeFactor: 1, lift: 0);

        double until = at + 1;
        while (!thrown.Detonated && at < until)
        {
            session.Service(at += 0.05);
        }

        Assert.True(thrown.Detonated);
        Assert.InRange(thrown.Location.X, spawn.X + 100, spawn.X + 600);
        Assert.Equal((true, false), (arcs.IsStunned(near), arcs.IsStunned(far)));
        Assert.True(session.Member.Electrification.IsStunned(session.Raid.WorldSeconds(at)));
        Assert.Equal(ElectrifiedEffects.ShowstopperStun, session.Member.Electrification.Stun);
        Assert.True(session.Member.Vitals.IsFullHealth);

        // The raider's stun lasts two seconds, an ARC's longer.
        session.Service(at += 2.1);
        Assert.False(session.Member.Electrification.IsStunned(session.Raid.WorldSeconds(at)));
        Assert.True(arcs.IsStunned(near));
    }

    [RealDataFact]
    public void Its_thrower_does_not_set_it_off_before_its_fuse()
    {
        (ScriptedPlayer session, double at) = Ready();
        ThrowableDefinition definition = Definition;
        double fuse = definition.FuseSeconds!.Value;

        // Straight up, and back at the thrower's side when the fuse ends.
        RaidGrenade thrown = Throw(session, at, session.Member.Spawn.Location, default, chargeFactor: 0, lift: (Gravity * fuse / 2) - UpwardVelocity);
        double start = at;
        while (at < start + fuse - 0.1)
        {
            session.Service(at += 0.05);
            Assert.False(thrown.Detonated);
        }

        session.Service(at + 0.2);
        Assert.True(thrown.Detonated);
    }

    [RealDataTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_raider_of_another_squad_sets_it_off(bool squad)
    {
        ScriptedPlayer session = new(party: squad ? [Self, Other] : null);
        ScriptedPlayer other = squad ? new ScriptedPlayer(session, Other, reserved: true) : new ScriptedPlayer(session, Other);
        session.Possess();
        other.Possess();
        (_, double at) = session.Settle(30, 100);
        (_, at) = other.Settle(30, at);

        // Beside the other raider, and out of reach of the one who threw it.
        Vector3D there = other.Member.Spawn.Location;
        RaidGrenade thrown = Throw(session, at, there with { Z = there.Z + 100 }, default, chargeFactor: 0, lift: -UpwardVelocity);
        session.Raid.Grenades.Tick(session.Raid.WorldSeconds(at) + 0.1);
        Assert.Equal(!squad, thrown.Detonated);
    }

    [Fact]
    public void Only_a_foe_within_its_reach_sets_it_off()
    {
        ThrowableDefinition definition = Synthetic;
        const double FoeAt = 1000;
        List<RaidGrenade> gone = [];
        WorldGrenades world = new(null, gone.Add, foeNear: (_, to, radius, _) => FoeAt - to.X <= radius);
        RaidGrenade thrown = world.Throw(new RoundShooter(Self, 100, 1, default, false), definition, default, new Vector3D(1, 0, 0), 7, 0);

        world.Tick(0.3);
        Assert.Empty(gone);
        world.Tick(0.5);
        Assert.Same(thrown, Assert.Single(gone));
        Assert.InRange(thrown.Location.X, FoeAt - Showstopper.ProximityRadius, FoeAt);

        WorldGrenades empty = new(null, gone.Add, foeNear: (_, _, _, _) => false);
        RaidGrenade alone = empty.Throw(new RoundShooter(Self, 100, 1, default, false), definition, default, new Vector3D(1, 0, 0), 7, 0);
        empty.Tick(definition.FuseSeconds!.Value - 0.01);
        Assert.False(alone.Detonated);
        empty.Tick(definition.FuseSeconds!.Value);
        Assert.True(alone.Detonated);
    }

    [Fact]
    public void Synthetic_showstopper_definition_has_stun_and_proximity_reach()
    {
        ThrowableDefinition definition = Synthetic;
        JumpMineBlast blast = Assert.IsType<JumpMineBlast>(definition.Blast);

        Assert.Equal(Showstopper.TechnicalName, definition.TechnicalName);
        Assert.Equal(3.5, definition.FuseSeconds!.Value, 1e-6);
        Assert.True(Showstopper.ProximityRadius > 0);
        Assert.Contains(ElectrifiedEffects.ShowstopperStun.EffectClass, blast.Effects);
        Assert.Equal(600, blast.Area.Radius, 1e-6);
    }

    [Fact]
    public void Synthetic_showstopper_multiple_throws_detonate_independently_by_fuse()
    {
        ThrowableDefinition definition = Synthetic;
        double fuse = definition.FuseSeconds!.Value;
        List<RaidGrenade> gone = [];
        WorldGrenades world = new(null, gone.Add, foeNear: (_, _, _, _) => false);
        RoundShooter thrower = new(Self, 100, 1, default, false);

        RaidGrenade first = world.Throw(thrower, definition, default, new Vector3D(1, 0, 0), 7, 0);
        RaidGrenade second = world.Throw(thrower, definition, default, new Vector3D(0, 1, 0), 7, 1.0);

        world.Tick(fuse);
        Assert.True(first.Detonated);
        Assert.False(second.Detonated);
        Assert.Same(first, Assert.Single(gone));

        world.Tick(fuse + 1.0);
        Assert.True(second.Detonated);
        Assert.Equal(2, gone.Count);
    }

    private static ThrowableDefinition Definition => TestGameData.Data.Items.ThrowablesByTechnicalName[Showstopper.TechnicalName];

    private static ThrowableDefinition Synthetic => new(Showstopper.TechnicalName, "BP_Item_StunGrenade_C", 1001, "BP_WItem_StunGrenade_C", false, 1, 2160, 0.05, true,
        "Start", 3.5, new JumpMineBlast(new BlastArea("GETT_StunGrenade_C", 600, [], true), true, [ElectrifiedEffects.ShowstopperStun.EffectClass]));

    private static (ScriptedPlayer Session, double At) Ready()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        return (session, at + SpawnInEffect.Seconds);
    }

    private static RaidGrenade Throw(ScriptedPlayer session, double at, Vector3D from, Vector3D aim, double chargeFactor, double lift)
    {
        RaidWorld raid = session.Raid;
        RoundShooter thrower = new(Self, 0, raid.State.FindPlayer(Self)!.AiTarget, from, false);
        return raid.Grenades.Throw(thrower, Definition, from, aim, raid.Radius(Definition), raid.WorldSeconds(at), chargeFactor, new Vector3D(0, 0, lift));
    }
}
