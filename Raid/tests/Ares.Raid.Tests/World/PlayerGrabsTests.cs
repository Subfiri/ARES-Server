using Ares.Common.Game.Inventory;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Characters that ARCs hold on to.</summary>
public sealed class PlayerGrabsTests
{
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Press = Allowed | (1UL << WeaponProtocol.FireDownBit) | (1UL << WeaponProtocol.FirePressedBit);
    private const ulong Reload = 1UL << WeaponProtocol.ReloadDownBit;

    [Fact]
    public void Once_released_nothing_holds_on_for_three_seconds()
    {
        (PlayerGrabs grabs, _) = Grabs();
        Assert.True(grabs.Grab(1, 10));
        Assert.True(grabs.Grab(2, 10.5));
        Assert.False(grabs.Grab(2, 10.6));
        Assert.Equal((GrabbedPhase.Held, 10.0), (grabs.PhaseAt(20), grabs.StartOf(GrabbedPhase.Held)));

        // One that does not hold on releases no one; the end of one hold ends the others.
        grabs.Release(3, 21);
        Assert.Equal(GrabbedPhase.Held, grabs.PhaseAt(21));
        grabs.Release(1, 22);
        Assert.Equal((false, false, GrabbedPhase.Released), (grabs.HeldBy(1), grabs.HeldBy(2), grabs.PhaseAt(22)));
        Assert.False(grabs.Grab(4, 24.9));
        Assert.Equal(GrabbedPhase.None, grabs.PhaseAt(25));
        Assert.True(grabs.Grab(4, 25));
    }

    [Theory]
    [InlineData(GrabEscapes.DodgeRoll)]
    [InlineData(GrabEscapes.Zipline)]
    [InlineData(GrabEscapes.Ladder)]
    [InlineData(GrabEscapes.SnapHook)]
    [InlineData(GrabEscapes.Exhaustion)]
    public void Only_an_escape_that_starts_while_held_shakes_it_off(GrabEscapes escape)
    {
        (PlayerGrabs grabs, _) = Grabs();
        grabs.Moves(escape, 9.9);
        Assert.True(grabs.Grab(1, 10));
        grabs.Moves(escape, 10.1);
        Assert.Equal(GrabbedPhase.Held, grabs.PhaseAt(10.1));
        grabs.Moves(GrabEscapes.None, 10.5);
        Assert.Equal(GrabbedPhase.Held, grabs.PhaseAt(10.5));
        grabs.Moves(escape, 11);
        Assert.Equal(GrabbedPhase.Released, grabs.PhaseAt(11));
    }

    [Fact]
    public void Another_escape_shakes_it_off_while_one_runs()
    {
        (PlayerGrabs grabs, _) = Grabs();
        grabs.Moves(GrabEscapes.Exhaustion, 9);
        Assert.True(grabs.Grab(1, 10));
        grabs.Moves(GrabEscapes.Exhaustion | GrabEscapes.DodgeRoll, 11);
        Assert.Equal(GrabbedPhase.Released, grabs.PhaseAt(11));
    }

    [Theory]
    [InlineData(0, GrabSides.Front)]
    [InlineData(-90, GrabSides.Left)]
    [InlineData(90, GrabSides.Right)]
    [InlineData(-170, GrabSides.Left)]
    [InlineData(530, GrabSides.Right)]
    public void One_holds_on_to_the_side_it_comes_from(double degrees, GrabSides side)
    {
        (PlayerGrabs grabs, _) = Grabs();
        Assert.Equal(GrabSides.None, grabs.Sides);
        Assert.True(grabs.Grab(1, 10, degrees * Math.PI / 180));
        Assert.Equal(side, grabs.Sides);
    }

