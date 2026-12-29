using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The locked doors that fuel cells open, on the maps that have them: the Dam's flooded powerhouse and the Blue Gate's fort, and the Blue Gate's hatch that hidden buttons open.</summary>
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
        SignalCircuit circuit = Assert.Single(world.GameData.Map.SignalCircuits, candidate => candidate.Relay is not null && !candidate.Dropzones.IsEmpty);
        int[] doors = Doors(world, circuit.Doors);
        Assert.Single(doors);

        DoorState[] before = States(world);
        SignalCircuitStates circuits = world.SignalCircuits!;
        int[] boxes = [.. Enumerable.Range(0, world.GameData.Map.SignalCircuits.Sum(candidate => candidate.Dropzones.Length)).Where(device => circuit.Dropzones.Contains(circuits.Dropzone(device)))];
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

    [Fact]
    public void The_fourth_button_opens_the_cellar_hatch_of_the_Blue_Gate_and_no_other_door()
    {
        ScriptedRaiders raid = Raid(GameNames.Maps.BlueGate, map => map.SignalCircuits.Any(candidate => candidate.Buttons is not null));
        ScriptedPlayer player = raid.First;
        RaidWorld world = player.Raid;
        SignalCircuit circuit = Assert.Single(world.GameData.Map.SignalCircuits, candidate => candidate.Buttons is not null);
        int[] doors = Doors(world, circuit.Doors);
        int hatch = Assert.Single(doors);
        SignalCircuitStates circuits = world.SignalCircuits!;
        int[] buttons = [.. Enumerable.Range(circuits.PlacedCount, circuits.Count - circuits.PlacedCount)];
        Assert.Equal(4, buttons.Length);
        int relay = Enumerable.Range(0, circuits.PlacedCount).Single(device => circuits.Get(device).Required == 4);
        SignalCircuitCatalog catalog = world.SignalCircuitCatalog!;

        DoorState[] before = States(world);
        AssertNobodyOpens(raid, doors);
        Assert.Equal((0, SignalState.Inactive), (circuits.Get(relay).Progress, circuits.Get(relay).State));
        for (int pressed = 0; pressed < buttons.Length; pressed++)
        {
            int button = buttons[pressed];
            Assert.Equal(DoorPowerState.Unpowered, world.DoorStates.Get(hatch).State.Power);
            raid.StandAt(player, circuits.Prompt(button));
            raid.Run(2);
            raid.Press(player, catalog.Interaction(button));
            // The end of the press is shown for a while, in which nobody moves the player.
            raid.Run(circuits.Interaction(button).EndsAt(0) + 3);
            Assert.Equal((true, SignalState.Active), (circuits.Get(button).Satisfied, circuits.Get(button).State));
            Assert.Equal(pressed + 1, circuits.Get(relay).Progress);
        }

        Assert.Equal(SignalState.Active, circuits.Get(relay).State);
        AssertOpened(raid, doors, before);
    }

    [Fact]
    public void A_client_gets_a_button_once_it_is_near_and_every_press_from_then_on()
    {
        ScriptedRaiders raid = Raid(GameNames.Maps.BlueGate, map => map.SignalCircuits.Any(candidate => candidate.Buttons is not null));
        ScriptedPlayer player = raid.First;
        RaidWorld world = player.Raid;
        (SignalCircuitStates circuits, SignalCircuitCatalog catalog) = (world.SignalCircuits!, world.SignalCircuitCatalog!);
        int button = circuits.PlacedCount;
        int channel = world.Channels.SignalDevices.Channel(button);
        Vector3D place = circuits.ButtonPlace(button).Location;
        raid.StandAt(player, place with { X = place.X + SignalCircuitClasses.ButtonCullDistance + 1000 });
        raid.Run(1);
        Assert.DoesNotContain(player.Sent, bunch => bunch.Channel == channel);

        raid.StandAt(player, circuits.Prompt(button));
        raid.Run(1);
        SignalDevice idle = circuits.Get(button);
        ChannelBunch open = Assert.Single(player.Sent, bunch => bunch.Channel == channel && bunch.Opened);
        Assert.Equal(catalog.ButtonOpenBunch(button, circuits.ButtonPlace(button), channel, open.Sequence!.Value).Payload, open.Payload);
        Assert.Equal(1, Count(player, catalog.ButtonStateBunch(button, channel, idle)));

        raid.Press(player, catalog.Interaction(button));
        raid.Run(circuits.Interaction(button).EndsAt(0) + 0.5);
        Assert.Equal(1, Count(player, catalog.ButtonStateBunch(button, channel, circuits.Get(button))));

        // A player who comes later gets the button as it is by then.
        ScriptedPlayer later = raid.Join(player.Member.Id + 1);
        raid.StandAt(later, circuits.Prompt(button));
        raid.Run(1);
        Assert.Equal((0, 1), (Count(later, catalog.ButtonStateBunch(button, channel, idle)), Count(later, catalog.ButtonStateBunch(button, channel, circuits.Get(button)))));
    }

    [Fact]
    public void The_lamps_of_the_hatch_are_off_when_a_client_gets_them()
    {
        ScriptedRaiders raid = Raid(GameNames.Maps.BlueGate, map => map.SignalCircuits.Any(candidate => candidate.Buttons is not null));
        ScriptedPlayer player = raid.First;
        (SignalCircuitStates circuits, SignalCircuitCatalog catalog) = (player.Raid.SignalCircuits!, player.Raid.SignalCircuitCatalog!);
        int relay = Enumerable.Range(0, circuits.PlacedCount).Single(device => circuits.Get(device).Required == 4);
        int channel = player.Raid.Channels.SignalDevices.Channel(relay);
        player.ReportVisible((catalog.Cell(relay), true, false));
        raid.Run(1);
        ChannelBunch open = Assert.Single(player.Sent, bunch => bunch.Channel == channel && bunch.Opened);
        Assert.Equal(catalog.OpenBunch(relay, channel, open.Sequence!.Value, new SignalDevice(Required: 4)).Payload, open.Payload);
    }

    private static int Count(ScriptedPlayer player, ChannelBunch expected) => player.Sent.Count(bunch =>
        bunch.Channel == expected.Channel && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.AsSpan().SequenceEqual(expected.Payload));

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
            foreach (ulong button in (ulong[])[.. door.Buttons, door.Breach, .. door.Unlock is { } unlock ? (ulong[])[unlock] : []])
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
