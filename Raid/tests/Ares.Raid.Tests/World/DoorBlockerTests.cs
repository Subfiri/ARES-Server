using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Doors raiders bar with a Door Blocker: they stay shut for everybody until somebody breaches them.</summary>
public sealed class DoorBlockerTests
{
    private const long Other = 43;
    private const double Breach = DoorClasses.BreachAlignmentSeconds + DoorClasses.BreachHoldSeconds;

    // The primary control: up, held and just pressed.
    private const ulong Up = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Down = Up | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Pressed = Down | (1UL << WeaponProtocol.FirePressedBit);

    private static readonly DoorPlacement s_door = new("cell", "door")
    {
        StartAsPowered = true,
        BreachOpensDoor = true,
        BlockerPlaces = new DoorBlockerPlaces(new DoorBlockerPlace(new Vector3D(-5, 0, 0), default), new DoorBlockerPlace(new Vector3D(5, 0, 0), default)),
    };

    [Fact]
    public void A_door_barred_after_a_breach_is_not_breached_for_the_first_time()
    {
        DoorStates doors = new([s_door with { BreachOpensDoor = false }], []);
        for (int round = 0; round < 3; round++)
        {
            Assert.True(doors.Bar(0));
            Assert.True(doors.StartBreach(0, round * 100));
            doors.Advance((round * 100) + Breach);
            Assert.False(doors.Barred(0));
            Assert.Equal(round == 0, doors.FirstBreach(0));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_barred_door_stays_shut_until_it_is_breached(bool breachOpens)
    {
        DoorStates doors = new([s_door with { BreachOpensDoor = breachOpens }], []);
        Assert.True(doors.Bar(0));
        Assert.True(doors.Barred(0));
        Assert.Equal(DoorSealState.SealedWithDoorBlocker, doors.Get(0).State.Seal);
        Assert.Equal(new DoorButtons(CurrentInteractionState.Disabled, CurrentInteractionState.Idle, CurrentInteractionState.Disabled), doors.Buttons(0));

        // Neither its button nor a sensor opens it, and no second blocker fits.
        Assert.False(doors.Press(0, 1));
        doors.Turn(0, 1);
        doors.Advance(1);
        Assert.Equal(DoorOpenState.Closed, doors.Get(0).State.Open);
        Assert.False(doors.Bar(0));

        Assert.True(doors.StartBreach(0, 2));
        doors.Advance(2 + Breach - 0.1);
        Assert.True(doors.Barred(0));
        doors.Advance(2 + Breach);
        Assert.False(doors.Barred(0));
        Assert.Equal((breachOpens ? DoorOpenState.Opening : DoorOpenState.Closed, DoorSealState.Unsealed), (doors.Get(0).State.Open, doors.Get(0).State.Seal));
        Assert.Equal(CurrentInteractionState.SuccessDisabled, doors.Buttons(0).Breach);
        Assert.True(doors.Usable(0));

        // It had no barricade that could hold anything up.
        Assert.DoesNotContain(doors.TakeGone(), part => part.Part == DoorPartKind.Barricade);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void A_blocker_comes_off_a_door_without_a_way_through_but_does_not_open_it(bool locked, bool powered)
    {
        DoorStates doors = new([s_door with { StartAsLocked = locked, StartAsPowered = powered }], []);
        Assert.True(doors.Bar(0));
        Assert.True(doors.StartBreach(0, 1));
        doors.Advance(1 + Breach);
        Assert.Equal((DoorOpenState.Closed, DoorSealState.Unsealed), (doors.Get(0).State.Open, doors.Get(0).State.Seal));
        Assert.False(doors.Usable(0));
    }

    [Fact]
    public void Only_a_shut_door_that_a_blocker_fits_can_be_barred()
    {
        DoorStates doors = new([s_door with { BlockerPlaces = null }, s_door with { StartAsSealed = true }, s_door with { StartAsOpened = true }, s_door], []);
        Assert.Equal([false, false, false, true], Enumerable.Range(0, 4).Select(doors.Bar));
        doors.Remove(3);
        Assert.False(doors.Barred(3));
    }

    /// <summary>It would open again for whoever is in its way.</summary>
    [Fact]
    public void A_closing_door_that_is_barred_closes_on_anyone()
    {
        DoorStates doors = new([s_door with { StartAsOpened = true, OpeningSeconds = 4, StopsClosing = new DoorStop(new TriggerBox(default, default, new Vector3D(50, 50, 100)), false) }], [])
        {
            InTheWay = _ => true,
        };
        Assert.True(doors.Press(0, 0));
        Assert.True(doors.Bar(0));
        for (double at = 0; at < 6; at += 0.1)
        {
            doors.Advance(at);
        }

        Assert.Equal((DoorOpenState.Closed, DoorSealState.SealedWithDoorBlocker), (doors.Get(0).State.Open, doors.Get(0).State.Seal));
    }

    [Fact]
    public void Power_that_opens_a_barred_door_takes_the_blocker_off()
    {
        DoorStates doors = new([s_door with { StartAsPowered = false }], []);
        WorldDoorBlockers blockers = new(doors);
        DoorBlockerDefinition item = new("Blocker", "Item", "Actor", 300, 1, true, false, true);
        RaidDoorBlocker placed = Assert.IsType<RaidDoorBlocker>(blockers.Place(new RoundShooter(1, 0, 0, default, false), item, 0, default));
        Assert.Null(blockers.Place(new RoundShooter(2, 0, 0, default, false), item, 0, default));
        blockers.Advance();
        Assert.Equal([placed.Index], blockers.Live);

        doors.PowerFromRelay(0, opens: true);
        doors.Advance(1);
        blockers.Advance();
        Assert.Equal((DoorOpenState.Opening, DoorSealState.Unsealed), (doors.Get(0).State.Open, doors.Get(0).State.Seal));
        Assert.Empty(blockers.Live);
        Assert.True(Assert.Single(blockers.All).Gone);
    }

    [Fact]
    public void A_raider_bars_a_door_with_their_controls_and_a_foe_has_to_breach_it()
    {
        Assert.SkipWhen(TestGameData.Data.Items.DoorBlockers.IsEmpty, "The game data has no Door Blockers.");
        DoorBlockerDefinition blocker = TestGameData.Data.Items.DoorBlockers[0];
        ItemDefinition item = TestGameData.Data.Items.ByTechnicalName[blocker.TechnicalName];
        (int index, DoorPlacement placement) = TestGameData.Dam.Doors.Index().First(door => door.Item is
        {
            BlockerPlaces: not null, ButtonPlaces: not null, StartAsSealed: false, StartAsLocked: false, StartAsOpened: false, StartAsPowered: true,
        });
        DoorBlockerPlace near = placement.BlockerPlaces!.First;
        Vector3D far = placement.BlockerPlaces.Second.Location;
        double steps = 80 / ArcRoutes.Distance(near.Location, far);
        Vector3D stand = new(near.Location.X + ((near.Location.X - far.X) * steps), near.Location.Y + ((near.Location.Y - far.Y) * steps), near.Location.Z);
        ScriptedPlayer session = new(
            loadout: HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, item.AssetId, 2),
            collision: ScriptedClient.Map((stand with { Z = stand.Z - 200 }, new Vector3(2000, 2000, 10))))
        { Camera = (0, 0) };
        Door door = session.Raid.Doors.Doors[index];
        session.Possess();
        ScriptedPlayer foe = new(session, Other);
        foe.Possess();
        foreach (ScriptedPlayer player in (ScriptedPlayer[])[session, foe])
        {
            player.ReportVisible((door.Cell, true, false));
        }

        (uint frame, double at) = session.Settle(30, 100, stand);
        (uint foeFrame, _) = foe.Settle(30, 100, stand);
        at += SpawnInEffect.Seconds;
        RaidInventory inventory = session.Member.Inventory;
        session.Equip(frame + 1, session.Player.HeldItems[inventory.Containers[inventory.Belt].Items[0]!.Id], 1);
        Both(60, _ => Up);
        int hold = (int)(blocker.HoldDuration / PawnBlackboard.TickSeconds) + 20;

        // Without a door in front of them nothing starts.
        Both(hold, step => step == 0 ? Pressed : Down);
        Assert.Empty(session.Raid.DoorBlockers.All);
        Assert.Null(session.Member.Weapons.UseState);
        Both(5, _ => Up);

        session.ItemUseTarget = door.Guid;
        Both(10, step => step == 0 ? Pressed : Down);
        Assert.True(session.Member.Weapons.UseState is { BeingUsed: true, BarsDoor: true, PutsDown: false, Placing: not null });
        Assert.False(session.Raid.DoorStates.Barred(index));
        Both(hold, _ => Down);
        Both(20, _ => Up);

        RaidDoorBlocker placed = Assert.Single(session.Raid.DoorBlockers.All);
        Assert.Equal((index, near.Location, session.Member.Id), (placed.Door, placed.Location, placed.Owner.Id));
        Assert.Equal(1, inventory.Containers[inventory.Belt].Items[0]!.Amount);
        Assert.True(session.Raid.DoorStates.Barred(index));
        Assert.Equal((1, 1), (Blockers(session, closed: false), Blockers(foe, closed: false)));

        // The foe's press on the door does nothing; the breach takes the blocker away for everybody.
        foe.Input(foeFrame, ++foeFrame, door.Buttons[0], position: stand);
        foe.Service(at);
        Both(5, _ => Up);
        Assert.Equal(DoorOpenState.Closed, session.Raid.DoorStates.Get(index).State.Open);
        foe.Input(foeFrame, ++foeFrame, door.Breach, position: stand);
        foe.Service(at);
        Assert.True(session.Raid.DoorStates.Breaching(index));
        Both((int)(Breach / PawnBlackboard.TickSeconds) + 20, _ => Up);

        Assert.Equal(DoorSealState.Unsealed, session.Raid.DoorStates.Get(index).State.Seal);
        Assert.True(Assert.Single(session.Raid.DoorBlockers.All).Gone);
        Assert.Equal((1, 1), (Blockers(session, closed: true), Blockers(foe, closed: true)));
        return;

        static int Blockers(ScriptedPlayer player, bool closed) => player.Sent.Count(bunch => player.Raid.Channels.DoorBlockers.Contains(bunch.Channel)
            && (closed ? bunch.CloseReason == Bunches.Destroyed : bunch.Opened));

        // One frame of both clients at a time.
        void Both(int count, Func<int, ulong> controls)
        {
            for (int step = 0; step < count; step++)
            {
                session.Input(frame, ++frame, position: stand, weaponFlags: controls(step));
                foe.Input(foeFrame, ++foeFrame, position: stand);
                session.Service(at);
                foe.Service(at);
                at += PawnBlackboard.TickSeconds;
            }
        }
    }
}