    [Fact]
    public void Each_further_one_takes_a_free_side_and_takes_longer_to_pull_off()
    {
        (PlayerGrabs grabs, _) = Grabs();
        Assert.Null(grabs.RemovalSeconds);
        Assert.True(grabs.Grab(1, 10));
        Assert.Equal((GrabSides.Front, 1.0), (grabs.Sides, grabs.RemovalSeconds));
        Assert.True(grabs.Grab(2, 10, -0.1));
        Assert.Equal((GrabSides.Front | GrabSides.Left, 1.5), (grabs.Sides, grabs.RemovalSeconds));
        Assert.True(grabs.Grab(3, 10));
        Assert.True(grabs.Grab(4, 10));
        Assert.Equal((GrabSides.Front | GrabSides.Left | GrabSides.Right, 2.5), (grabs.Sides, grabs.RemovalSeconds));
        Assert.Equal([0, 1, 2, null, null], ((int[])[1, 2, 3, 4, 5]).Select(grabs.PlaceOf));

        grabs.Release(4, 11);
        Assert.Equal((GrabSides.None, null, null), (grabs.Sides, grabs.RemovalSeconds, grabs.PlaceOf(1)));
    }

    [Fact]
    public void Whoever_pulls_for_long_enough_has_them_all_off()
    {
        (PlayerGrabs grabs, _) = Grabs();
        Assert.False(grabs.StartRemoval(42, 9));
        Assert.True(grabs.Grab(1, 10));
        Assert.True(grabs.Grab(2, 10));
        Assert.True(grabs.StartRemoval(42, 11));
        Assert.Equal(new GrabRemoval(42, 12.5, 1.5), grabs.Removal);

        // One that grabs on during the pull comes off with the others and makes it no longer.
        Assert.True(grabs.Grab(3, 11.5));
        Assert.Equal((1.5, 12.5), (grabs.RemovalSeconds, grabs.Removal?.CompletesAt));

        // Only one player pulls at a time, and nobody else stops or ends it.
        Assert.False(grabs.StartRemoval(43, 11));
        grabs.StopRemoval(43);
        Assert.False(grabs.CompleteRemoval(43, 13));
        Assert.False(grabs.CompleteRemoval(42, 12.4));
        Assert.Equal(GrabbedPhase.Held, grabs.PhaseAt(12.4));

        Assert.True(grabs.CompleteRemoval(42, 12.5));
        Assert.Equal((GrabbedPhase.Released, null), (grabs.PhaseAt(12.5), grabs.Removal));
        Assert.False(grabs.Grab(1, 13));
    }

    [Fact]
    public void Pulling_ends_with_the_hold_and_starts_over_after_a_stop()
    {
        (PlayerGrabs grabs, PlayerVitals vitals) = Grabs();
        Assert.True(grabs.Grab(1, 10));
        Assert.True(grabs.StartRemoval(42, 10));
        grabs.StopRemoval(42);
        Assert.False(grabs.CompleteRemoval(42, 20));
        Assert.True(grabs.StartRemoval(42, 20));
        Assert.False(grabs.CompleteRemoval(42, 20.5));

        grabs.Release(1, 20.6);
        Assert.False(grabs.CompleteRemoval(42, 21));
        Assert.True(grabs.Grab(1, 30));
        Assert.True(grabs.StartRemoval(42, 30));
        Assert.True(vitals.Down());
        Assert.Null(grabs.Removal);
    }

    [Fact]
    public void Going_down_ends_the_hold_and_only_a_raider_who_is_up_is_held()
    {
        (PlayerGrabs grabs, PlayerVitals vitals) = Grabs();
        Assert.True(grabs.Grab(1, 10));
        Assert.True(vitals.Down());
        Assert.Equal((false, GrabbedPhase.None), (grabs.HeldBy(1), grabs.PhaseAt(10.1)));
        Assert.False(grabs.Grab(1, 20));
        Assert.True(vitals.Revive());
        Assert.True(grabs.Grab(1, 21));
    }

