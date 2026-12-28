using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>The power stations and signal drop zones in the real game data.</summary>
public sealed class PowerStationDataTests
{
    [Fact]
    public void Two_maps_have_stations_that_give_doors_power()
    {
        MapData[] maps = [.. RealGameData.Require().Maps.Where(map => !map.PowerStations.IsEmpty).OrderByDescending(map => map.PowerStations.Length)];
        Assert.SkipWhen(maps.Length == 0, "the game data is older than the power stations");

        Assert.Equal([(GameNames.Maps.StellaMontis, 10), (GameNames.Maps.Dam, 1)], maps.Select(map => (map.WorldName, map.PowerStations.Length)));
        PowerStation[] stations = [.. maps.SelectMany(map => map.PowerStations)];
        Assert.All(stations, station => Assert.Equal(station.IsMulti ? (3, 1.0) : (1, 1.5), (station.Slots, station.HatchSeconds)));
        Assert.All(stations, station => Assert.NotEmpty(station.Doors));
        Assert.All(stations, station => Assert.NotEmpty(station.Box.Accepts));
        Assert.Single(maps[0].PowerStations, station => station.IsMulti);
    }

    [Fact]
    public void The_Blue_Gate_has_three_fuse_boxes_on_one_relay_and_a_drop_zone_for_three()
    {
        MapData[] maps = [.. RealGameData.Require().Maps.Where(map => !map.SignalCircuits.IsEmpty)];
        Assert.SkipWhen(maps.Length == 0, "the game data is older than the signal drop zones");

        MapData map = Assert.Single(maps);
        Assert.Equal(GameNames.Maps.BlueGate, map.WorldName);
        SignalCircuit relayed = Assert.Single(map.SignalCircuits, circuit => circuit.Relay is not null);
        Assert.Equal(3, relayed.Relay!.SourcesRequired);
        Assert.Equal([(1, 1.5), (1, 1.5), (1, 1.5)], relayed.Dropzones.Select(zone => (zone.Required, zone.HatchSeconds)));
        SignalDropzonePlacement alone = Assert.Single(Assert.Single(map.SignalCircuits, circuit => circuit.Relay is null).Dropzones);
        Assert.Equal((ClassPaths.BpSignalMultiDropzoneC, 3, 1.0), (alone.Blueprint, alone.Required, alone.HatchSeconds));
    }

    [Fact]
    public void Every_door_a_device_powers_is_listed_and_starts_without_power()
    {
        Assert.All(RealGameData.Require().Maps.SelectMany(map => Powered(map).Select(door => (Map: map, Door: door))), powered =>
        {
            DoorPlacement placed = Assert.Single(powered.Map.Doors, door => door.Cell == powered.Door.Cell && door.Actor == powered.Door.Actor);
            Assert.False(placed.StartAsPowered || placed.StartAsOpened);
        });
    }

    [Fact]
    public void The_doors_of_puzzles_are_listed_only_with_what_powers_them()
    {
        MapData[] maps = [.. RealGameData.Require().Maps];
        Assert.SkipWhen(maps.All(map => map.PowerStations.IsEmpty), "the game data is older than the power stations");

        // The Dam places four; what powers the other two isn't in the tables, nor is what opens the doors of the button sequences.
        string[] names = [DoorClasses.PuzzleActorPrefix, .. DoorClasses.PuzzleBlueprints.Select(blueprint => blueprint[(blueprint.LastIndexOf('.') + 1)..])];
        (string Map, DoorPlacement Door)[] doors =
        [
            .. maps.SelectMany(map => map.Doors.Where(door => names.Any(name => door.Actor.StartsWith(name, StringComparison.Ordinal))).Select(door => (map.WorldName, door))),
        ];
        Assert.Equal([GameNames.Maps.BlueGate, GameNames.Maps.Dam, GameNames.Maps.Dam], doors.Select(door => door.Map).Order(StringComparer.Ordinal));
        Assert.All(doors, placed =>
        {
            // Locked without a key and without a barricade: power is all that opens them.
            Assert.Equal((true, false, false, false), (placed.Door.StartAsLocked, placed.Door.StartAsSealed, placed.Door.StartAsPowered, placed.Door.BreachOpensDoor));
            Assert.Empty(placed.Door.UnlockItems);
            Assert.Contains(Powered(maps.Single(map => map.WorldName == placed.Map)), door => (door.Cell, door.Actor, door.OpensWithPower) == (placed.Door.Cell, placed.Door.Actor, true));
        });
    }

    private static IEnumerable<PoweredDoor> Powered(MapData map) =>
    [
        .. map.PowerCircuits.SelectMany(circuit => circuit.Doors),
        .. map.PowerGenerators.SelectMany(generator => generator.Doors),
        .. map.PowerStations.SelectMany(station => station.Doors),
        .. map.SignalCircuits.SelectMany(circuit => circuit.Doors),
    ];
}
