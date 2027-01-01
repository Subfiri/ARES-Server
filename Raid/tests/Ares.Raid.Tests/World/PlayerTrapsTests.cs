using System.Numerics;
using Ares.Common.Game.Inventory;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The traps raiders put down as clients get them: what they are shown, whom a trap hurts, what breaks it and who may take it back.</summary>
public sealed class PlayerTrapsTests
{
    private const long Self = 42;
    private const long Other = 43;

    // How far beside the raiders a trap stands that they can reach.
    private const double Beside = 100;

    // The primary control: up, held and just pressed.
    private const ulong Up = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Down = Up | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Pressed = Down | (1UL << WeaponProtocol.FirePressedBit);

    [Fact]
    public void A_surge_coil_shocks_its_owner_once_it_is_armed_and_everybody_near_sees_it()
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        ScriptedPlayer owner = raid.First;
        raid.StandAt(foe, owner.Member.Spawn.Location with { X = owner.Member.Spawn.Location.X + SurgeCoils.Reach + 500 });
        RaidTrap coil = Place(raid, TrapKind.SurgeCoil, Self, -Beside);
        raid.Run(SurgeCoils.ArmDelay - 0.3);
        Assert.True(owner.Member.Vitals.IsFullHealth);
        Assert.Empty(Now(raid, coil).Calls);

        raid.Run(0.6);
        RaidTrap after = Now(raid, coil);
        TrapCall zap = Assert.Single(after.Calls);
        Assert.Equal(FunctionNames.MulticastOnZap, zap.Function);
        Assert.True(Assert.IsType<sbyte>(zap.Values[PropertyNames.LocationX]) > 0);
        Assert.Equal(coil.Health - SurgeCoils.Wear, after.Health);
        ChannelBunch told = owner.Raid.TrapBunches.CallBunch(after, zap, 0);
        Assert.Equal((1, 1), (Count(owner, told), Count(foe, told)));
        Assert.False(owner.Member.Vitals is { IsFullHealth: true, ShieldIsFull: true });
        Assert.Equal(ElectrifiedEffects.SurgeCoilStun, owner.Member.Electrification.Stun);

