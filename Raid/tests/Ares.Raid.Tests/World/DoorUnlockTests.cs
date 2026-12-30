using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class DoorUnlockTests
{
    private const int DoorChannelBase = 64;

    [Fact]
    public void A_locked_door_with_unlock_items_unlocks_once_and_then_opens()
    {
        DoorStates states = new(
        [
            new DoorPlacement("cell", "keyed") { StartAsLocked = true, UnlockItems = [new DoorUnlockItem("/Game/Key.Key_C", 1, true)] },
            new DoorPlacement("cell", "keyless") { StartAsLocked = true },
        ], []);
        Assert.Equal(new DoorButtons(CurrentInteractionState.Disabled, CurrentInteractionState.Disabled, CurrentInteractionState.Idle), states.Buttons(0));
        Assert.False(states.Press(0, 1.0));

        Assert.True(states.Unlock(0));
        Assert.False(states.Unlock(0));
        Assert.Equal((DoorLockState.Unlocked, 1), (states.Get(0).State.Lock, states.Get(0).Revision));
        Assert.Equal(new DoorButtons(CurrentInteractionState.Idle, CurrentInteractionState.Disabled, CurrentInteractionState.SuccessDisabled), states.Buttons(0));
        Assert.True(states.Press(0, 2.0));

        Assert.False(states.Unlock(1));
        Assert.Equal(CurrentInteractionState.Disabled, states.Buttons(1).Unlock);
    }

    [Fact]
    public void Keyless_locked_and_unpowered_doors_stay_shut_and_expose_no_unlock_button()
    {
        DoorPlacement[] placements =
        [
            new("cell", "keyless_locked") { StartAsLocked = true, StartAsPowered = false },
            new("cell", "keyless_locked_powered") { StartAsLocked = true, StartAsPowered = true },
            new("cell", "unpowered_keyed") { StartAsLocked = true, StartAsPowered = false, UnlockItems = [new DoorUnlockItem("/Game/Key.Key_C", 1, true)] },
            new("cell", "unpowered_sealed") { StartAsSealed = true, StartAsPowered = false },
        ];
        DoorStates states = new(placements, []);

        foreach (int index in new[] { 0, 1 })
        {
            Assert.False(states.Unlockable(index));
            Assert.False(states.Usable(index));
            Assert.False(states.Breachable(index));
            Assert.True(states.RoomLocked(index));
            Assert.False(states.Press(index, 1.0));
            Assert.False(states.Unlock(index));
            Assert.Equal(new DoorButtons(CurrentInteractionState.Disabled, CurrentInteractionState.Disabled, CurrentInteractionState.Disabled), states.Buttons(index));
        }

        // Unpowered keyed doors (e.g. Spaceport Hidden Bunker entrances) stay un-unlockable and closed while unpowered.
        Assert.False(states.Unlockable(2));
        Assert.False(states.Usable(2));
        Assert.True(states.RoomLocked(2));
        Assert.False(states.Unlock(2));
        Assert.Equal(new DoorButtons(CurrentInteractionState.Disabled, CurrentInteractionState.Disabled, CurrentInteractionState.Disabled), states.Buttons(2));

        // Unpowered sealed doors (e.g. Launch Tower doors) stay barricaded and cannot be breached while unpowered.
        Assert.True(states.Barricaded(3));
        Assert.False(states.Breachable(3));
        Assert.Equal(CurrentInteractionState.Disabled, states.Buttons(3).Breach);
    }

    [Fact]
    public void An_armed_area_fires_while_a_player_is_inside_and_resets_after_the_last_one_left()
    {
        (ExploitAreaStates areas, DoorStates doors) = Trap(resetSeconds: 10);
        Vector3D inside = new(1050, 0, 100);
        Vector3D outside = new(1150, 0, 100);

        areas.Advance(1.0, [outside]);
        Assert.Equal(ExploitPreventionAreaState.Idle, areas.Get(0));
        areas.Advance(2.0, [outside, inside]);
        Assert.Equal(ExploitPreventionAreaState.Active, areas.Get(0));
        areas.Advance(5.0, [outside]);
        Assert.Equal(ExploitPreventionAreaState.Active, areas.Get(0));
        areas.Advance(12.0, []);
        Assert.Equal(ExploitPreventionAreaState.Idle, areas.Get(0));

        areas.Advance(13.0, [inside]);
        Assert.Equal(CurrentInteractionState.Disabled, doors.Buttons(0).Unlock);
        Assert.False(doors.Unlock(0));
        areas.Advance(23.0, []);
        Assert.Equal(CurrentInteractionState.Idle, doors.Buttons(0).Unlock);
        Assert.True(doors.Unlock(0));
        Assert.Equal(ExploitPreventionAreaState.Disabled, areas.Get(0));
        areas.Advance(24.0, [inside]);
        Assert.Equal(ExploitPreventionAreaState.Disabled, areas.Get(0));
    }

    [Fact]
    public void A_reset_time_of_zero_turns_the_trap_off()
    {
        (ExploitAreaStates areas, _) = Trap(resetSeconds: 0);
        areas.Advance(1.0, [new Vector3D(1050, 0, 100)]);
        Assert.Equal(ExploitPreventionAreaState.Idle, areas.Get(0));
    }

    [Fact]
    public void A_firing_room_cannot_be_unlocked_until_its_fire_is_out()
    {
        Door keyed = new ScriptedPlayer().Raid.Doors.Doors.First(door => door.Unlock is not null);
        DoorKey key = Assert.Single(keyed.Keys);
        ItemDefinition item = TestGameData.Data.Items.All.First(candidate => key.AssetIndexes.Contains((ushort)candidate.UsableIndex));
        ScriptedPlayer session = new(loadout: WithBackpackItem(InventoryTests.StandardLoadout(), item.AssetId));
        Door locked = OpenKeyedDoor(session);
        ExploitArea area = session.Raid.Doors.Areas.Single(candidate => candidate.Doors.Contains(locked));
        Vector3D inside = area.Placement.Triggers[0].Center;
        Vector3D away = inside with { X = inside.X + 100000 };

        session.Input(30, 33, position: inside);
        session.Service(124.0);
        Vector3D? button = session.Raid.Doors.PlaceOf(locked.Unlock!.Value);
        session.Input(33, 36, locked.Unlock!.Value, position: button);
        Assert.Equal(ExploitPreventionAreaState.Active, session.Raid.ExploitAreas.Get(area.Index));
        Assert.Equal(CurrentInteractionState.Disabled, session.Raid.DoorStates.Buttons(locked.Index).Unlock);
        Assert.Equal((0, DoorLockState.Locked, 1), (session.Channels.DoorUnlocks, session.Raid.DoorStates.Get(locked.Index).State.Lock, session.Member.Inventory.Carrying(key.AssetIndexes)));

        session.Input(36, 39, position: away);
        session.Service(125.0);
        session.Service(125.0 + TestGameData.Raid.Settings.ExploitTrapResetSeconds + 1);
        Assert.Equal(ExploitPreventionAreaState.Idle, session.Raid.ExploitAreas.Get(area.Index));

        session.Input(39, 42, locked.Unlock!.Value, position: button);
        session.Service(137.0);
        Assert.Equal(1, session.Channels.DoorUnlocks);
        Assert.Equal(ExploitPreventionAreaState.Disabled, session.Raid.ExploitAreas.Get(area.Index));
    }

    [Fact]
    public void Dam_trap_boxes_cover_a_secure_room_but_not_its_antechamber()
    {
        IReadOnlyList<ExploitArea> areas = new ScriptedPlayer().Raid.Doors.Areas;
        Assert.Contains(areas, area => area.Contains(new Vector3D(498936, 590147, -41200)));
        Assert.DoesNotContain(areas, area => area.Contains(new Vector3D(497813, 590221, -41200)));
        Assert.DoesNotContain(areas, area => area.Contains(new Vector3D(498086, 589171, -41200)));
    }

    [Fact]
    public void Every_door_of_a_firing_room_stays_locked_and_unlocking_one_turns_the_trap_off()
    {
        (ExploitAreaStates areas, DoorStates doors) = Trap(resetSeconds: 10, doors: 2);
        areas.Advance(1.0, [new Vector3D(1050, 0, 100)]);
        Assert.False(doors.Unlock(0));
        Assert.False(doors.Unlock(1));

        areas.Advance(12.0, []);
        Assert.True(doors.Unlock(1));
        Assert.Equal(ExploitPreventionAreaState.Disabled, areas.Get(0));
        Assert.Equal((DoorLockState.Locked, CurrentInteractionState.Idle), (doors.Get(0).State.Lock, doors.Buttons(0).Unlock));
        areas.Advance(13.0, [new Vector3D(1050, 0, 100)]);
        Assert.Equal(ExploitPreventionAreaState.Disabled, areas.Get(0));
        Assert.True(doors.Unlock(0));
    }

    [Fact]
    public void Doors_of_one_room_share_the_area_another_cell_places()
    {
        GameDataSet data = new SyntheticGameData().WithMap(map => map with
        {
            Doors =
            [
                new DoorPlacement("cell", "front") { StartAsLocked = true, ExploitPreventionArea = "area", ExploitPreventionAreaCell = "other" },
                new DoorPlacement("cell", "side"),
                new DoorPlacement("other", "back") { StartAsLocked = true, ExploitPreventionArea = "area" },
            ],
            ExploitPreventionAreas = [new ExploitPreventionAreaPlacement("other", "area")],
        }).Build();
        MapPaths paths = new(data.Maps[0]);
        ReplicationContext replication = new(GameReplication.Catalog, [DoorClasses.InteractionState, DoorClasses.ExploitPreventionAreaState], new Dictionary<ulong, string>());
        DoorCatalog doors = new(replication, paths, data.Maps[0], new UnlockKeys(data.Items));

        ExploitArea area = Assert.Single(doors.Areas);
        Assert.Equal([doors.Doors[0], doors.Doors[2]], area.Doors);
        Assert.Equal(("other", paths.MapObject(paths.Level("other"), "area")), (area.Placement.Cell, area.Guid));
    }

    [Theory]
    [InlineData("used", null, true)]
    [InlineData("used", "used", true)]
    [InlineData(null, "unused", false)]
    [InlineData("unused", null, false)]
    [InlineData("unused", "unused", false)]
    public void A_locked_room_of_a_data_layer_the_raid_does_not_use_neither_fires_nor_opens(string? doorLayer, string? areaLayer, bool fires)
    {
        (ExploitAreaStates areas, DoorStates doors) = Trap(resetSeconds: 10, doorLayer: doorLayer, areaLayer: areaLayer);

        areas.Advance(1.0, [new Vector3D(1050, 0, 100)]);

        Assert.Equal(fires ? ExploitPreventionAreaState.Active : ExploitPreventionAreaState.Disabled, areas.Get(0));
        areas.Advance(12.0, []);
        Assert.Equal(doorLayer != "unused", doors.Unlock(0));
    }

    // Locked doors whose area has a 4 m by 2 m box turned 90 degrees, centred 10 m along X, in a raid with one active data layer.
    private static (ExploitAreaStates Areas, DoorStates Doors) Trap(double resetSeconds, int doors = 1, string? doorLayer = null, string? areaLayer = null)
    {
        string[] active = ["used"];
        DoorPlacement placement = new("cell", "keyed")
        {
            StartAsLocked = true,
            UnlockItems = [new DoorUnlockItem("/Game/Key.Key_C", 1, true)],
            ExploitPreventionArea = "area",
            DataLayer = doorLayer,
        };
        DoorStates states = new([.. Enumerable.Repeat(placement, doors)], active);
        Door[] room = [.. Enumerable.Range(0, doors).Select(index => new Door(index, "cell", 1, [2, 3], 4, 5, [], 6))];
        ExploitPreventionAreaPlacement area = new("cell", "area")
        {
            Triggers = [new TriggerBox(new Vector3D(1000, 0, 100), new Rotator(0, 90, 0), new Vector3D(200, 100, 200))],
            DataLayer = areaLayer,
        };
        return (new ExploitAreaStates([new ExploitArea(0, room, 6, area)], states, resetSeconds, active), states);
    }

    [Fact]
    public void An_absent_data_layer_door_is_not_replicated_when_its_cell_is_visible()
    {
        ScriptedPlayer session = new(gameData: RealMaps.Game(GameNames.Maps.BlueGate));
        Door absent = session.Raid.Doors.Doors.First(door => !session.Raid.DoorStates.Present(door.Index));
        Door present = session.Raid.Doors.Doors.FirstOrDefault(door => session.Raid.DoorStates.Present(door.Index) && door.Cell == absent.Cell)
            ?? session.Raid.Doors.Doors.First(door => session.Raid.DoorStates.Present(door.Index));

        session.Possess();
        session.ReportVisible((absent.Cell, true, false));
        if (present.Cell != absent.Cell)
        {
            session.ReportVisible((present.Cell, true, false));
        }

        foreach (double at in (double[])[100.0, 106.0, .. Enumerable.Range(0, 20).Select(step => 121.0 + (step * 0.5))])
        {
            session.Service(at);
        }

        int absentChannel = session.Raid.Channels.Doors.Channel(absent.Index);
        int presentChannel = session.Raid.Channels.Doors.Channel(present.Index);
        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == absentChannel);
        Assert.Contains(session.Sent, bunch => bunch is { Opened: true } && bunch.Channel == presentChannel);
    }

    [Fact]
    public void Unlocking_without_the_key_keeps_the_door_locked()
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        Door locked = OpenKeyedDoor(session);

        session.Input(30, 33, locked.Unlock!.Value);

        Assert.Equal((0, 1, 1), (session.Channels.DoorUnlocks, session.Channels.MissingDoorKeys, session.Channels.IgnoredDoorRequests));
        Assert.Equal(DoorLockState.Locked, session.Raid.DoorStates.Get(locked.Index).State.Lock);
    }

    [Fact]
    public void Unlocking_with_the_key_takes_it_and_lets_the_door_open()
    {
        Door keyed = new ScriptedPlayer().Raid.Doors.Doors.First(door => door.Unlock is not null);
        DoorKey key = Assert.Single(keyed.Keys);
        ItemDefinition item = TestGameData.Data.Items.All.First(candidate => key.AssetIndexes.Contains((ushort)candidate.UsableIndex));
        ScriptedPlayer session = new(loadout: WithBackpackItem(InventoryTests.StandardLoadout(), item.AssetId));
        Door locked = OpenKeyedDoor(session);
        Assert.Equal(1, session.Member.Inventory.Carrying(key.AssetIndexes));

        int sent = session.Sent.Count;
        session.Input(30, 33, locked.Unlock!.Value);
        session.Service(123.5);

        Assert.Equal((1, 0), (session.Channels.DoorUnlocks, session.Channels.MissingDoorKeys));
        Assert.Equal(DoorLockState.Unlocked, session.Raid.DoorStates.Get(locked.Index).State.Lock);
        Assert.Equal(key.Consume ? 0 : 1, session.Member.Inventory.Carrying(key.AssetIndexes));
        Assert.Equal(4, session.Member.Inventory.Carrying(new HashSet<ushort> { (ushort)TestGameData.RubberDuck.UsableIndex }));
        Assert.Contains(session.Sent.Skip(sent), bunch => bunch.Channel == DoorChannelBase + locked.Index);
        Assert.Contains(session.Sent.Skip(sent), bunch => bunch.Channel == AreaChannel(session, locked));

        session.Input(33, 36, locked.Buttons[0]);
        Assert.Equal(1, session.Channels.DoorPresses);
    }

    // Possesses the character and replicates the first locked door with unlock items.
    private static Door OpenKeyedDoor(ScriptedPlayer session)
    {
        Door locked = session.Raid.Doors.Doors.First(door => door.Unlock is not null);
        session.Possess();
        session.ReportVisible((locked.Cell, true, false));
        foreach (double at in (double[])[100.0, 106.0, 121.0, 121.5, 122.0, 122.5, 123.0])
        {
            session.Service(at);
        }

        Assert.Contains(session.Sent, bunch => bunch is { Opened: true } && bunch.Channel == DoorChannelBase + locked.Index);
        Assert.Contains(session.Sent, bunch => bunch is { Opened: true } && bunch.Channel == AreaChannel(session, locked));
        return locked;
    }

    private static int AreaChannel(ScriptedPlayer session, Door door) =>
        session.Raid.Channels.ExploitAreas.Channel(session.Raid.Doors.Areas.Single(area => area.Doors.Contains(door)).Index);

    // Places one item of asset assetId in a slot of the standard backpack; the sixth one and those after it are free.
    internal static PlayerLoadout WithBackpackItem(PlayerLoadout loadout, long assetId, int slot = 5)
    {
        InventoryItem branch = loadout.Items.Single(item => TestGameData.Items.Definitions.StandardBranch(item.GameAssetId) == TestGameData.Loadout.Branches.Backpack);
        InventoryItem backpack = loadout.Items.Single(item => item.InstanceId == branch.Slots[0]);
        string target = backpack.Slots[slot];
        InventoryItem added = new(Guid.NewGuid().ToString("D"), assetId, 1, [], 0, 0, "", "key", 0);
        return loadout with { Items = [.. loadout.Items.Select(item => item.InstanceId == target ? item with { Slots = [added.InstanceId] } : item), added] };
    }
}
