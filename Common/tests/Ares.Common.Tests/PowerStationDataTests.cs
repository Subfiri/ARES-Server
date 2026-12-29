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
        SignalCircuit relayed = Assert.Single(map.SignalCircuits, circuit => circuit.Relay is not null && circuit.Buttons is null);
        Assert.Equal(3, relayed.Relay!.SourcesRequired);
        Assert.Equal([(1, 1.5), (1, 1.5), (1, 1.5)], relayed.Dropzones.Select(zone => (zone.Required, zone.HatchSeconds)));
        SignalDropzonePlacement alone = Assert.Single(Assert.Single(map.SignalCircuits, circuit => circuit.Relay is null).Dropzones);
        Assert.Equal((ClassPaths.BpSignalMultiDropzoneC, 3, 1.0), (alone.Blueprint, alone.Required, alone.HatchSeconds));
    }

    [Fact]
    public void The_Blue_Gate_s_hatch_has_four_hidden_buttons_on_one_relay()
    {
        SignalCircuit[] circuits = [.. RealGameData.Require().Maps.SelectMany(map => map.SignalCircuits).Where(circuit => circuit.Buttons is not null)];
        Assert.SkipWhen(circuits.Length == 0, "the game data is older than the signal buttons");

        SignalCircuit circuit = Assert.Single(circuits);
        Assert.Equal((ClassPaths.BpSignalRelayQuadC, 4), (circuit.Relay!.Blueprint, circuit.Relay.SourcesRequired));
        Assert.Empty(circuit.Dropzones);
        Assert.Single(circuit.Doors);
        Assert.Equal([5, 5, 7, 7], circuit.Buttons!.Value.Select(button => button.Points.Length).Order());
        Assert.All(circuit.Buttons.Value, button => Assert.Equal((ClassPaths.BpSignalButtonC, 110.0), (button.Blueprint, button.Prompt.Z)));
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

        // The Dam places four; what powers the other two isn't in the tables. The Blue Gate's hatch came with its buttons.
        string[] names = [DoorClasses.PuzzleActorPrefix, .. DoorClasses.PuzzleBlueprints.Select(blueprint => blueprint[(blueprint.LastIndexOf('.') + 1)..])];
        (string Map, DoorPlacement Door)[] doors =
        [
            .. maps.SelectMany(map => map.Doors.Where(door => names.Any(name => door.Actor.StartsWith(name, StringComparison.Ordinal))).Select(door => (map.WorldName, door))),
        ];
        int hatches = maps.Sum(map => map.SignalCircuits.Count(circuit => circuit.Buttons is not null));
        Assert.Equal([.. Enumerable.Repeat(GameNames.Maps.BlueGate, 1 + hatches), GameNames.Maps.Dam, GameNames.Maps.Dam], doors.Select(door => door.Map).Order(StringComparer.Ordinal));
        Assert.All(doors, placed =>
        {
            // Locked and without a barricade: power is all that opens them. Only the Blueprint of the Blue Gate's hatch names a key too.
            Assert.Equal((true, false, false, false), (placed.Door.StartAsLocked, placed.Door.StartAsSealed, placed.Door.StartAsPowered, placed.Door.BreachOpensDoor));
            Assert.Equal(placed.Door.Actor.StartsWith("BP_InteractiveDoor_RandomizedSequencePuzzleDoor", StringComparison.Ordinal) ? 1 : 0, placed.Door.UnlockItems.Length);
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
