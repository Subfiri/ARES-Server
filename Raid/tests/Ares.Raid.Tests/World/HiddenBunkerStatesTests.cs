using System.Collections.Immutable;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The Hidden Bunker's antennas and entrance over time, on a made-up map.</summary>
public sealed class HiddenBunkerStatesTests
{
    private const string Layer = "Bunker";
    private const string Cell = "/Game/Map/Cell";
    private const long Player = 42;

    private static readonly HiddenBunker s_bunker = new(
        Layer,
        new BunkerRelay(Cell, "Relay", 4, Cell, "Main"),
        new BunkerInteraction(StandardInteractionType.Hold, 6, 0.5, null),
        40,
        new BunkerInteraction(StandardInteractionType.Press, 2, 0.25, null),
        new BunkerWaves(2, 3, "Table", new Vector3D(500, -500, 0)),
        [
            .. from direction in Enum.GetValues<BunkerDirection>()
               from place in Enumerable.Range(0, 3)
               select new BunkerAntennaSpot(Cell, $"{direction}_{place}", direction, new Vector3D((int)direction, place, 0), default, default),
        ],
        BunkerDownloadStatesTests.Downloads);

    private static readonly ImmutableArray<DoorPlacement> s_doors =
    [
        new(Cell, "Other"),
        new(Cell, "Main")
        {
            StartAsLocked = true,
            StartAsPowered = false,
            UnlockItems = [new DoorUnlockItem("/Game/Key.Key_C", 1, true)],
            Bunker = new BunkerEntrance(60, ["Left", "Right"]),
        },
        new(Cell, "Left") { StartAsLocked = true, StartAsPowered = false },
        new("/Game/Map/Elsewhere", "Left") { StartAsLocked = true, StartAsPowered = false },
        new(Cell, "Right") { StartAsLocked = true, StartAsPowered = false },
    ];

    [Fact]
    public void Only_a_raid_with_the_conditions_layer_has_the_bunker()
    {
        DoorStates doors = new(s_doors, []);
        Assert.NotNull(HiddenBunkerStates.Of(s_bunker, s_doors, doors, [Layer], 1));
        Assert.Null(HiddenBunkerStates.Of(s_bunker, s_doors, doors, ["Other"], 1));
        Assert.Null(HiddenBunkerStates.Of(null, s_doors, doors, [Layer], 1));
        Assert.Throws<WorldPreparationException>(() =>
            HiddenBunkerStates.Of(s_bunker with { Relay = s_bunker.Relay with { Door = "Other" } }, s_doors, doors, [Layer], 1));
    }

    [Fact]
    public void The_seed_picks_one_antenna_per_direction()
    {
        string[][] picks = [.. Enumerable.Range(0, 40).Select(Pick)];
        Assert.Equal(picks, Enumerable.Range(0, 40).Select(Pick));
        Assert.All(picks, pick => Assert.Equal(["North", "East", "South", "West"], pick.Select(actor => actor.Split('_')[0])));
        Assert.Equal(12, picks.SelectMany(pick => pick).Distinct().Count());
        return;

        static string[] Pick(int seed) => [.. Raid(seed).Bunker.Antennas.Select(antenna => antenna.Spot.Actor)];
    }

