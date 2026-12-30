using System.Collections.Immutable;
using Ares.Raid.World.Actors;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Single-slot and multi-slot power stations and the doors they power.</summary>
public sealed class PowerStationStatesTests
{
    private const string Cell = "/Game/Map/Cell";
    private const long Player = 42;

    private static readonly BunkerInteraction s_press = new(StandardInteractionType.Press, 0, 0.5, null);

    private static readonly ImmutableArray<DoorPlacement> s_doors =
    [
        new(Cell, "SingleDoor") { StartAsSealed = true, StartAsPowered = false },
        new(Cell, "MultiDoor") { StartAsSealed = true, StartAsPowered = false },
    ];

    private static readonly ImmutableArray<PowerStation> s_stations =
    [
        new(null, Cell, "SingleStation", ClassPaths.BpPowerStationCleanC, 1, 1.5,
            new DropBox(default, s_press, ["Carryable.FuelCell"], "/Game/FuelCell.FuelCell"), [new PoweredDoor(Cell, "SingleDoor", true)]),
        new(null, Cell, "MultiStation", ClassPaths.BpMultiPowerStationC, 3, 1,
            new DropBox(default, s_press, ["Carryable.MultiPowerStation", "Carryable.ColonyFieldCrate"], "/Game/Crate.Crate"), [new PoweredDoor(Cell, "MultiDoor", true)]),
    ];

    [Fact]
    public void Single_slot_station_powers_its_door_when_filled()
    {
        DoorStates doors = new(s_doors, []);
        PowerStationStates stations = PowerStationStates.Of(s_stations, s_doors, doors, [], static (_, _) => true)!;

        Assert.True(stations.Hold(0, Player, 10));
        Assert.Equal(CurrentInteractionState.Ongoing, stations.Get(0).Interaction(1));
        stations.Advance(10.4);
        Assert.Equal(0, stations.Get(0).Drops);
        Assert.Equal(DoorPowerState.Unpowered, doors.Get(0).State.Power);

        stations.Advance(10.5);
        Assert.Equal((1, 10.5, SupplyHatchState.MovingToEnd), (stations.Get(0).Drops, stations.Get(0).ChangedAt, stations.Get(0).Hatch));
        Assert.Equal(CurrentInteractionState.SuccessDisabled, stations.Get(0).Interaction(1));
        Assert.Equal(DoorPowerState.Powered, doors.Get(0).State.Power);
        Assert.False(stations.Hold(0, Player, 11));

        stations.Advance(11.9);
        Assert.Equal(SupplyHatchState.MovingToEnd, stations.Get(0).Hatch);
        stations.Advance(12);
        Assert.Equal(SupplyHatchState.End, stations.Get(0).Hatch);
    }

    [Fact]
    public void Multi_slot_station_waits_for_all_three_drops_before_powering_its_door()
    {
        DoorStates doors = new(s_doors, []);
        PowerStationStates stations = PowerStationStates.Of(s_stations, s_doors, doors, [], static (_, _) => true)!;

        for (int drop = 1; drop <= 2; drop++)
        {
            double at = drop * 10;
            Assert.True(stations.Hold(1, Player, at));
            stations.Advance(at + 0.5);
            Assert.Equal(drop, stations.Get(1).Drops);
            Assert.Equal(CurrentInteractionState.Idle, stations.Get(1).Interaction(3));
            Assert.Equal(DoorPowerState.Unpowered, doors.Get(1).State.Power);
        }

        Assert.True(stations.Hold(1, Player, 30));
        stations.Advance(30.5);
        Assert.Equal(3, stations.Get(1).Drops);
        Assert.Equal(CurrentInteractionState.SuccessDisabled, stations.Get(1).Interaction(3));
        Assert.Equal(DoorPowerState.Powered, doors.Get(1).State.Power);
    }

    [Fact]
    public void Release_and_missing_carryable_leave_the_station_unfilled()
    {
        DoorStates doors = new(s_doors, []);
        PowerStationStates stations = PowerStationStates.Of(s_stations, s_doors, doors, [], static (_, _) => false)!;

        Assert.True(stations.Hold(0, Player, 10));
        Assert.True(stations.Release(Player));
        Assert.False(stations.Release(Player));
        stations.Advance(20);
        Assert.Equal(0, stations.Get(0).Drops);

        Assert.True(stations.Hold(0, Player, 30));
        stations.Advance(30.5);
        Assert.Equal(0, stations.Get(0).Drops);
        Assert.Equal(CurrentInteractionState.Idle, stations.Get(0).Interaction(1));
        Assert.Equal(DoorPowerState.Unpowered, doors.Get(0).State.Power);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_are_ignored(double badTime)
    {
        DoorStates doors = new(s_doors, []);
        PowerStationStates stations = PowerStationStates.Of(s_stations, s_doors, doors, [], static (_, _) => true)!;

        Assert.False(stations.Hold(0, Player, badTime));
        Assert.Null(stations.Get(0).Hold);
        Assert.Equal(CurrentInteractionState.Idle, stations.Get(0).Interaction(1));

        Assert.True(stations.Hold(0, Player, 10));
        stations.Advance(badTime);
        Assert.Equal(0, stations.Get(0).Drops);
        Assert.Equal(CurrentInteractionState.Ongoing, stations.Get(0).Interaction(1));

        stations.Advance(10.5);
        Assert.Equal(1, stations.Get(0).Drops);
        Assert.Equal(DoorPowerState.Powered, doors.Get(0).State.Power);
    }
}