    [Fact]
    public void The_owner_is_shown_the_hold_with_its_slow_then_the_release_then_nothing()
    {
        (ScriptedPlayer session, double at, _) = Ready();
        WorldState state = session.Raid.State;
        ulong[] held = [EffectDefault(session, GrabbedEffects.Slow), EffectDefault(session, GrabbedEffects.Damage), EffectDefault(session, GrabbedEffects.Block)];
        ulong release = EffectDefault(session, GrabbedEffects.Release);
        double struck = session.Raid.WorldSeconds(at);
        Assert.True(session.Member.Grabs.Grab(1, struck));
        session.Sent.Clear();
        session.Service(at += 0.05);
        session.Service(at += 0.05);

        // The spawn-in effect was added and removed before.
        ActiveEffectKeys keys = (ActiveEffectKeys.Initial.Next with { LastId = 1 }).Next;
        (StableSubobjectContent hold, keys, int[] ids) = state.SelfEffectsAdded(session.Player,
        [
            new SelfEffect(held[0], ActiveGameplayEffects.InfiniteDuration, 0) { ModifierMagnitudes = [0.3f] },
            new SelfEffect(held[1], ActiveGameplayEffects.InfiniteDuration, 0.3f),
            new SelfEffect(held[2], ActiveGameplayEffects.InfiniteDuration, 1),
        ], struck, keys);
        Assert.Equal(1, Count(session, hold));
        Assert.Equal([0.3f], Speeds(session));
        session.Service(at += 0.05);
        Assert.True(session.Channels.MovementLoad.Grabbed);

        session.Sent.Clear();
        double freed = session.Raid.WorldSeconds(at);
        session.Member.Grabs.Release(1, freed);
        session.Service(at += 0.05);
        (StableSubobjectContent removed, keys) = state.EffectsRemoved(session.Player, ids, keys);
        (StableSubobjectContent released, keys, int[] releaseIds) = state.SelfEffectsAdded(session.Player, [new SelfEffect(release, 3, 0)], freed, keys);
        Assert.Equal((1, 1), (Count(session, removed), Count(session, released)));
        Assert.Equal([1f], Speeds(session));
        session.Service(at += 0.05);
        session.Service(at += 0.05);
        Assert.False(session.Channels.MovementLoad.Grabbed);

        session.Sent.Clear();
        session.Service(at + 3);
        Assert.Equal(1, Count(session, state.EffectsRemoved(session.Player, releaseIds, keys).Content));
    }

    [Fact]
    public void Other_players_see_the_tags_and_the_slow_come_and_go()
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (_, at) = second.Settle(30, at);
        for (int step = 0; step < 8; step++)
        {
            first.Service(at += 0.01);
            second.Service(at += 0.01);
        }

        second.Sent.Clear();
        Assert.True(first.Member.Grabs.Grab(1, first.Raid.WorldSeconds(at)));
        second.Service(at += 0.05);
        second.Service(at += 0.05);
        HealthAttributes health = HealthAttributes.Of(first.Member.Vitals);
        NetGameplayTag[] tags = [.. GrabbedEffects.Damage.GrantedTags.Concat(GrabbedEffects.Block.GrantedTags).Select(TestGameData.Data.GameplayTags.Find).OfType<NetGameplayTag>()];

        // The game's tag list has no Animation.Steering.LockTorsoRotation.
        Assert.Equal(GrabbedEffects.Block.GrantedTags.Count, tags.Length);
        WorldState state = first.Raid.State;
        GrabRemovalShown removable = new(CurrentInteractionState.Idle, GrabRemovalInteraction.HoldSeconds);
        Assert.Equal(1, Count(second, Bunches.Actor(0, writer =>
        {
            state.PawnStatusContent(PlayerStateStatus.Crabbed).Write(writer);
            state.ObservedAttributesContent(first.Player, health, health, maxSpeed: GrabbedEffects.SlowMaxSpeedModifier).Write(writer);
            state.TagCountChange(first.Player, [], tags).Write(writer);
            state.GrabRemovalContent(first.Player, removable, GrabRemovalShown.Disabled).Write(writer);
        })));