        // Nobody outside its reach.
        raid.Run(2);
        Assert.InRange(Now(raid, coil).Calls.Count, 4, 6);
        Assert.True(foe.Member.Vitals is { IsFullHealth: true, ShieldIsFull: true } or { IsFullHealth: true, HasShield: false });
        Assert.NotEqual(ElectrifiedEffects.SurgeCoilStun, foe.Member.Electrification.Stun);
    }

    [Fact]
    public void A_surge_coil_hurts_and_stuns_an_arc_near_it_but_none_out_of_its_reach()
    {
        ScriptedRaiders raid = Pair(out _);
        Vector3D spawn = raid.First.Member.Spawn.Location;
        WorldArcs arcs = raid.First.Raid.Arcs;
        WorldArc near = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 3300, spawn.Y, spawn.Z + 300), default)!;
        WorldArc far = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 6000, spawn.Y, spawn.Z + 300), default)!;
        double full = arcs.Health(near)!.Health.Sum();
        RaidTrap coil = Place(raid, TrapKind.SurgeCoil, Self, 3000);
        raid.Run(SurgeCoils.ArmDelay + 0.3);

        Assert.NotEmpty(Now(raid, coil).Calls);
        Assert.True(arcs.Health(near)!.Health.Sum() < full);
        Assert.Equal(full, arcs.Health(far)!.Health.Sum());
        Assert.Equal((true, false), (arcs.IsStunned(near), arcs.IsStunned(far)));
        Assert.True(raid.First.Member.Vitals.IsFullHealth);
    }

    [Fact]
    public void A_surge_coil_without_anybody_near_wears_nothing_and_one_that_ran_out_leaves_remains()
    {
        ScriptedRaiders raid = Pair(out _);
        RaidTrap idle = Place(raid, TrapKind.SurgeCoil, Self, 5000);
        raid.Run(SurgeCoils.ArmDelay + 2);
        Assert.Equal((idle.Health, TrapPhase.Standing), (Now(raid, idle).Health, Now(raid, idle).Phase));

        RaidTrap spent = Place(raid, TrapKind.SurgeCoil, Self, Beside);
        raid.Run(0.5);
        Assert.True(raid.First.Raid.Traps.Hit(spent.Index, spent.Health!.Value - SurgeCoils.Wear, Other, raid.World));
        raid.Run(SurgeCoils.ArmDelay + 1);

        RaidTrap after = Now(raid, spent);
        Assert.Equal(TrapPhase.Gone, after.Phase);
        Assert.Equal([FunctionNames.MulticastOnZap, FunctionNames.MulticastOnEnd], after.Calls.Select(call => call.Function));
        Assert.Equal(1, Count(raid.First, raid.First.Raid.TrapBunches.CallBunch(after, after.Calls[^1], 0)));
        RaidTrap remains = raid.First.Raid.Traps.All[^1];
        Assert.Equal((TrapKind.Remains, spent.Location, null), (remains.Kind, remains.Location, remains.TakingBack));
        Assert.Equal(DeployedTraps.Remains[TrapKind.SurgeCoil], remains.ActorClass);
        Assert.Empty(Left(raid.First));
    }

    [Theory]
    [InlineData(Self)]
    [InlineData(Other)]
    public void Bullets_of_anybody_break_a_surge_coil(long shooter)
    {
        ScriptedRaiders raid = Pair(out _);
        RaidTrap coil = Place(raid, TrapKind.SurgeCoil, Self, 5000);
        raid.Run(1);
        IBulletHitSink sink = raid.First.Raid.BulletHits.Sink!;
        BulletHit hit = Shot(raid, coil, shooter);
        sink.Hit(hit with { Actor = TrapBunches.Guid(coil.Index + 1) });
        sink.Hit(hit with { Shot = null });
        Assert.Equal(coil.Health, Now(raid, coil).Health);
        for (int shot = 0; shot < 50 && Now(raid, coil).Phase == TrapPhase.Standing; shot++)
        {
            sink.Hit(hit);
        }

        Assert.Equal(TrapPhase.Broken, Now(raid, coil).Phase);
        raid.Run(0.5);
        Assert.Equal(TrapPhase.Gone, Now(raid, coil).Phase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Its_owner_takes_a_surge_coil_back_and_a_foe_with_the_skill_can_too(bool foe)
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer other);
        ScriptedPlayer taker = foe ? other : raid.First;
        ScriptedPlayer watcher = foe ? raid.First : other;
        // Before it is armed: its first shock would stop them.
        RaidTrap coil = Place(raid, TrapKind.SurgeCoil, Self, Beside);
        raid.Run(0.4);
        watcher.Sent.Clear();
        raid.Press(taker, TrapBunches.DisarmInteraction(coil.Index));
        raid.Run(0.5);
        RaidTrap held = Now(raid, coil);
        Assert.Equal((CurrentInteractionState.Ongoing, taker.Member.Id), (held.Interaction, held.Hold?.Player));
        Assert.Equal(1, Count(watcher, watcher.Raid.TrapBunches.InteractionBunch(held, 0)));

        // It folds, then its item lies there. It shocks nobody any more.
        raid.Run(coil.TakingBack!.Value.HoldSeconds - 0.3);
        Assert.Equal((TrapPhase.Folding, CurrentInteractionState.SuccessDisabled), (Now(raid, coil).Phase, Now(raid, coil).Interaction));
        Assert.Empty(Left(taker));
        raid.Run(SurgeCoils.ArmDelay);
        Assert.Equal((TrapPhase.Gone, taker.Member.Id), (Now(raid, coil).Phase, Now(raid, coil).DisarmedBy));
        Assert.Empty(Now(raid, coil).Calls);
        WorldPickup left = Assert.Single(Left(taker));
        Assert.Equal(TestGameData.Data.Items.ByTechnicalName[coil.Trap.TechnicalName].UsableIndex, left.Item.AssetIndex);
        Assert.True(watcher.Channels.HasPickup(left.Index));
        Assert.Equal(1, Destroyed(watcher));
    }

    [Fact]
    public void Nobody_takes_back_the_trap_of_a_squadmate_but_its_owner_does()
    {
        RequireTraps();
        ScriptedRaiders raid = new(new ScriptedPlayer(loadout: Skilled(Self), party: [Self, Other]));
        ScriptedPlayer owner = raid.JoinParty(Other);
        raid.StandAt(owner, raid.First.Member.Spawn.Location);
        RaidTrap trap = Place(raid, TrapKind.Noisemaker, Other, Beside);
        raid.Run(0.5);
        raid.Press(raid.First, TrapBunches.DisarmInteraction(trap.Index));
        raid.Run(1);
        Assert.Equal((TrapPhase.Standing, null), (Now(raid, trap).Phase, Now(raid, trap).Hold));

        raid.Press(owner, TrapBunches.DisarmInteraction(trap.Index));
        raid.Run(trap.TakingBack!.Value.HoldSeconds + 1);
        Assert.Equal((TrapPhase.Gone, Other), (Now(raid, trap).Phase, Now(raid, trap).DisarmedBy));
        Assert.Single(Left(owner));
    }

    [Fact]
    public void Who_comes_late_gets_a_trap_as_it_is_without_what_happened_before()
    {
        ScriptedRaiders raid = Pair(out _);
        RaidTrap coil = Place(raid, TrapKind.SurgeCoil, Self, Beside);
        raid.Run(SurgeCoils.ArmDelay + 0.3);
        RaidTrap before = Now(raid, coil);
        TrapCall zap = before.Calls[0];

        ScriptedPlayer late = raid.Join(44, InventoryTests.StandardLoadout() with { UserId = 44 });
        raid.StandAt(late, raid.First.Member.Spawn.Location with { X = raid.First.Member.Spawn.Location.X + 3000 });
        ChannelBunch opened = Assert.Single(late.Sent, bunch => bunch.Opened && late.Raid.Channels.Traps.Contains(bunch.Channel));
        TrapBunches bunches = late.Raid.TrapBunches;
        Assert.Equal(1, Count(late, bunches.ComponentBunch(coil)));
        Assert.Equal(opened.Channel, late.Sent.Last(bunch => Alike(bunch, bunches.InteractionBunch(coil, 0))).Channel);
        int told = late.Sent.Count(bunch => bunch.Channel == opened.Channel && Now(raid, coil).Calls.Any(call => Alike(bunch, bunches.CallBunch(coil, call, 0))));
        Assert.InRange(told, 0, Now(raid, coil).Calls.Count - before.Calls.Count);
        Assert.Equal(FunctionNames.MulticastOnZap, zap.Function);
    }

    [Fact]
    public void A_noisemaker_rings_while_a_foe_is_near_and_a_while_longer_but_not_for_its_owner()
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        ScriptedPlayer owner = raid.First;
        Vector3D spawn = owner.Member.Spawn.Location;
        raid.StandAt(foe, spawn with { X = spawn.X + 3000 });
        RaidTrap trap = Place(raid, TrapKind.Noisemaker, Self, Beside);
        raid.Run(1);
        Assert.False(Now(raid, trap).Rings);

        raid.StandAt(foe, spawn with { X = spawn.X + 700 });
        RaidTrap ringing = Now(raid, trap);
        Assert.True(ringing.Rings);
        ChannelBunch told = owner.Raid.TrapBunches.StateBunch(ringing, 0);
        Assert.Equal((1, 1), (Count(owner, told), Count(foe, told)));

        raid.StandAt(foe, spawn with { X = spawn.X + 3000 });
        raid.Run(Noisemakers.RingsOn - 1.5);
        Assert.True(Now(raid, trap).Rings);
        raid.Run(2);
        Assert.False(Now(raid, trap).Rings);
        Assert.Equal(1, Count(foe, owner.Raid.TrapBunches.StateBunch(ringing with { Rings = false }, 0)));
    }

    [Fact]
    public void Arcs_hear_a_noisemaker_that_rings()
    {
        ScriptedRaiders raid = Pair(out _);
        Vector3D spawn = raid.First.Member.Spawn.Location;
        WorldArcs arcs = raid.First.Raid.Arcs;
        // Farther away than any other noise of the raid that is not a shot is heard.
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 20000, spawn.Y, spawn.Z + 300), default)!;
        _ = Place(raid, TrapKind.Noisemaker, Self, 19000);
        raid.Run(1);
        Assert.DoesNotContain(arcs.AlertnessEvents, Heard);
        _ = Place(raid, TrapKind.Noisemaker, Self, Beside);
        raid.Run(1);
        Assert.Contains(arcs.AlertnessEvents, Heard);
        return;

        bool Heard(ArcAlertnessLogEntry entry) => entry.Arc == arc.Index && entry.Change.Cause.Sense == ArcSense.WorldNoise;
    }

    [Fact]
    public void A_bullet_breaks_a_noisemaker_for_good()
    {
        ScriptedRaiders raid = Pair(out _);
        RaidTrap trap = Place(raid, TrapKind.Noisemaker, Self, Beside);
        raid.Run(1);
        for (int shot = 0; shot < 50 && !Now(raid, trap).Gone; shot++)
        {
            raid.First.Raid.BulletHits.Sink!.Hit(Shot(raid, trap, Other));
        }

        raid.Run(0.5);
        RaidTrap broken = Now(raid, trap);
        TrapCall call = Assert.Single(broken.Calls);
        Assert.Equal((TrapPhase.Gone, FunctionNames.MulticastOnDead), (broken.Phase, call.Function));
        Assert.Equal((1, 1), (Count(raid.First, raid.First.Raid.TrapBunches.CallBunch(broken, call, 0)), Destroyed(raid.First)));
        Assert.Empty(Left(raid.First));
    }

    [Fact]
    public void A_white_flag_stands_in_one_place_for_everybody_until_it_is_taken_back()
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        RaidTrap flag = Place(raid, TrapKind.WhiteFlag, Self, Beside);
        raid.Run(5);
        Assert.False(raid.First.Raid.Traps.Hit(flag.Index, 1000, Other, raid.World));
        TrapBunches bunches = raid.First.Raid.TrapBunches;
        Assert.Equal((1, 1), (Spawned(raid.First), Spawned(foe)));
        Assert.Equal((TrapPhase.Standing, 0), (Now(raid, flag).Phase, Now(raid, flag).Calls.Count));

        raid.Press(raid.First, TrapBunches.DisarmInteraction(flag.Index));
        raid.Run(flag.TakingBack!.Value.HoldSeconds + 1);
        Assert.Equal((TrapPhase.Gone, 1), (Now(raid, flag).Phase, Destroyed(foe)));
        Assert.Single(Left(foe));
        return;

        // The client may be told who put it up at once or once it has their character.
        int Spawned(ScriptedPlayer player) => player.Sent.Count(bunch => bunch.Opened && ((bool[])[true, false])
            .Any(named => Alike(bunch, bunches.OpenBunch(flag, bunch.Channel, bunch.Sequence ?? 0, named))));
    }

    [Fact]
    public void A_deadline_goes_off_by_itself_and_hurts_less_further_away()
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        ScriptedPlayer owner = raid.First;
        ScriptedPlayer far = raid.Join(44, InventoryTests.StandardLoadout() with { UserId = 44 });
        Vector3D spawn = owner.Member.Spawn.Location;
        WorldArcs arcs = owner.Raid.Arcs;
        raid.StandAt(foe, spawn with { X = spawn.X + 200 });
        raid.StandAt(far, spawn with { X = spawn.X - 1300 });
        WorldArc arc = arcs.Spawn(Arcs.Turret, spawn with { Y = spawn.Y + 600 }, default)!;
        double full = arcs.Health(arc)!.Health.Sum();
        raid.Run(SpawnInEffect.Seconds);
        RaidTrap trap = Place(raid, TrapKind.Deadline, Self, 0);
        Assert.False(owner.Raid.Traps.Hit(trap.Index, 1000, Other, raid.World));
        Assert.Null(trap.TakingBack);

        raid.Run(Deadlines.Fuse - 0.5);
        Assert.Equal(TrapPhase.Standing, Now(raid, trap).Phase);
        Assert.Equal((true, true), (owner.Member.Vitals.IsFullHealth, foe.Member.Vitals.IsFullHealth));
        raid.Run(1);

        RaidTrap after = Now(raid, trap);
        Assert.Equal((TrapPhase.Gone, FunctionNames.MulticastUnderscoreDetonate), (after.Phase, Assert.Single(after.Calls).Function));
        Assert.Equal((1, 1), (Count(far, owner.Raid.TrapBunches.CallBunch(after, after.Calls[0], 0)), Destroyed(far)));
        Assert.Equal((true, true), (Out(owner), Out(foe)));
        Assert.False(Out(far));
        Assert.False(far.Member.Vitals is { IsFullHealth: true, ShieldIsFull: true });
        Assert.True(arcs.Health(arc)!.Health.Sum() < full);
        return;

        static bool Out(ScriptedPlayer player) => player.Member.Vitals.Status != PlayerStateStatus.Alive;
    }

    [Fact]
    public void The_ground_a_deadline_stands_on_does_not_keep_its_wave_from_raiders()
    {
        RequireTraps();
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        ScriptedRaiders raid = new(new ScriptedPlayer(collision: ScriptedClient.Map((spawn with { Z = spawn.Z - 11 }, new Vector3(9000, 9000, 10)))));
        ScriptedPlayer foe = raid.Join(Other);

        // Outside the explosion, but within its wave.
        raid.StandAt(foe, spawn with { X = spawn.X + 1650 });
        raid.Run(SpawnInEffect.Seconds);
        _ = Place(raid, TrapKind.Deadline, Self, 0);
        bool thrown = false;
        for (double waited = 0; waited < Deadlines.Fuse + 1; waited += 0.1)
        {
            raid.Run(0.1);
            thrown |= foe.Channels.SimulatedCharacter?.Knockback is not null;
        }

        Assert.True(thrown);
        Assert.True(foe.Member.Vitals.IsFullHealth);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_gas_grenade_trap_gases_the_foe_who_walks_into_its_laser_or_stands_by_when_it_is_shot(bool shot)
    {
        RequireTraps();
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        MapCollisionBuilder ground = SyntheticMaps.Builder();
        ground.AddPlacement(ground.AddBody(SyntheticMaps.Body("ground", boxes: [SyntheticMaps.Box(new Vector3(9000, 9000, 10))])), ground.AddCell("/Game/Cell", []),
            SyntheticMaps.At(spawn.X, spawn.Y, spawn.Z - 11), PlacementFlags.BlocksPawn | CollisionChannelMask.Of(GameCollisionChannels.Minion));
        ScriptedRaiders raid = new(new ScriptedPlayer(collision: ground.Build()));
        ScriptedPlayer foe = raid.Join(Other);
        raid.StandAt(foe, spawn with { X = spawn.X + 2000 });
        raid.Run(SpawnInEffect.Seconds);
        RaidTrap trap = Place(raid, TrapKind.Grenade, Self, 1500);
        raid.Run(GrenadeTraps.ArmDelay + 1);
        RaidTrap armed = Now(raid, trap);
        Assert.Equal((TrapPhase.Standing, GrenadeTraps.Reach), (armed.Phase, armed.Laser));
        Assert.Empty(raid.First.Raid.Gas.Live);
        float before = foe.Channels.SimulatedCharacter!.Value.Stamina.Stamina;

        if (shot)
        {
            Assert.True(raid.First.Raid.Traps.Hit(trap.Index, 1000, Self, raid.World));
        }
        else
        {
            raid.StandAt(foe, trap.Location);
        }

        raid.Run(1.5);
        RaidGasCloud cloud = Assert.Single(raid.First.Raid.Gas.Live);
        Assert.Equal(GasClouds.GasGrenade, cloud.Kind);
        Assert.InRange(ArcRoutes.Distance(cloud.Location, trap.Location), 0, 70);
        Assert.Equal((TrapPhase.Gone, 1, 1), (Now(raid, trap).Phase, Destroyed(raid.First), Destroyed(foe)));
        raid.Run(1);
        Assert.True(foe.Channels.SimulatedCharacter!.Value.Stamina.Stamina < before);
        Assert.True(foe.Member.Vitals.IsFullHealth);
    }

    [Fact]
    public void Every_grenade_trap_can_be_put_down_and_its_grenade_thrown()
    {
        RequireTraps();
        foreach (DeployableTrapDefinition trap in TestGameData.Data.Items.DeployableTraps.Where(trap => DeployedTraps.KindOf(trap.ActorClass) == TrapKind.Grenade))
        {
            ThrowableDefinition? grenade = TestGameData.Data.Items.Throwables.FirstOrDefault(item => item.ThrowActorClass == trap.Leaves);
            Assert.True(grenade is not null && WorldGrenades.IsSupported(grenade), trap.TechnicalName);
            Assert.NotNull(Use(trap));
        }
    }

    [Theory]
    [InlineData(TrapKind.SurgeCoil)]
    [InlineData(TrapKind.Noisemaker)]
    [InlineData(TrapKind.Deadline)]
    [InlineData(TrapKind.WhiteFlag)]
    [InlineData(TrapKind.Grenade)]
    public void A_raider_puts_a_trap_down_with_their_controls(TrapKind kind)
    {
        RequireTraps();
        DeployableTrapDefinition trap = Definition(kind);
        ItemDefinition item = TestGameData.Data.Items.ByTechnicalName[trap.TechnicalName];
        int stack = Math.Min(2, item.MaxStack);
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        ScriptedPlayer session = new(
            loadout: HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, item.AssetId, stack),
            collision: ScriptedClient.Map((spawn with { Z = spawn.Z - 11 }, new Vector3(9000, 9000, 10))))
        { Camera = (160, Math.PI / 4) };
        session.Possess();
        ScriptedPlayer foe = new(session, Other);
        foe.Possess();
        (uint frame, double at) = session.Settle(30, 100, spawn);
        (uint foeFrame, _) = foe.Settle(30, 100, spawn with { X = spawn.X - 3000 });
        at += SpawnInEffect.Seconds;

        RaidInventory inventory = session.Member.Inventory;
        session.Equip(frame + 1, session.Player.HeldItems[inventory.Containers[inventory.Belt].Items[0]!.Id], 1);
        Both(60, _ => Up);
        Both((int)(trap.HoldDuration / PawnBlackboard.TickSeconds) + 20, step => step == 0 ? Pressed : Down);
        Both(20, _ => Up);

        RaidTrap placed = Assert.Single(session.Raid.Traps.All);
        Assert.Equal((kind, TrapPhase.Standing, Self), (placed.Kind, placed.Phase, placed.Owner.Id));
        Assert.InRange(placed.Location.X, spawn.X + 100, spawn.X + 220);
        Assert.Equal(stack - 1, inventory.Containers[inventory.Belt].Items[0]?.Amount ?? 0);
        Assert.Equal((1, 1), (Opened(session), Opened(foe)));
        return;

        static int Opened(ScriptedPlayer player) => player.Sent.Count(bunch => bunch.Opened && player.Raid.Channels.Traps.Contains(bunch.Channel));

        // One frame of both clients at a time.
        void Both(int steps, Func<int, ulong> controls)
        {
            for (int step = 0; step < steps; step++)
            {
                session.Input(frame, ++frame, position: spawn, weaponFlags: controls(step));
                foe.Input(foeFrame, ++foeFrame, position: spawn with { X = spawn.X - 3000 });
                session.Service(at);
                foe.Service(at);
                at += PawnBlackboard.TickSeconds;
            }
        }
    }

    private static void RequireTraps() => Assert.SkipWhen(TestGameData.Data.Items.DeployableTraps.All(trap => trap.Disarm is null),
        "The game data has no traps, or is older than how they are taken back.");

    // A trap of a kind this far (cm) from the first raider, put down by one of them.
    private static RaidTrap Place(ScriptedRaiders raid, TrapKind kind, long owner, double ahead)
    {
        RaidWorld world = raid.First.Raid;
        Vector3D spawn = raid.First.Member.Spawn.Location;
        Vector3D place = spawn with { X = spawn.X + ahead };
        uint pawn = checked((uint)(world.State.FindPlayer(owner)?.Pawn ?? 0));
        return world.Traps.Place(new RoundShooter(owner, pawn, 0, place, false), Definition(kind), kind, place, default, raid.World);
    }

    // The first trap of the game of a kind that raiders can put down; of those with a grenade, the one with gas.
    private static DeployableTrapDefinition Definition(TrapKind kind) =>
        TestGameData.Data.Items.DeployableTraps.First(trap => DeployedTraps.KindOf(trap.ActorClass) == kind && Use(trap) is not null
            && (kind != TrapKind.Grenade || trap.Leaves == GasClouds.GasGrenade.CloudClass));

    private static HandItemUse? Use(DeployableTrapDefinition trap) =>
        HandItemUse.Of(TestGameData.Items.Traits.Of(TestGameData.Data.Items.ByTechnicalName[trap.TechnicalName].UsableIndex));

    // Two raiders of different squads in one place, both of whom may disarm what the first put down.
    private static ScriptedRaiders Pair(out ScriptedPlayer foe)
    {
        RequireTraps();
        ScriptedRaiders raid = new(new ScriptedPlayer(loadout: WeaponTests.WithWeapons()));
        foe = raid.Join(Other, Skilled(Other));
        raid.StandAt(foe, raid.First.Member.Spawn.Location);
        raid.Run(SpawnInEffect.Seconds);
        return raid;
    }

    private static PlayerLoadout Skilled(long id) => InventoryTests.StandardLoadout() with
    {
        UserId = id,
        Skills = [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.MineDisarm))],
    };

    // A rifle bullet that a client says hit a trap.
    private static BulletHit Shot(ScriptedRaiders raid, RaidTrap trap, long shooter)
    {
        HitResult result = new()
        {
            BlockingHit = true,
            Location = trap.Location,
            ImpactPoint = trap.Location,
            TraceStart = trap.Location with { X = trap.Location.X - 500 },
            TraceEnd = trap.Location with { X = trap.Location.X + 500 },
        };
        return new BulletHit(Self, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.World, TrapBunches.Guid(trap.Index), null, result, 19000,
            trap.Location, raid.First.Now).FromHand(raid.First.Raid) with
        { Shooter = shooter };
    }

    private static RaidTrap Now(ScriptedRaiders raid, RaidTrap trap) => raid.First.Raid.Traps.All[trap.Index];

    // The traps the client saw destroyed.
    internal static int Destroyed(ScriptedPlayer session) =>
        session.Sent.Count(bunch => bunch.CloseReason == Bunches.Destroyed && session.Raid.Channels.Traps.Contains(bunch.Channel));

    // The items disarmed traps left, oldest first.
    private static List<WorldPickup> Left(ScriptedPlayer session) => [.. session.Raid.Pickups.All.Where(pickup => pickup.Left)];

    // Bunches the client got with this content, on whatever channel.
    private static int Count(ScriptedPlayer session, ChannelBunch expected) => session.Sent.Count(bunch => Alike(bunch, expected));

    internal static bool Alike(ChannelBunch bunch, ChannelBunch expected) => bunch.PayloadBits == expected.PayloadBits
        && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);
}
