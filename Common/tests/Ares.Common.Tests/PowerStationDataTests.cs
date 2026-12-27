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
        Assert.All(maps.SelectMany(map => map.PowerStations), station =>
        {
            Assert.Equal(station.IsMulti ? (3, 1.0) : (1, 1.5), (station.Slots, station.HatchSeconds));
            Assert.NotEmpty(station.Doors);
            Assert.NotEmpty(station.Box.Accepts);
        });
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
}