        // Let go, the raider runs again and cannot be grabbed for a while, which ends too.
        NetGameplayTag[] released = [.. GrabbedEffects.Release.GrantedTags.Select(TestGameData.Data.GameplayTags.Find).OfType<NetGameplayTag>()];
        Assert.NotEmpty(released);
        first.Member.Grabs.Release(1, first.Raid.WorldSeconds(at));
        second.Service(at += 0.05);
        second.Service(at += 0.05);
        Assert.Equal(1, Count(second, Bunches.Actor(0, writer =>
        {
            state.PawnStatusContent(PlayerStateStatus.Alive).Write(writer);
            state.ObservedAttributesContent(first.Player, health, health, maxSpeed: SpeedAttributes.Default.MaxSpeed).Write(writer);
            state.TagCountChange(first.Player, tags, released).Write(writer);
            state.GrabRemovalContent(first.Player, GrabRemovalShown.Disabled, removable).Write(writer);
        })));

        ChannelBunch over = Bunches.Actor(0, state.TagCountChange(first.Player, released, []).Write);
        Assert.Equal(0, Count(second, over));
        second.Service(at += GrabbedEffects.Release.Duration!.Value);
        second.Service(at + 0.05);
        Assert.Equal(1, Count(second, over));
    }

    [Fact]
    public void A_held_raider_neither_fires_nor_reloads()
    {
        (ScriptedPlayer session, double at, uint frame) = Ready(WeaponTests.WithWeapons());
        RaidWeapons weapons = session.Member.Weapons;
        Assert.True(session.Member.Grabs.Grab(1, session.Raid.WorldSeconds(at)));
        Frames(session, ref frame, Press);
        Frames(session, ref frame, Reload);
        Assert.Equal((0, false), (weapons.ShotsFired, weapons.HeldItem.Reloading));

        session.Member.Grabs.Release(1, session.Raid.WorldSeconds(at));
        Frames(session, ref frame, Press);
        Frames(session, ref frame, 0);
        Assert.Equal(1, weapons.ShotsFired);
    }

    [Fact]
    public void A_bite_of_the_raids_tick_hurts_whom_it_holds()
    {
        (ScriptedPlayer session, _, _) = Ready();
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc tick = arcs.Spawn(Arcs.Tick, session.Member.Spawn.Location, default)!;
        ulong target = session.Raid.State.FindPlayer(session.Member.Id)!.AiTarget;
        PlayerVitals vitals = session.Member.Vitals;
        double before = vitals.Health + vitals.Shield.Health;

        Assert.False(arcs.Grabs!.Holds(tick, target));
        Assert.True(arcs.Grabs.Grab(tick, target));
        arcs.Grabs.Bite(tick, target, tick.Location);
        Assert.True(vitals.Health + vitals.Shield.Health < before);

        arcs.Grabs.Release(tick, target);
        Assert.False(arcs.Grabs.Holds(tick, target));
        Assert.False(arcs.Grabs.Grab(tick, 0xDEAD));
    }

    [Fact]
    public void An_arc_holds_on_from_where_it_is_not_from_where_it_spawned()
    {
        (ScriptedPlayer session, double at, uint frame) = Ready();
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D feet = session.Member.Motion!.Motion.Position;
        double yaw = Assert.IsType<double>(session.Member.Motion.Motion.Yaw);

        // It comes from behind the player, who is behind it in the end.
        WorldArc arc = arcs.Spawn(Arcs.Wasp, Ahead(feet, -4000), default)!;
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Combat, session.Channels));
        for (int step = 0; step < 100 && ArcRoutes.Distance(arcs.Pose(arc).Location, arc.Location) < 1000; step++)
        {
            session.Raid.Tick(at += 0.1);
        }

        Assert.True(ArcRoutes.Distance(arcs.Pose(arc).Location, arc.Location) >= 1000);
        session.Input(frame, frame + 3, position: Ahead(arcs.Pose(arc).Location, -400) with { Z = feet.Z });
        Assert.True(arcs.Grabs!.Grab(arc, session.Raid.State.FindPlayer(session.Member.Id)!.AiTarget));
        Assert.Equal((0, GrabSides.Front), (session.Member.Grabs.PlaceOf(arc.Index), session.Member.Grabs.Sides));
        return;

        Vector3D Ahead(Vector3D place, double by) => new(place.X + (Math.Cos(yaw) * by), place.Y + (Math.Sin(yaw) * by), feet.Z + 300);
    }

    [Fact]
    public void One_who_vanishes_while_held_is_let_go()
    {
        (ScriptedPlayer session, _, _) = Ready();
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc tick = arcs.Spawn(Arcs.Tick, session.Member.Spawn.Location, default)!;
        ulong target = session.Raid.State.FindPlayer(session.Member.Id)!.AiTarget;
        Assert.True(arcs.Grabs!.Grab(tick, target));
        Assert.Equal(AdminRefusal.None, session.Channels.Vanish(true, out _));
        Assert.False(arcs.Grabs.Holds(tick, target));
        arcs.Grabs.Release(tick, target);
        Assert.False(session.Member.Grabs.HeldBy(tick.Index));
    }

    private static (PlayerGrabs Grabs, PlayerVitals Vitals) Grabs()
    {
        RaidInventory inventory = new(TestGameData.Items, InventoryTests.StandardLoadout());
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage, inventory, TestGameData.Data.PlayerDowned);
        return (new PlayerGrabs(vitals), vitals);
    }

    // A possessed player past the spawn-in effect, with its abilities granted.
    private static (ScriptedPlayer Session, double At, uint Frame) Ready(PlayerLoadout? loadout = null)
    {
        ScriptedPlayer session = new(loadout: loadout ?? InventoryTests.StandardLoadout());
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        for (int step = 0; step < 10; step++)
        {
            Frames(session, ref frame, 0);
            session.Service(at = Math.Max(at + 0.1, 100 + SpawnInEffect.Seconds + (0.1 * step)));
        }

        return (session, at, frame);
    }

    // Three standing input frames, with these weapon controls on the last one, and one more so that it is simulated.
    private static void Frames(ScriptedPlayer session, ref uint frame, ulong weaponFlags)
    {
        session.Input(frame, frame + 3, position: session.Member.Spawn.Location, weaponFlags: weaponFlags);
        session.Input(frame + 3, frame + 4, position: session.Member.Spawn.Location, weaponFlags: weaponFlags & ~(1UL << WeaponProtocol.FirePressedBit));
        frame += 4;
    }

    // The class default the client was given for an effect.
    private static ulong EffectDefault(ScriptedPlayer session, GameplayEffectDefinition effect)
    {
        AbilityGrant grant = WorldState.EffectClass(effect.EffectClass);
        return session.Sent.Where(bunch => bunch.PackageExports)
            .SelectMany(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values.OfType<StaticObjectExport>())
            .First(record => record.Path == $"Default__{grant.ClassName}").Guid;
    }

    // The current values of the speed attribute the client was sent.
    private static List<float> Speeds(ScriptedPlayer session) =>
        [.. InventoryTests.AttributeDeliveries(session).Select(values => values.GetValueOrDefault($"{PropertyNames.MaxSpeedModifier}.{PropertyNames.CurrentValue}")).OfType<float>()];

    private static int Count(ScriptedPlayer session, StableSubobjectContent content) => Count(session, Bunches.Actor(ChannelLayout.Pawn, content.Write));

    // Bunches the client got with this payload, on whatever channel.
    private static int Count(ScriptedPlayer session, ChannelBunch expected) => session.Sent.Count(bunch => !bunch.PackageExports
        && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload));
}
