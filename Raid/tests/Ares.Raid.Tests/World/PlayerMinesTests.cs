using System.Numerics;
using Ares.Common.Game.Skills;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The mines raiders put down as clients get them: what they are shown, who may disarm one and whom a burst hurts.</summary>
public sealed class PlayerMinesTests
{
    private const long Self = 42;
    private const long Other = 43;

    // Steps of 50 ms after which a hold has disarmed a mine, and one before that.
    private const int Disarmed = 50;
    private const int Holding = 20;

    // The primary control: up, held and just pressed.
    private const ulong Up = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Down = Up | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Pressed = Down | (1UL << WeaponProtocol.FirePressedBit);

    [Fact]
    public void A_client_gets_a_mine_near_it_with_the_interaction_that_disarms_it()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        RaidMine far = Place(session, at, Other, session.Raid.GameData.Mines.CullDistance + 1000);
        RaidMine near = Place(session, at, Other);
        Run(session, ref frame, ref at, 8);

        ChannelBunch opened = Assert.Single(session.Sent, bunch => bunch.Opened && session.Raid.Channels.Mines.Contains(bunch.Channel));
        MineBunches bunches = session.Raid.MineBunches;
        Assert.Equal((0, 1), (Count(session, bunches.InteractionBunch(far, 0)), Count(session, bunches.InteractionBunch(near, 0))));
        Assert.Equal(opened.Channel, session.Sent.Last(bunch => Alike(bunch, bunches.InteractionBunch(near, 0))).Channel);
        Assert.Equal(1, Count(session, MineBunches.ComponentExportBunch(near.Index)));
    }

    [Theory]
    [InlineData(Self, false, false, true)]
    [InlineData(Self, false, true, true)]
    [InlineData(Other, false, false, false)]
    [InlineData(Other, false, true, true)]
    [InlineData(Other, true, false, false)]
    [InlineData(Other, true, true, false)]
    public void The_owner_and_foes_with_the_skill_disarm_a_mine_but_the_squad_does_not(long owner, bool squad, bool skilled, bool disarms)
    {
        ScriptedPlayer session = Ready(out uint frame, out double at, squad, skilled);
        RaidMine mine = Place(session, at, owner);
        Run(session, ref frame, ref at, 8);
        session.Sent.Clear();
        Press(session, ref frame, MineBunches.DisarmInteraction(mine.Index));
        Run(session, ref frame, ref at, Holding);
        Assert.Equal(MinePhase.Standing, session.Raid.Mines.All[mine.Index].Phase);
        Run(session, ref frame, ref at, Disarmed - Holding);

        RaidMine after = session.Raid.Mines.All[mine.Index];
        Assert.Equal(disarms ? MinePhase.Disarmed : MinePhase.Standing, after.Phase);
        Assert.Equal(disarms ? 1 : 0, Destroyed(session));
        Assert.Equal(disarms ? 1 : 0, Left(session).Count);
        if (disarms)
        {
            Assert.Equal(LastInteractionEvent.Succeeded, session.Member.Motion!.Interaction?.Event);
        }
    }

    [Fact]
    public void A_disarmed_mine_of_every_kind_makes_way_for_its_item()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        foreach (JumpMineDefinition kind in TestGameData.Data.Items.JumpMines)
        {
            RaidMine mine = PlaceAt(session, session.Raid.WorldSeconds(at), Self, kind: other => other == kind);
            Run(session, ref frame, ref at, 8);
            session.Sent.Clear();
            Press(session, ref frame, MineBunches.DisarmInteraction(mine.Index));
            Run(session, ref frame, ref at, Disarmed);

            // The client is told no reason for its end.
            RaidMine after = session.Raid.Mines.All[mine.Index];
            MineBunches bunches = session.Raid.MineBunches;
            Assert.Equal((kind.TechnicalName, MinePhase.Disarmed), (after.Mine.TechnicalName, after.Phase));
            Assert.Equal((1, 0, 0), (Destroyed(session), Count(session, bunches.EndBunch(after, 0)), Count(session, bunches.EndBunch(after with { Phase = MinePhase.Burst }, 0))));

            WorldPickup left = Left(session)[^1];
            Assert.Equal((TestGameData.Data.Items.ByTechnicalName[kind.TechnicalName].UsableIndex, 1, 1.0), (left.Item.AssetIndex, left.Item.Amount, left.Item.Durability));
            Assert.InRange(ArcRoutes.Distance(left.Location, mine.Location), 0, 5);
            Assert.True(session.Channels.HasPickup(left.Index));
        }

        Assert.Equal(TestGameData.Data.Items.JumpMines.Length, Left(session).Count);
    }

    [Fact]
    public void Everybody_near_a_disarmed_mine_sees_its_item_and_the_first_one_to_take_it_has_it()
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        ScriptedPlayer player = raid.First;
        RaidMine mine = PlaceAt(player, raid.World, Self);
        raid.Run(2);
        foe.Sent.Clear();
        raid.Press(player, MineBunches.DisarmInteraction(mine.Index));
        raid.Run(JumpMineTrigger.DisarmDuration + 1);

        WorldPickup left = Assert.Single(Left(player));
        Assert.Equal(1, Destroyed(foe));
        Assert.True(player.Channels.HasPickup(left.Index));
        Assert.True(foe.Channels.HasPickup(left.Index));

        HashSet<ushort> item = [left.Item.AssetIndex];
        int carried = foe.Member.Inventory.Carrying(item);
        raid.Press(foe, left.Interaction);
        raid.Run(0.5);
        Assert.Equal(carried + 1, foe.Member.Inventory.Carrying(item));
        Assert.NotNull(player.Raid.Pickups.All[left.Index].PickedUpBy);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Who_moves_or_goes_down_disarms_nothing(bool moves)
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        RaidMine mine = Place(session, at, Self);
        Run(session, ref frame, ref at, 8);
        Press(session, ref frame, MineBunches.DisarmInteraction(mine.Index));
        Run(session, ref frame, ref at, Holding);
        if (moves)
        {
            session.Input(frame, ++frame, position: session.Member.Spawn.Location, forward: PendulumInput.MovementAxisMaximum);
        }
        else
        {
            Assert.True(session.Member.Vitals.Down());
        }

        Run(session, ref frame, ref at, Disarmed);
        Assert.Equal(MinePhase.Standing, session.Raid.Mines.All[mine.Index].Phase);
        Assert.Equal(LastInteractionEvent.Failed, session.Member.Motion!.Interaction?.Event);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Input_that_arrives_only_after_the_hold_disarms_the_mine_unless_the_player_moved(bool moved)
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        RaidMine mine = Place(session, at, Self);
        Run(session, ref frame, ref at, 8);
        Press(session, ref frame, MineBunches.DisarmInteraction(mine.Index));
        Run(session, ref frame, ref at, Holding);

        // Nothing arrives until the hold would be over.
        for (int step = Holding; step < Disarmed; step++)
        {
            session.Service(at += 0.05);
        }

        Assert.Equal(MinePhase.Standing, session.Raid.Mines.All[mine.Index].Phase);
        session.Input(frame, ++frame, position: session.Member.Spawn.Location, forward: moved ? PendulumInput.MovementAxisMaximum : null);
        Run(session, ref frame, ref at, 1);
        Assert.Equal(moved ? MinePhase.Standing : MinePhase.Disarmed, session.Raid.Mines.All[mine.Index].Phase);
        Assert.Equal(moved ? LastInteractionEvent.Failed : LastInteractionEvent.Succeeded, session.Member.Motion!.Interaction?.Event);
    }

    [Theory]
    [InlineData("stunned")]
    [InlineData("pushed")]
    [InlineData("disconnects")]
    public void Who_is_stopped_while_disarming_leaves_the_mine_to_the_others(string what)
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        ScriptedPlayer player = raid.First;
        RaidMine mine = PlaceAt(player, raid.World, Self);
        raid.Run(2);
        raid.Press(player, MineBunches.DisarmInteraction(mine.Index));
        raid.Run(0.5);
        Assert.Equal(LastInteractionEvent.Started, player.Member.Motion!.Interaction?.Event);
        if (what == "disconnects")
        {
            raid.Disconnect(player);
        }
        else
        {
            player.Suffer(what);
            raid.Run(0.3);
            Assert.Equal(LastInteractionEvent.Failed, player.Member.Motion!.Interaction?.Event);
        }

        raid.Run(JumpMineTrigger.DisarmDuration + 0.5);
        Assert.Equal(MinePhase.Standing, player.Raid.Mines.All[mine.Index].Phase);
        raid.Press(foe, MineBunches.DisarmInteraction(mine.Index));
        raid.Run(JumpMineTrigger.DisarmDuration + 0.5);
        Assert.Equal(MinePhase.Disarmed, foe.Raid.Mines.All[mine.Index].Phase);
    }

    [Fact]
    public void Others_see_who_disarms_a_mine_and_cannot_disarm_it_meanwhile()
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        ScriptedPlayer watcher = raid.First;
        ulong interaction = MineBunches.DisarmInteraction(PlaceAt(watcher, raid.World, Self).Index);
        raid.Run(2);
        watcher.Sent.Clear();
        raid.Press(foe, interaction);
        raid.Run(0.5);

        RaidMine held = watcher.Raid.MineOf(interaction, interaction: true)!;
        Assert.Equal((CurrentInteractionState.Ongoing, Other), (held.Interaction, held.Hold?.Player));
        Assert.Equal(1, Count(watcher, watcher.Raid.MineBunches.InteractionBunch(held, 0)));
        Assert.True(((IPlayerChannelsContext)watcher.Channels).HasInteraction(interaction));

        raid.Press(watcher, interaction);
        raid.Run(JumpMineTrigger.DisarmDuration - 0.2);
        Assert.Equal(MinePhase.Disarmed, foe.Raid.Mines.All[held.Index].Phase);
        Assert.Equal((LastInteractionEvent.Succeeded, null), (foe.Member.Motion!.Interaction?.Event, watcher.Member.Motion!.Interaction?.Event));
        raid.Run(1);
        Assert.Single(Left(foe));
    }

    [Fact]
    public void Others_see_that_a_mine_is_free_again_once_who_disarmed_it_was_stopped()
    {
        ScriptedRaiders raid = Pair(out ScriptedPlayer foe);
        ScriptedPlayer watcher = raid.First;
        RaidMine mine = PlaceAt(watcher, raid.World, Self);
        raid.Run(2);
        raid.Press(foe, MineBunches.DisarmInteraction(mine.Index));
        raid.Run(0.5);
        watcher.Sent.Clear();
        foe.Suffer("stunned");
        raid.Run(0.3);
        Assert.Equal(CurrentInteractionState.Idle, watcher.Raid.Mines.All[mine.Index].Interaction);
        Assert.Equal(1, Count(watcher, watcher.Raid.MineBunches.InteractionBunch(mine, 0)));
    }

    [Fact]
    public void A_mine_that_goes_off_ends_its_disarming()
    {
        ScriptedRaiders raid = Pair(out _);
        ScriptedPlayer player = raid.First;
        RaidMine mine = PlaceAt(player, raid.World, Self, 150);
        raid.Run(2);
        raid.Press(player, MineBunches.DisarmInteraction(mine.Index));
        raid.Run(0.5);
        Assert.True(player.Raid.Mines.Hit(mine.Index, 1000, Other, raid.World));
        raid.Run(0.2);
        Assert.Equal(LastInteractionEvent.Failed, player.Member.Motion!.Interaction?.Event);

        raid.Run(JumpMineTrigger.DisarmDuration);
        Assert.Equal(MinePhase.Burst, player.Raid.Mines.All[mine.Index].Phase);
    }

    [Fact]
    public void A_press_out_of_reach_of_a_mine_disarms_nothing()
    {
        ScriptedRaiders raid = Pair(out _);
        ScriptedPlayer player = raid.First;
        RaidMine mine = PlaceAt(player, raid.World, Self, 500);
        raid.Run(2);
        raid.Press(player, MineBunches.DisarmInteraction(mine.Index));
        raid.Run(JumpMineTrigger.DisarmDuration + 0.5);
        Assert.StartsWith("OutOfReach", Assert.Single(player.Channels.RefusedInteractionRequests), StringComparison.Ordinal);
        Assert.Equal(MinePhase.Standing, player.Raid.Mines.All[mine.Index].Phase);
    }

    [Fact]
    public void Of_a_mine_somebody_disarmed_before_a_client_gets_only_the_item()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        RaidMine mine = Place(session, at, Self);
        Assert.True(session.Raid.Disarm(mine.Index, Self, session.Raid.WorldSeconds(at)));
        Run(session, ref frame, ref at, 30);

        Assert.DoesNotContain(session.Sent, bunch => bunch.Opened && session.Raid.Channels.Mines.Contains(bunch.Channel));
        Assert.True(session.Channels.HasPickup(Assert.Single(Left(session)).Index));
    }

    [Fact]
    public void A_client_sees_a_mine_go_off_jump_and_burst_and_its_owner_is_hurt_too()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        // Beside them: one below their feet would burst at once, on them.
        RaidMine mine = Place(session, at, Self, 300);
        Run(session, ref frame, ref at, 8);
        session.Sent.Clear();
        Assert.True(session.Raid.Mines.Hit(mine.Index, 1000, Self, session.Raid.WorldSeconds(at)));
        Run(session, ref frame, ref at, 1);
        MineBunches bunches = session.Raid.MineBunches;
        Assert.Equal((1, 0), (Count(session, bunches.TargetFoundBunch(0)), Moves(session)));

        Run(session, ref frame, ref at, 10);
        Assert.Equal(MinePhase.Flying, session.Raid.Mines.All[mine.Index].Phase);
        // It has flown for 0.4 s, and its movements are at least 0.1 s apart.
        Assert.InRange(Moves(session), 2, 4);
        Assert.True(session.Member.Vitals.IsFullHealth);

        Run(session, ref frame, ref at, 14);
        RaidMine burst = session.Raid.Mines.All[mine.Index];
        Assert.Equal(MinePhase.Burst, burst.Phase);
        Assert.Equal((1, 1), (Count(session, bunches.TargetFoundBunch(0)), Count(session, bunches.EndBunch(burst, 0))));
        Assert.Single(session.Sent, bunch => bunch.CloseReason == Bunches.Destroyed && session.Raid.Channels.Mines.Contains(bunch.Channel));
        Assert.False(session.Member.Vitals.IsFullHealth);
    }

    [Fact]
    public void A_mine_a_raider_puts_down_with_their_controls_bursts_on_the_foe_who_runs_past_it()
    {
        Assert.SkipWhen(TestGameData.Data.Items.JumpMines.IsEmpty, "The game data has no mines.");
        JumpMineDefinition mine = TestGameData.Data.Items.JumpMines.First(mine => mine is { HoldDuration: > 0, ConsumedOnUse: true, Burst.Blast.Damage: not null });
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        ScriptedPlayer session = new(
            loadout: HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[mine.TechnicalName].AssetId, 2),
            collision: ScriptedClient.Map((spawn with { Z = spawn.Z - 11 }, new Vector3(9000, 9000, 10))))
        { Camera = (160, Math.PI / 4) };
        session.Possess();
        ScriptedPlayer foe = new(session, Other);
        foe.Possess();
        (uint frame, double at) = session.Settle(30, 100, spawn);
        // Behind the one with the mine and beside their way.
        Vector3D start = spawn with { X = spawn.X - 1800, Y = spawn.Y + 250 };
        (uint foeFrame, _) = foe.Settle(30, 100, start);
        at += SpawnInEffect.Seconds;

        RaidInventory inventory = session.Member.Inventory;
        session.Equip(frame + 1, session.Player.HeldItems[inventory.Containers[inventory.Belt].Items[0]!.Id], 1);
        Both(60, _ => Up, runs: false);
        Both(60, step => step == 0 ? Pressed : Down, runs: false);
        RaidMine placed = Assert.Single(session.Raid.Mines.All);
        Assert.Equal((MinePhase.Standing, Self), (placed.Phase, placed.Owner.Id));
        Assert.InRange(placed.Location.X, spawn.X + 100, spawn.X + 220);
        Assert.Equal(1, inventory.Containers[inventory.Belt].Items[0]!.Amount);

        // Both clients have it, and nobody who stands sets it off.
        Both(120, _ => Up, runs: false);
        MineBunches bunches = session.Raid.MineBunches;
        Assert.Equal((1, 1), (Count(session, bunches.InteractionBunch(placed, 0)), Count(foe, bunches.InteractionBunch(placed, 0))));
        Assert.Equal(MinePhase.Standing, session.Raid.Mines.All[0].Phase);
        Assert.True(foe.Member.Vitals.IsFullHealth);

        Both(200, _ => Up, runs: true);
        Assert.Equal(MinePhase.Burst, session.Raid.Mines.All[0].Phase);
        Assert.Equal(1, Count(foe, bunches.TargetFoundBunch(0)));
        Assert.False(foe.Member.Vitals.IsFullHealth);
        return;

        // One frame of both clients at a time, until the mine burst.
        void Both(int steps, Func<int, ulong> controls, bool runs)
        {
            for (int step = 0; step < steps && session.Raid.Mines.All is not [{ Gone: true }]; step++)
            {
                session.Input(frame, ++frame, position: spawn, weaponFlags: controls(step));
                foe.Input(foeFrame, ++foeFrame, position: runs ? foe.NextPosition : start, forward: runs ? (sbyte)126 : (sbyte)0,
                    buttons: runs ? MovementButtons.Sprint : MovementButtons.None);
                session.Service(at);
                foe.Service(at);
                at += PawnBlackboard.TickSeconds;
            }
        }
    }

    [Fact]
    public void A_burst_hurts_an_arc_beside_the_mine()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Turret, spawn with { X = spawn.X + 2300 }, default)!;
        ArcHealth health = session.Raid.Arcs.Health(arc)!;
        double full = health.Health.Sum();
        RaidMine mine = Place(session, at, Self, 2000);
        Run(session, ref frame, ref at, 8);
        Assert.Equal(full, health.Health.Sum());

        Assert.True(session.Raid.Mines.Hit(mine.Index, 1000, Self, session.Raid.WorldSeconds(at)));
        Run(session, ref frame, ref at, 25);
        Assert.Equal(MinePhase.Burst, session.Raid.Mines.All[mine.Index].Phase);
        Assert.True(health.Health.Sum() < full);
        Assert.True(session.Member.Vitals.IsFullHealth);
    }

    [Fact]
    public void A_mine_that_pushes_throws_back_its_owner_and_an_arc_without_hurting_them()
    {
        Assert.SkipWhen(TestGameData.Data.Items.JumpMines.All(mine => mine.Burst.Push is null), "The game data has no mine that pushes.");
        ScriptedPlayer session = Ready(out uint frame, out double at);
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 800, spawn.Y, spawn.Z + 300), default)!;
        double full = session.Raid.Arcs.Health(arc)!.Health.Sum();
        RaidMine mine = Place(session, at, Self, 400, mine => mine.Burst.Push is not null);
        Run(session, ref frame, ref at, 8);

        Assert.True(session.Raid.Mines.Hit(mine.Index, 1000, Self, session.Raid.WorldSeconds(at)));
        double before = 0;
        for (int step = 0; step < 40 && !session.Raid.Mines.All[mine.Index].Gone; step++)
        {
            before = session.Raid.Arcs.Pose(arc).Location.X;
            Assert.Null(session.Channels.SimulatedCharacter!.Value.Knockback);
            Run(session, ref frame, ref at, 1);
        }

        Run(session, ref frame, ref at, 5);
        KnockbackState thrown = Assert.NotNull(session.Channels.SimulatedCharacter!.Value.Knockback);
        Assert.Equal(mine.Mine.Burst.Push!.Force, thrown.Push.Strength);
        Assert.True(thrown.Push.Direction.X < 0);
        Assert.True(session.Raid.Arcs.Pose(arc).Location.X > before + 20);
        Assert.True(session.Member.Vitals.IsFullHealth);
        Assert.Equal(full, session.Raid.Arcs.Health(arc)!.Health.Sum());
    }

    [Fact]
    public void No_mine_does_anything_to_a_raider_in_the_pod_of_an_extraction_capsule()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        session.Member.Sheltered = true;
        foreach (JumpMineDefinition kind in TestGameData.Data.Items.JumpMines)
        {
            SetOff(session, kind, ref frame, ref at);
            Assert.True(session.Member.Vitals.IsFullHealth);
            Assert.Null(session.Channels.SimulatedCharacter!.Value.Knockback);
            Assert.False(session.Member.Electrification.IsStunned(session.Raid.WorldSeconds(at)));
            Assert.Null(session.Member.Gas.SinceAt(session.Raid.WorldSeconds(at)));
        }
    }

    // Shoots a mine of a kind beside the player and lets it burst.
    private static void SetOff(ScriptedPlayer session, JumpMineDefinition kind, ref uint frame, ref double at)
    {
        RaidMine mine = Place(session, at, Self, 200, other => other == kind);
        Assert.True(session.Raid.Mines.Hit(mine.Index, 1000, Self, session.Raid.WorldSeconds(at)));
        for (int step = 0; step < 40 && !session.Raid.Mines.All[mine.Index].Gone; step++)
        {
            Run(session, ref frame, ref at, 1);
        }

        Assert.True(session.Raid.Mines.All[mine.Index].Gone);
        Run(session, ref frame, ref at, 5);
    }

    [Fact]
    public void A_mine_that_stuns_stops_its_owner_and_an_arc_for_a_while_without_hurting_them()
    {
        Assert.SkipWhen(TestGameData.Data.Items.JumpMines.All(Hurts), "The game data has no mine that stuns.");
        ScriptedPlayer session = Ready(out uint frame, out double at);
        Vector3D spawn = session.Member.Spawn.Location;
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc near = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 300, spawn.Y, spawn.Z + 300), default)!;
        WorldArc far = arcs.Spawn(Arcs.Wasp, new Vector3D(spawn.X + 3000, spawn.Y, spawn.Z + 300), default)!;
        RaidMine mine = Place(session, at, Self, 200, mine => !Hurts(mine));
        Run(session, ref frame, ref at, 8);

        Assert.True(session.Raid.Mines.Hit(mine.Index, 1000, Self, session.Raid.WorldSeconds(at)));
        for (int step = 0; step < 40 && !session.Raid.Mines.All[mine.Index].Gone; step++)
        {
            Assert.False(arcs.IsStunned(near));
            Run(session, ref frame, ref at, 1);
        }

        double burst = at;
        double height = arcs.Pose(near).Location.Z;
        Assert.Equal((true, false), (arcs.IsStunned(near), arcs.IsStunned(far)));
        Assert.True(session.Member.Electrification.IsStunned(session.Raid.WorldSeconds(at)));
        Assert.Equal(ElectrifiedEffects.JoltMineStun, session.Member.Electrification.Stun);
        Run(session, ref frame, ref at, 40);
        Assert.True(arcs.Pose(near).Location.Z < height - 100);
        Assert.True(session.Member.Vitals.IsFullHealth);
        Assert.True(session.Member.Electrification.IsStunned(session.Raid.WorldSeconds(at)));

        Run(session, ref frame, ref at, (int)((7.5 - (at - burst)) / 0.05));
        Assert.False(arcs.IsStunned(near));
        Assert.False(session.Member.Electrification.IsStunned(session.Raid.WorldSeconds(at)));
        return;

        static bool Hurts(JumpMineDefinition mine) => mine.Burst.Blast is not { Damage: null };
    }

    [Fact]
    public void A_mine_near_the_client_takes_the_channel_of_the_farthest_when_all_are_taken()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        int channels = Enumerable.Range(0, ushort.MaxValue).Count(session.Raid.Channels.Mines.Contains);
        double start = at;
        RaidMine[] first = [.. Enumerable.Range(0, channels).Select(index => Place(session, start, Other, 2000 + (index * 10)))];
        Run(session, ref frame, ref at, 40);
        MineBunches bunches = session.Raid.MineBunches;
        Assert.All(first, mine => Assert.Equal(1, Count(session, bunches.InteractionBunch(mine, 0))));

        // One beyond all of them waits.
        RaidMine beyond = Place(session, at, Other, 5000);
        Run(session, ref frame, ref at, 40);
        Assert.Equal(0, Count(session, bunches.InteractionBunch(beyond, 0)));
        Assert.DoesNotContain(session.Sent, Closed);

        RaidMine near = Place(session, at, Other, 1000);
        Run(session, ref frame, ref at, 40);
        Assert.Equal((1, 0), (Count(session, bunches.InteractionBunch(near, 0)), Count(session, bunches.InteractionBunch(beyond, 0))));
        int farthest = session.Sent.Last(bunch => Alike(bunch, bunches.InteractionBunch(first[^1], 0))).Channel;
        Assert.Equal(farthest, Assert.Single(session.Sent, Closed).Channel);
        return;

        bool Closed(ChannelBunch bunch) => bunch.CloseReason == Bunches.Relevancy && session.Raid.Channels.Mines.Contains(bunch.Channel);
    }

    [Fact]
    public void A_bullet_that_hits_a_mine_sets_it_off()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at, armed: true);
        RaidMine mine = Place(session, at, Other);
        Run(session, ref frame, ref at, 8);
        Vector3D there = mine.Location;
        HitResult result = new()
        {
            BlockingHit = true,
            Location = there,
            ImpactPoint = there,
            TraceStart = there with { X = there.X - 500 },
            TraceEnd = there with { X = there.X + 500 },
        };
        BulletHit hit = new BulletHit(Self, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.World, MineBunches.Guid(mine.Index), null, result, 19000, there, at)
            .FromHand(session.Raid);
        IBulletHitSink sink = session.Raid.BulletHits.Sink!;

        sink.Hit(hit with { Actor = MineBunches.Guid(mine.Index + 1) });
        sink.Hit(hit with { Shot = null });
        Assert.Equal(MinePhase.Standing, session.Raid.Mines.All[mine.Index].Phase);
        sink.Hit(hit);
        Assert.Equal(MinePhase.Triggered, session.Raid.Mines.All[mine.Index].Phase);
    }

    // A mine with a burst that hurts, unless another kind is asked for, beside the raider or this far from them, put down by one of the raiders.
    private static RaidMine Place(ScriptedPlayer session, double at, long owner, double ahead = 0, Func<JumpMineDefinition, bool>? kind = null) =>
        PlaceAt(session, session.Raid.WorldSeconds(at), owner, ahead, kind);

    private static RaidMine PlaceAt(ScriptedPlayer session, double world, long owner, double ahead = 0, Func<JumpMineDefinition, bool>? kind = null)
    {
        JumpMineDefinition definition = TestGameData.Data.Items.JumpMines.First(kind ?? (mine => mine.Burst.Blast?.Damage is not null));
        Vector3D spawn = session.Member.Spawn.Location;
        Vector3D place = spawn with { X = spawn.X + ahead };
        uint pawn = checked((uint)(session.Raid.State.FindPlayer(owner)?.Pawn ?? 0));
        return session.Raid.Mines.Place(new RoundShooter(owner, pawn, 0, place, false), new PlacedMine(definition, new DeployPlacement(place, default), 0), world);
    }

    // Two raiders of different squads in one place, both of whom may disarm a mine of the first.
    private static ScriptedRaiders Pair(out ScriptedPlayer foe)
    {
        Assert.SkipWhen(TestGameData.Data.Items.JumpMines.IsEmpty, "The game data has no mines.");
        ScriptedRaiders raid = new(new ScriptedPlayer(loadout: InventoryTests.StandardLoadout()));
        foe = raid.Join(Other, InventoryTests.StandardLoadout() with
        {
            UserId = Other,
            Skills = [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.MineDisarm))],
        });
        raid.StandAt(foe, raid.First.Member.Spawn.Location);
        return raid;
    }

    // A possessed player past the spawn-in effect, who may be in one squad with the other raider.
    private static ScriptedPlayer Ready(out uint frame, out double at, bool squad = false, bool skilled = false, bool armed = false)
    {
        Assert.SkipWhen(TestGameData.Data.Items.JumpMines.IsEmpty, "The game data has no mines.");
        SkillRank[] skills = skilled ? [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.MineDisarm))] : [];
        ScriptedPlayer session = new(loadout: (armed ? WeaponTests.WithWeapons() : InventoryTests.StandardLoadout()) with { Skills = skills }, party: squad ? [Self, Other] : null);
        session.Possess();
        if (squad)
        {
            new ScriptedPlayer(session, Other, reserved: true).Possess();
        }

        (frame, at) = session.Settle(30, 100);
        at += SpawnInEffect.Seconds;
        Run(session, ref frame, ref at, 8);
        return session;
    }

    private static void Run(ScriptedPlayer session, ref uint frame, ref double at, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
            session.Service(at += 0.05);
            frame += 3;
        }
    }

    private static void Press(ScriptedPlayer session, ref uint frame, ulong target)
    {
        session.Input(frame, frame + 3, target, target, session.Member.Spawn.Location);
        session.Input(frame + 3, frame + 4, position: session.Member.Spawn.Location);
        frame += 4;
    }

    // The places of a flying mine the client got.
    private static int Moves(ScriptedPlayer session) =>
        session.Sent.Count(bunch => bunch is { Sequence: null, CloseReason: null } && session.Raid.Channels.Mines.Contains(bunch.Channel));

    // The mines the client saw destroyed.
    private static int Destroyed(ScriptedPlayer session) =>
        session.Sent.Count(bunch => bunch.CloseReason == Bunches.Destroyed && session.Raid.Channels.Mines.Contains(bunch.Channel));

    // The items disarmed mines left, oldest first.
    private static List<WorldPickup> Left(ScriptedPlayer session) => [.. session.Raid.Pickups.All.Where(pickup => pickup.Left)];

    // Bunches the client got with this content, on whatever channel.
    private static int Count(ScriptedPlayer session, ChannelBunch expected) => session.Sent.Count(bunch => Alike(bunch, expected));

    private static bool Alike(ChannelBunch bunch, ChannelBunch expected) => bunch.PayloadBits == expected.PayloadBits
        && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);
}