    [Fact]
    public void An_antenna_connects_a_while_after_the_request_and_is_then_activated()
    {
        (HiddenBunkerStates bunker, _) = Raid();
        Assert.Equal((BunkerAntennaState.Idle, CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Antenna(bunker, 0));
        Assert.False(bunker.Hold(0, BunkerAntennaRole.Activate, Player, 100));

        Assert.True(bunker.Hold(0, BunkerAntennaRole.Request, Player, 100));
        Assert.False(bunker.Hold(0, BunkerAntennaRole.Request, Player + 1, 100));
        Advance(bunker, 106.4);
        Assert.Equal((BunkerAntennaState.Idle, CurrentInteractionState.Ongoing, CurrentInteractionState.Disabled), Antenna(bunker, 0));
        Assert.False(bunker.TryTakeCall(out _));

        // Every change is at its exact time, however late the raid gets to it.
        Advance(bunker, 107);
        Assert.Equal((BunkerAntennaState.ConnectionRequested, CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Disabled), Antenna(bunker, 0));
        Assert.Equal(106.5, bunker.Antennas[0].ChangedAt);
        Assert.True(bunker.TryTakeCall(out BunkerCall call));
        Assert.Equal(new BunkerCall(0, Player), call);
        Assert.False(bunker.TryTakeCall(out _));

        Advance(bunker, 146.4);
        Assert.Equal(BunkerAntennaState.ConnectionRequested, bunker.Antennas[0].State);
        Advance(bunker, 150);
        Assert.Equal((BunkerAntennaState.ConnectionEstablished, CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Antenna(bunker, 0));
        Assert.Equal(146.5, bunker.Antennas[0].ChangedAt);
        Assert.Empty(bunker.Announcements);

        Assert.True(bunker.Hold(0, BunkerAntennaRole.Activate, Player + 1, 200));
        // One press starts it, and it still takes its two seconds.
        Advance(bunker, 202.2);
        Assert.Equal((BunkerAntennaState.ConnectionEstablished, CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Ongoing), Antenna(bunker, 0));
        Advance(bunker, 202.3);
        Assert.Equal((BunkerAntennaState.Activated, CurrentInteractionState.SuccessDisabled, CurrentInteractionState.SuccessDisabled), Antenna(bunker, 0));
        Assert.Equal((202.25, 1), (bunker.Antennas[0].ChangedAt, bunker.Activations));
        Assert.Equal([BunkerDirection.North], bunker.Announcements);
        Assert.False(bunker.TryTakeCall(out _));
    }

    [Fact]
    public void A_player_who_lets_go_leaves_the_antenna_as_it_was()
    {
        (HiddenBunkerStates bunker, _) = Raid();
        Assert.True(bunker.Hold(2, BunkerAntennaRole.Request, Player, 100));
        Assert.False(bunker.Release(Player + 1));
        Assert.True(bunker.Release(Player));
        Assert.False(bunker.Release(Player));
        Advance(bunker, 200);
        Assert.Equal((BunkerAntennaState.Idle, CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Antenna(bunker, 2));

        // The next hold starts over.
        Assert.True(bunker.Hold(2, BunkerAntennaRole.Request, Player, 200));
        Advance(bunker, 206.4);
        Assert.Equal(BunkerAntennaState.Idle, bunker.Antennas[2].State);
    }

    [Fact]
    public void All_antennas_in_any_order_open_the_bunker()
    {
        (HiddenBunkerStates bunker, DoorStates doors) = Raid();
        int[] order = [3, 0, 2, 1];
        double at = 100;
        foreach (int antenna in order)
        {
            Assert.Null(bunker.PoweredAt);
            Assert.Equal(DoorPowerState.Unpowered, doors.Get(1).State.Power);
            Assert.False(doors.Unlock(1));
            at = Activate(bunker, antenna, at);
        }

        double powered = bunker.Antennas[1].ChangedAt;
        Assert.Equal(powered, bunker.PoweredAt);
        Assert.Equal((DoorPowerState.Powered, DoorLockState.Locked, DoorOpenState.Closed), Door(doors, 1));

        // It opens by itself now, so it takes no key.
        Assert.Equal(CurrentInteractionState.Disabled, doors.Buttons(1).Unlock);
        Assert.False(doors.Unlock(1));

        double announced = powered + DoorClasses.BunkerAnnouncementSeconds;
        Assert.Equal(4, bunker.Announcements.Count);
        Advance(bunker, announced);
        Assert.Equal([BunkerDirection.West, BunkerDirection.North, BunkerDirection.South, BunkerDirection.East, null], bunker.Announcements);

        Advance(bunker, announced + 59.9);
        Assert.False(bunker.Opened);
        Assert.Equal(DoorLockState.Locked, doors.Get(1).State.Lock);
        Advance(bunker, announced + 60);
        Assert.Equal((true, announced + 60), (bunker.Opened, bunker.OpensAt!.Value));
        doors.Advance(announced + 60);
        Assert.All([1, 2, 4], door => Assert.Equal((DoorPowerState.Powered, DoorLockState.Unlocked, DoorOpenState.Opening), Door(doors, door)));

        // They stay open: nothing moves them again.
        doors.Advance(announced + 80);
        Advance(bunker, announced + 80);
        doors.Advance(announced + 100);
        Assert.All([1, 2, 4], door => Assert.Equal(DoorOpenState.Open, doors.Get(door).State.Open));

        // A door that a player closed stays closed, whoever unlocks the entrance again.
        Assert.True(doors.Press(1, announced + 100));
        doors.Advance(announced + 110);
        doors.UnlockEntrance(1);
        doors.Advance(announced + 120);
        Assert.Equal(DoorOpenState.Closed, doors.Get(1).State.Open);

        // The door of the same name in another level, and the map's others, are left alone.
        Assert.Equal((DoorPowerState.Unpowered, DoorLockState.Locked, DoorOpenState.Closed), Door(doors, 3));
        Assert.Equal(DoorOpenState.Closed, doors.Get(0).State.Open);
        Assert.Equal(5, bunker.Announcements.Count);
    }

    [Theory]
    [InlineData(0, 500, -500)]
    [InlineData(90, 500, 500)]
    [InlineData(180, -500, 500)]
    public void A_place_beside_an_antenna_turns_with_it(double yaw, double x, double y)
    {
        BunkerAntennaSpot spot = new(Cell, "Spot", BunkerDirection.North, new Vector3D(1000, 2000, 300), new Rotator(0, yaw, 0), default);
        Vector3D place = spot.Place(new Vector3D(500, -500, 10));
        Assert.Equal((1000 + x, 2000 + y, 310), (Math.Round(place.X, 6), Math.Round(place.Y, 6), place.Z));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_are_ignored(double badTime)
    {
        (HiddenBunkerStates bunker, _) = Raid();
        Assert.False(bunker.Hold(0, BunkerAntennaRole.Request, Player, badTime));
        Assert.Null(bunker.Antennas[0].Hold);
        Assert.Equal(CurrentInteractionState.Idle, bunker.Antennas[0].Request);

        Assert.True(bunker.Hold(0, BunkerAntennaRole.Request, Player, 100));
        bunker.Advance(badTime);
        Assert.Equal(BunkerAntennaState.Idle, bunker.Antennas[0].State);
        Assert.NotNull(bunker.Antennas[0].Hold);

        bunker.Advance(107);
        Assert.Equal(BunkerAntennaState.ConnectionRequested, bunker.Antennas[0].State);
    }

    private static (HiddenBunkerStates Bunker, DoorStates Doors) Raid(int seed = 1)
    {
        DoorStates doors = new(s_doors, []);
        return (HiddenBunkerStates.Of(s_bunker, s_doors, doors, [Layer], seed)!, doors);
    }

    private static void Advance(HiddenBunkerStates bunker, double world) => bunker.Advance(world);

    // Requests an antenna's connection and activates it as soon as it stands; returns the time after.
    private static double Activate(HiddenBunkerStates bunker, int antenna, double at)
    {
        Assert.True(bunker.Hold(antenna, BunkerAntennaRole.Request, Player, at));
        Advance(bunker, at += 47);
        Assert.True(bunker.Hold(antenna, BunkerAntennaRole.Activate, Player, at));
        Advance(bunker, at += 3);
        Assert.Equal(BunkerAntennaState.Activated, bunker.Antennas[antenna].State);
        return at;
    }

    private static (BunkerAntennaState State, CurrentInteractionState Request, CurrentInteractionState Activation) Antenna(HiddenBunkerStates bunker, int index) =>
        (bunker.Antennas[index].State, bunker.Antennas[index].Request, bunker.Antennas[index].Activation);

    private static (DoorPowerState Power, DoorLockState Lock, DoorOpenState Open) Door(DoorStates doors, int index)
    {
        DoorState state = doors.Get(index).State;
        return (state.Power, state.Lock, state.Open);
    }
}
