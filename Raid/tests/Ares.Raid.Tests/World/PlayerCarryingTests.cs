using Ares.Common.Game.Inventory;
using Ares.Common.Game.Skills;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Raiders with an object in their hands: how they get it, what it keeps them from and what the clients are shown.</summary>
public sealed class PlayerCarryingTests
{
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Fire = Allowed | (1UL << WeaponProtocol.FireDownBit) | (1UL << WeaponProtocol.FirePressedBit);
    private const ulong Reload = 1UL << WeaponProtocol.ReloadDownBit;

    // The movement axis pushed all the way, and the input frames a character lines up for.
    private const int Full = PendulumInput.MovementAxisMaximum;
    private const int AlignmentFrames = 15;

    [Fact]
    public void A_press_on_an_object_brings_it_into_the_hands_and_a_press_on_it_there_puts_it_down()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);

        // The client has the map's own objects by now.
        Run(session, ref frame, ref at, 20);
        session.Sent.Clear();
        int crate = Place(session);
        Run(session, ref frame, ref at, 8);
        Assert.Single(session.Sent, bunch => bunch.Opened && session.Raid.Channels.Carryables.Contains(bunch.Channel));

        session.Sent.Clear();
        Press(session, ref frame, CarryableBunches.CarryInteraction(crate));
        Assert.Null(session.Raid.Carryables.Hands(session.Member.Id).Object);
        Run(session, ref frame, ref at, 20);
        Assert.Equal(crate, session.Raid.Carryables.Hands(session.Member.Id).Object);
        Assert.Equal(1, Count(session, session.Raid.State.Carries(session.Player, crate)));
        Assert.Equal(1, Count(session, session.Raid.State.InteractorAccess(session.Player, SpecialAccess.None with { PutDown = CarryableBunches.DropInteraction(crate) })));
        Assert.Equal(CarriedObject.Held, session.Channels.MovementLoad.Object);

        session.Sent.Clear();
        Press(session, ref frame, CarryableBunches.DropInteraction(crate));
        Assert.True(session.Raid.Carryables.Hands(session.Member.Id).Dropping);
        Run(session, ref frame, ref at, 20);
        Assert.Null(session.Raid.Carryables.Hands(session.Member.Id).Object);
        Assert.Equal(1, Count(session, session.Raid.State.LetsGo(session.Player, 2)));
        Assert.Equal(1, Count(session, session.Raid.State.Carries(session.Player, null)));
        Assert.Equal(1, Count(session, session.Raid.State.InteractorAccess(session.Player, SpecialAccess.None)));
        Assert.Equal(CarriedMovement.None, session.Channels.MovementLoad);
    }

    [Fact]
    public void An_object_out_of_reach_or_in_other_hands_is_not_picked_up()
    {
        ScriptedPlayer first = Ready(out uint frame, out double at);
        int far = Place(first, 1000);
        int crate = Place(first);
        Run(first, ref frame, ref at, 12);
        Press(first, ref frame, CarryableBunches.CarryInteraction(far));
        Run(first, ref frame, ref at, 20);
        Assert.Null(first.Raid.Carryables.Hands(first.Member.Id).Object);

        Assert.True(first.Raid.Carryables.PickUp(crate, 43));
        Press(first, ref frame, CarryableBunches.CarryInteraction(crate));
        Run(first, ref frame, ref at, 20);
        Assert.Null(first.Raid.Carryables.Hands(first.Member.Id).Object);
        Assert.Equal(43, first.Raid.Carryables.All[crate].Carrier);
    }

    /// <summary>The object comes into the hands as long after the raider got near as after any other press.</summary>
    [Fact]
    public void A_button_held_while_walking_up_to_an_object_picks_it_up()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        int crate = Place(session);
        Run(session, ref frame, ref at, 12);
        ulong target = CarryableBunches.CarryInteraction(crate);
        Vector3D near = session.Member.Spawn.Location;
        PressFrom(near with { X = near.X + 500 }, 20);
        Assert.Contains($"0x{target:x} ", Assert.Single(session.Channels.RefusedInteractionRequests), StringComparison.Ordinal);
        Assert.NotEqual(target, session.Member.Motion!.Interaction?.Current);

        PressFrom(near, 2);
        Assert.Equal(target, session.Member.Motion!.Interaction?.Current);
        Assert.Null(session.Raid.Carryables.Hands(session.Member.Id).Object);

        PressFrom(near, 20);
        Assert.Equal(crate, session.Raid.Carryables.Hands(session.Member.Id).Object);
        return;

        void PressFrom(Vector3D feet, int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                session.Input(frame, frame + 3, target, target, feet);
                session.Service(at += 0.05);
                frame += 3;
            }
        }
    }

    [Fact]
    public void A_raider_who_disconnects_while_lining_up_gets_nothing()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        int crate = Place(session);
        Run(session, ref frame, ref at, 12);
        Press(session, ref frame, CarryableBunches.CarryInteraction(crate));
        Run(session, ref frame, ref at, 1);

        session.Channels.Closed();

        Assert.Equal(LastInteractionEvent.Failed, session.Member.Motion!.Interaction?.Event);
        Assert.Null(session.Raid.Carryables.All[crate].Carrier);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(Full, Full, true)]
    [InlineData(Full, 0, true)]
    [InlineData(0, Full / 2, true)]
    [InlineData(0, Full, false)]
    [InlineData(Full, -Full, false)]
    public void Walking_off_while_lining_up_ends_the_reach_but_still_walking_up_does_not(int held, int then, bool gets)
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        int crate = Place(session);
        Run(session, ref frame, ref at, 12);
        Walk(session, ref frame, held, 1, CarryableBunches.CarryInteraction(crate));
        Walk(session, ref frame, then, AlignmentFrames);
        Assert.Null(session.Raid.Carryables.Hands(session.Member.Id).Object);

        // By then the client has the object in hand and may go where it likes.
        Walk(session, ref frame, -Full, 3);
        Run(session, ref frame, ref at, 14);
        Assert.Equal(gets ? crate : null, session.Raid.Carryables.Hands(session.Member.Id).Object);
        Assert.Equal(gets ? LastInteractionEvent.Succeeded : LastInteractionEvent.Failed, session.Member.Motion!.Interaction?.Event);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_raider_who_goes_down_or_is_held_while_lining_up_gets_nothing(bool down)
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        int crate = Place(session);
        Run(session, ref frame, ref at, 12);
        Press(session, ref frame, CarryableBunches.CarryInteraction(crate));
        Assert.True(down ? session.Member.Vitals.Down() : session.Member.Grabs.Grab(1, session.Raid.WorldSeconds(at)));
        Run(session, ref frame, ref at, 14);
        Assert.Equal((null, 0), (session.Raid.Carryables.All[crate].Carrier, session.Raid.Carryables.Hands(session.Member.Id).Changes));
        Assert.Equal(LastInteractionEvent.Failed, session.Member.Motion!.Interaction?.Event);
    }

    [Fact]
    public void Of_two_raiders_who_reach_at_once_one_gets_the_object_and_the_other_fails()
    {
        ScriptedPlayer first = Ready(out uint frame, out double at);
        Vector3D place = first.Member.Spawn.Location;
        ScriptedPlayer second = new(first, 43);
        second.Possess();
        (uint other, at) = second.Settle(30, at, place);
        at += SpawnInEffect.Seconds;
        int crate = Place(first);
        Both(12);
        ulong target = CarryableBunches.CarryInteraction(crate);
        first.Input(frame, ++frame, target, target, place);
        second.Input(other, ++other, target, target, place);
        Both(14);

        WorldCarryables carryables = first.Raid.Carryables;
        Assert.Equal(first.Member.Id, carryables.All[crate].Carrier);
        Assert.Equal((crate, null), (carryables.Hands(first.Member.Id).Object, carryables.Hands(second.Member.Id).Object));
        Assert.Equal((LastInteractionEvent.Succeeded, LastInteractionEvent.Failed), (first.Member.Motion!.Interaction?.Event, second.Member.Motion!.Interaction?.Event));
        return;

        void Both(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                first.Input(frame, frame + 3, position: place);
                second.Input(other, other + 3, position: place);
                (frame, other, at) = (frame + 3, other + 3, at + 0.05);
                first.Service(at);
                second.Service(at);
            }
        }
    }

    [Fact]
    public void A_raider_with_full_hands_neither_fires_nor_reloads()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at, WeaponTests.WithWeapons());
        Hold(session, ref frame, ref at);
        RaidWeapons weapons = session.Member.Weapons;
        int fired = weapons.ShotsFired;
        Frames(session, ref frame, Fire);
        Frames(session, ref frame, Reload);
        Assert.Equal((fired, false), (weapons.ShotsFired, weapons.HeldItem.Reloading));

        Assert.NotNull(session.Raid.Carryables.LetGo(session.Member.Id, session.Raid.WorldSeconds(at)));
        Run(session, ref frame, ref at, 8);
        Frames(session, ref frame, Fire);
        Frames(session, ref frame, 0);
        Assert.Equal(fired + 1, weapons.ShotsFired);
    }

    [Fact]
    public void A_raider_with_full_hands_searches_no_container()
    {
        ScriptedPlayer session = new();
        LootContainer container = LootTests.Cabinet(session);
        (uint frame, double at) = LootTests.Reach(session, container);
        Assert.True(session.Raid.Carryables.PickUp(Place(session), session.Member.Id));
        session.Input(frame, frame + 3, container.Interaction, container.Interaction, container.Prompt);
        session.Service(at);
        Assert.Equal(0, session.Channels.LootSearches);
        Assert.Contains("Carrying", Assert.Single(session.Channels.RefusedInteractionRequests), StringComparison.Ordinal);

        Assert.NotNull(session.Raid.Carryables.LetGo(session.Member.Id, session.Raid.WorldSeconds(at)));
        session.Input(frame + 3, frame + 6, position: container.Prompt);
        session.Input(frame + 6, frame + 9, container.Interaction, container.Interaction, container.Prompt);
        session.Service(at + 0.1);
        Assert.Equal(1, session.Channels.LootSearches);
    }

    [Fact]
    public void A_raider_with_full_hands_picks_up_no_item()
    {
        ScriptedRaiders raid = new(new ScriptedPlayer(loadout: InventoryTests.StandardLoadout()));
        ScriptedPlayer session = raid.First;
        WorldPickup pickup = session.Raid.Pickups.Place(PickupTests.Ducks(4), session.Member.Spawn.Location, default);
        Assert.True(session.Raid.Carryables.PickUp(Place(session), session.Member.Id));
        raid.Run(2);
        Assert.True(session.Channels.HasPickup(pickup.Index));
        raid.Press(session, pickup.Interaction);
        Assert.Contains("Carrying", Assert.Single(session.Channels.RefusedInteractionRequests), StringComparison.Ordinal);
        Assert.Equal(0, session.Channels.PickupsTaken);

        Assert.NotNull(session.Raid.Carryables.LetGo(session.Member.Id, raid.World));
        raid.Run(1);
        raid.Press(session, pickup.Interaction);
        Assert.Equal(1, session.Channels.PickupsTaken);
    }

    [Fact]
    public void A_raider_with_full_hands_disarms_no_mine()
    {
        Assert.SkipWhen(TestGameData.Data.Items.JumpMines.IsEmpty, "The game data has no mines.");
        ScriptedPlayer session = Ready(out uint frame, out double at);
        RaidMine mine = session.Raid.Mines.Place(new RoundShooter(session.Member.Id, 0, 0, default, false),
            new PlacedMine(TestGameData.Data.Items.JumpMines[0], new DeployPlacement(session.Member.Spawn.Location, default), 0), session.Raid.WorldSeconds(at));
        Hold(session, ref frame, ref at);
        Press(session, ref frame, MineBunches.DisarmInteraction(mine.Index));
        Assert.Contains("Carrying", Assert.Single(session.Channels.RefusedInteractionRequests), StringComparison.Ordinal);
        Run(session, ref frame, ref at, 50);
        Assert.Equal(MinePhase.Standing, session.Raid.Mines.All[mine.Index].Phase);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void A_raider_with_full_hands_breaches_no_door(bool carrying, int breaches)
    {
        ScriptedPlayer session = new();
        Door door = session.Raid.Doors.Doors.First(candidate => TestGameData.Dam.Doors[candidate.Index].StartAsSealed);
        session.Possess();
        session.ReportVisible((door.Cell, true, false));
        foreach (double at in (double[])[100.0, 106.0, 121.0, 121.5, 122.0, 122.5, 123.0])
        {
            session.Service(at);
        }

        Assert.Equal(carrying, carrying && session.Raid.Carryables.PickUp(Place(session), session.Member.Id));
        session.Input(30, 33, door.Breach);
        Assert.Equal(breaches, session.Channels.DoorBreaches);
    }

    [Fact]
    public void Only_the_skill_lets_a_raider_vault_with_an_object()
    {
        SkillRank vaulting = PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.CarryableVaulting));
        ScriptedPlayer skilled = Ready(out uint frame, out double at, InventoryTests.StandardLoadout() with { Skills = [vaulting] });
        Hold(skilled, ref frame, ref at);
        Assert.Equal(CarriedObject.HeldVaulting, skilled.Channels.MovementLoad.Object);
    }

    [Fact]
    public void Other_raiders_see_the_object_in_the_hands_and_one_who_comes_later_does_too()
    {
        ScriptedPlayer first = Ready(out uint frame, out double at);
        ScriptedPlayer second = new(first, 43);
        second.Possess();
        (_, at) = second.Settle(30, at);
        Watch(first, second, ref frame, ref at, 8);
        int crate = Place(first);
        second.Sent.Clear();
        Assert.True(first.Raid.Carryables.PickUp(crate, first.Member.Id));
        Watch(first, second, ref frame, ref at, 8);
        WorldState state = first.Raid.State;
        NetGameplayTag[] carrying = Tags([GameNames.CarryingTags.Carry, .. GameNames.CarryingTags.Granted]);
        Assert.NotEmpty(carrying);
        Assert.Equal((1, 1), (Count(second, state.Carries(first.Player, crate)), Count(second, state.TagCountChange(first.Player, [], carrying))));

        ScriptedPlayer late = new(first, 44);
        late.Possess();
        (_, at) = late.Settle(30, at, first.Member.Spawn.Location);
        for (int step = 0; step < 40; step++)
        {
            late.Service(at += 0.05);
        }

        // The object says so too, or it would hang in the air where it spawned.
        WorldCarryable carried = first.Raid.Carryables.All[crate];
        Assert.Equal(first.Member.Id, carried.Carrier);
        Assert.Equal((1, 0), (Count(late, state.Carries(first.Player, crate)), Count(late, state.LetsGo(first.Player, 1))));
        Assert.Equal(1, Count(late, first.Raid.CarryableBunches.StateBunch(carried, 0)));

        second.Sent.Clear();
        Assert.True(first.Raid.Carryables.PutDown(first.Member.Id, first.Raid.WorldSeconds(at)));
        Watch(first, second, ref frame, ref at, 12);
        Assert.Equal((1, 1), (Count(second, state.LetsGo(first.Player, 2)), Count(second, state.Carries(first.Player, null))));
    }

    [Fact]
    public void Other_raiders_who_have_the_object_see_whose_interaction_picks_it_up_and_puts_it_down()
    {
        ScriptedPlayer first = Ready(out uint frame, out double at);
        ScriptedPlayer second = new(first, 43);
        second.Possess();
        Vector3D place = first.Member.Spawn.Location;
        (_, at) = second.Settle(30, at, place);
        (int channel, Dictionary<int, PendulumSlot> seen) = MultiplayerTests.Watch(second, first, ref frame, ref at, place);
        int crate = Place(first);
        Run(first, ref frame, ref at, 8);
        ulong pickUp = CarryableBunches.CarryInteraction(crate);

        // This client does not have the object yet, so it is shown no interaction that names it.
        Assert.False(((IPlayerChannelsContext)second.Channels).HasInteraction(pickUp));
        for (int step = 0; step < 40; step++)
        {
            second.Service(at += 0.05);
        }

        Assert.True(((IPlayerChannelsContext)second.Channels).HasInteraction(pickUp));
        Assert.False(((IPlayerChannelsContext)second.Channels).HasInteraction(CarryableBunches.CarryInteraction(crate + 1)));
        Assert.Equal([(pickUp, LastInteractionEvent.AlignmentStarted), (pickUp, LastInteractionEvent.Succeeded)], Seen(pickUp));
        Assert.Equal(crate, first.Raid.Carryables.Hands(first.Member.Id).Object);
        ulong putDown = CarryableBunches.DropInteraction(crate);
        Assert.Equal((putDown, LastInteractionEvent.Succeeded), Seen(putDown)[^1]);
        return;

        // What the second client is shown of the first one's press, each change once.
        List<(ulong Interaction, LastInteractionEvent Event)> Seen(ulong target)
        {
            Press(first, ref frame, target);
            List<(ulong Interaction, LastInteractionEvent Event)> shown = [];
            for (int step = 0; step < 16; step++)
            {
                Run(first, ref frame, ref at, 1);
                if (MultiplayerTests.WatchedFrame(second, channel, at, seen) is not { } next)
                {
                    continue;
                }

                seen = next;
                ShownInteractor interactor = ShownInteractor.Interactor(seen);
                if (interactor.Current == target && (shown.Count == 0 || shown[^1].Event != interactor.Event))
                {
                    shown.Add((interactor.Current, interactor.Event));
                }
            }

            return shown;
        }
    }

    [Fact]
    public void A_raider_who_goes_down_dies_or_leaves_lets_go()
    {
        ScriptedPlayer downed = Ready(out uint frame, out double at);
        int crate = Hold(downed, ref frame, ref at);
        Assert.True(downed.Member.Vitals.Down());
        Run(downed, ref frame, ref at, 10);
        Assert.Equal((null, 2), (downed.Raid.Carryables.All[crate].Carrier, downed.Raid.Carryables.Hands(downed.Member.Id).Changes));

        ScriptedPlayer dead = Ready(out frame, out at);
        crate = Hold(dead, ref frame, ref at);
        Assert.True(dead.Member.Vitals.Kill());
        Run(dead, ref frame, ref at, 2);
        Assert.Null(dead.Raid.Carryables.All[crate].Carrier);

        ScriptedPlayer gone = Ready(out frame, out at);
        crate = Hold(gone, ref frame, ref at);
        gone.Raid.ReleaseHolds(gone.Member.Id);
        Assert.Null(gone.Raid.Carryables.All[crate].Carrier);
    }

    [Fact]
    public void A_raider_an_arc_holds_on_to_or_who_lands_heavily_lets_go()
    {
        ScriptedPlayer held = Ready(out uint frame, out double at);
        int crate = Hold(held, ref frame, ref at);
        Assert.True(held.Member.Grabs.Grab(1, held.Raid.WorldSeconds(at)));
        Run(held, ref frame, ref at, 10);
        Assert.Equal((null, 2), (held.Raid.Carryables.All[crate].Carrier, held.Raid.Carryables.Hands(held.Member.Id).Changes));

        ScriptedPlayer landing = Ready(out frame, out at);
        crate = Hold(landing, ref frame, ref at);
        PlayerMotion motion = landing.Member.Motion!;
        CharacterState character = Assert.NotNull(motion.Motion.Character);
        landing.Member.Publish(motion with { Motion = motion.Motion with { Character = character with { HeavyLandingTicks = 5 } } });
        landing.Service(at += 0.05);
        Assert.True(landing.Raid.Carryables.Hands(landing.Member.Id).Dropping);
        Run(landing, ref frame, ref at, 10);
        Assert.Equal((null, 2), (landing.Raid.Carryables.All[crate].Carrier, landing.Raid.Carryables.Hands(landing.Member.Id).Changes));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_push_makes_a_raider_let_go_or_miss_the_object_they_line_up_for(bool carrying)
    {
        Assert.NotEmpty(TestGameData.Data.Movement.KnockbackLevels);
        ScriptedPlayer session = Ready(out uint frame, out double at);
        int crate = carrying ? Hold(session, ref frame, ref at) : Place(session);
        if (!carrying)
        {
            Run(session, ref frame, ref at, 12);
            Press(session, ref frame, CarryableBunches.CarryInteraction(crate));
        }

        session.Member.Shove(new Push(ForceMagnitude.Medium, new Vector3D(0, 1, 0)));
        Run(session, ref frame, ref at, 14);

        Assert.True(session.Channels.SimulatedCharacter is { Knockback: not null });
        Assert.Equal((null, carrying ? 2 : 0), (session.Raid.Carryables.All[crate].Carrier, session.Raid.Carryables.Hands(session.Member.Id).Changes));
        Assert.Equal(carrying ? null : LastInteractionEvent.Failed, session.Member.Motion!.Interaction?.Event);
    }

    [Fact]
    public void An_object_a_device_takes_is_destroyed_for_the_client_and_leaves_the_hands()
    {
        ScriptedPlayer session = Ready(out uint frame, out double at);
        int crate = Hold(session, ref frame, ref at);
        Run(session, ref frame, ref at, 20);
        session.Sent.Clear();
        string tag = session.Raid.Carryables.All[crate].Definition.Tags[0];
        Assert.Equal(crate, session.Raid.Carryables.Take(session.Member.Id, tag)?.Index);
        Run(session, ref frame, ref at, 10);
        Assert.Single(session.Sent, bunch => bunch.CloseReason == Bunches.Destroyed);
        Assert.Equal(1, Count(session, session.Raid.State.Carries(session.Player, null)));
        Assert.Equal(CarriedMovement.None, session.Channels.MovementLoad);
    }

    // A crate in the hands of a raider whose client knows it.
    private static int Hold(ScriptedPlayer session, ref uint frame, ref double at)
    {
        int crate = Place(session);
        Run(session, ref frame, ref at, 8);
        Assert.True(session.Raid.Carryables.PickUp(crate, session.Member.Id));
        Run(session, ref frame, ref at, 8);
        return crate;
    }

    // An object of the game beside the raider.
    private static int Place(ScriptedPlayer session, double ahead = 0)
    {
        Vector3D spawn = session.Member.Spawn.Location;
        WorldCarryable? placed = session.Raid.Carryables.Place(TestGameData.Data.Carryables[0].Class, spawn with { X = spawn.X + ahead }, default, default, 0);
        Assert.NotNull(placed);
        return placed.Index;
    }

    // A possessed player past the spawn-in effect, with its abilities granted.
    private static ScriptedPlayer Ready(out uint frame, out double at, PlayerLoadout? loadout = null)
    {
        ScriptedPlayer session = new(loadout: loadout ?? InventoryTests.StandardLoadout());
        session.Possess();
        (frame, at) = session.Settle(30, 100);
        at += SpawnInEffect.Seconds;
        Run(session, ref frame, ref at, 8);
        return session;
    }

    private static void Watch(ScriptedPlayer session, ScriptedPlayer other, ref uint frame, ref double at, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            Run(session, ref frame, ref at, 1);
            other.Service(at);
        }
    }

    private static void Run(ScriptedPlayer session, ref uint frame, ref double at, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            Frames(session, ref frame, 0);
            session.Service(at += 0.05);
        }
    }

    private static void Press(ScriptedPlayer session, ref uint frame, ulong target)
    {
        session.Input(frame, frame + 3, target, target, session.Member.Spawn.Location);
        session.Input(frame + 3, frame + 4, position: session.Member.Spawn.Location);
        frame += 4;
    }

    // Input frames with this forward axis, the first of which may press on an interaction.
    private static void Walk(ScriptedPlayer session, ref uint frame, int forward, int frames, ulong? press = null)
    {
        for (int step = 0; step < frames; step++)
        {
            session.Input(frame, ++frame, step == 0 ? press : null, press ?? 0, session.Member.Spawn.Location, forward: (sbyte)forward);
        }
    }

    // Three standing input frames, with these weapon controls on the last one, and one more so that it is simulated.
    private static void Frames(ScriptedPlayer session, ref uint frame, ulong weaponFlags)
    {
        session.Input(frame, frame + 3, position: session.Member.Spawn.Location, weaponFlags: weaponFlags);
        session.Input(frame + 3, frame + 4, position: session.Member.Spawn.Location, weaponFlags: weaponFlags & ~(1UL << WeaponProtocol.FirePressedBit));
        frame += 4;
    }

    private static NetGameplayTag[] Tags(string[] names) => [.. names.Select(TestGameData.Data.GameplayTags.Find).OfType<NetGameplayTag>()];

    // Bunches the client got with this content, on whatever channel.
    private static int Count(ScriptedPlayer session, StableSubobjectContent content) => Count(session, Bunches.Actor(0, content.Write));

    private static int Count(ScriptedPlayer session, ChannelBunch expected) =>
        session.Sent.Count(bunch => !bunch.PackageExports && bunch.PayloadBits == expected.PayloadBits
            && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload));
}
