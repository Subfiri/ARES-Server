using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The locked doors that fuel cells open, on the maps that have them: the Dam's flooded powerhouse and the Blue Gate's fort.</summary>
public sealed class PuzzleDoorTests
{
    [Fact]
    public void A_fuel_cell_opens_the_two_doors_of_the_Dam_s_station_and_no_other()
    {
        ScriptedRaiders raid = Raid(GameNames.Maps.Dam, map => !map.PowerStations.IsEmpty);
        RaidWorld world = raid.First.Raid;
        PowerStation station = Assert.Single(world.GameData.Map.PowerStations);
        int[] doors = Doors(world, station.Doors);
        Assert.Equal(2, doors.Length);
        Assert.Equal(1, station.Slots);
        AssertNobodyOpens(raid, doors);

        ExploitArea area = Assert.Single(world.Doors.Areas, area => area.Doors.Select(door => door.Index).Intersect(doors).Any());
        Assert.Equal(doors.Order(), area.Doors.Select(door => door.Index).Order());
        Assert.False(area.Contains(station.Box.Location));
        Assert.Equal(ExploitPreventionAreaState.Idle, world.ExploitAreas.Get(area.Index));

        DoorState[] before = States(world);
        raid.StandAt(raid.First, station.Box.Location);
        GiveCell(raid.First, station.Box);
        Assert.True(world.PowerStations!.Hold(0, raid.First.Member.Id, raid.World));
        raid.Run(station.Box.Interaction.EndsAt(0) + 0.5);
        Assert.True(world.PowerStations.Get(0).Full(station.Slots));
        AssertOpened(raid, doors, before);
        Assert.Equal(ExploitPreventionAreaState.Disabled, world.ExploitAreas.Get(area.Index));
    }

    [Fact]
    public void The_third_fuel_cell_opens_the_door_of_the_Blue_Gate_s_fort_and_no_other()
    {
        ScriptedRaiders raid = Raid(GameNames.Maps.BlueGate, map => !map.SignalCircuits.IsEmpty);
        RaidWorld world = raid.First.Raid;
        SignalCircuit circuit = Assert.Single(world.GameData.Map.SignalCircuits, candidate => candidate.Relay is not null);
        int[] doors = Doors(world, circuit.Doors);
        Assert.Single(doors);

        DoorState[] before = States(world);
        SignalCircuitStates circuits = world.SignalCircuits!;
        int[] boxes = [.. Enumerable.Range(0, circuits.Count - 1).Where(device => circuit.Dropzones.Contains(circuits.Dropzone(device)))];
        Assert.Equal(3, boxes.Length);
        foreach (int box in boxes)
        {
            AssertNobodyOpens(raid, doors);
            SignalDropzonePlacement placed = circuits.Dropzone(box);
            raid.StandAt(raid.First, placed.Box.Location);
            GiveCell(raid.First, placed.Box);
            Assert.True(circuits.Hold(box, raid.First.Member.Id, raid.World));
            raid.Run(placed.Box.Interaction.EndsAt(0) + placed.HatchSeconds + 0.5);
            Assert.Equal(SignalState.Active, circuits.Get(box).State);
        }

        AssertOpened(raid, doors, before);
    }

    // A raid on a map, with one player in it.
    private static ScriptedRaiders Raid(string name, Predicate<MapData> powers)
    {
        MapData? map = RealGameData.Require().Maps.FirstOrDefault(candidate => candidate.WorldName == name && powers(candidate));
        Assert.SkipWhen(map is null, $"the game data has no fuel cell doors on {name}");
        return new ScriptedRaiders(new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), gameData: new RaidGameData(RealGameData.Data, map, ShippedContent.Value)));
    }

    private static int[] Doors(RaidWorld world, IEnumerable<PoweredDoor> doors) =>
        [.. doors.Select(door => world.GameData.Map.Doors.ToList().FindIndex(placed => placed.Cell == door.Cell && placed.Actor == door.Actor))];

    private static DoorState[] States(RaidWorld world) => [.. world.Doors.Doors.Select(door => world.DoorStates.Get(door.Index).State)];

    // Puts a new object the box takes into a player's hands.
    private static void GiveCell(ScriptedPlayer player, DropBox box)
    {
        CarryableDefinition cell = RealGameData.Data.Carryables.First(carryable => box.Accepts.Any(carryable.Has));
        WorldCarryable placed = player.Raid.Carryables.Place(cell.Class, player.Member.Spawn.Location, default, default, 0)!;
        Assert.True(player.Raid.Carryables.PickUp(placed.Index, player.Member.Id));
    }

    // Every button of the doors is off, and a player who presses them all the same changes nothing.
    private static void AssertNobodyOpens(ScriptedRaiders raid, int[] doors)
    {
        ScriptedPlayer player = raid.First;
        RaidWorld world = player.Raid;
        foreach (int index in doors)
        {
            Door door = world.Doors.Doors[index];
            DoorState shut = world.DoorStates.Get(index).State;
            Assert.Equal((DoorPowerState.Unpowered, DoorLockState.Locked, DoorSealState.Unsealed, DoorOpenState.Closed), (shut.Power, shut.Lock, shut.Seal, shut.Open));
            Assert.Equal(new DoorButtons(CurrentInteractionState.Disabled, CurrentInteractionState.Disabled, CurrentInteractionState.Disabled), world.DoorStates.Buttons(index));

            Vector3D place = world.Doors.PlaceOf(door.Buttons[0])!.Value;
            Assert.DoesNotContain(world.Doors.Areas, area => area.Contains(place));
            raid.StandAt(player, place);
            player.ReportVisible((door.Cell, true, false));
            raid.Run(1);
            Assert.Null(door.Unlock);
            foreach (ulong button in (ulong[])[.. door.Buttons, door.Breach])
            {
                // The press gets as far as the door, which ignores it.
                int ignored = player.Channels.IgnoredDoorRequests;
                raid.Press(player, button);
                raid.Run(1);
                Assert.True(player.Channels.IgnoredDoorRequests > ignored);
            }

            Assert.Equal(shut, world.DoorStates.Get(index).State);
            Assert.False(world.DoorStates.IsOpen(index));
        }
    }

    // The doors stand open once their animation is over, and no other door changed.
    private static void AssertOpened(ScriptedRaiders raid, int[] doors, DoorState[] before)
    {
        RaidWorld world = raid.First.Raid;
        raid.Run(1 + doors.Max(door => world.GameData.Map.Doors[door].OpeningSeconds!.Value));
        Assert.All(doors, door =>
        {
            DoorState open = world.DoorStates.Get(door).State;
            Assert.Equal((DoorPowerState.Powered, DoorLockState.Unlocked, DoorOpenState.Open, true), (open.Power, open.Lock, open.Open, world.DoorStates.IsOpen(door)));
        });
        Assert.Equal(doors.Order(), States(world).Zip(before).Index().Where(door => door.Item.First != door.Item.Second).Select(door => door.Index));
    }
}
