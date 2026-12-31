using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.Tests.World;

/// <summary>The two locked root cellars of Blue Gate, whose hatches open by themselves once someone unlocks them.</summary>
public sealed class RootCellarDoorTests
{
    private const string Blueprint = "BP_InteractiveDoor_RootCellar_01_C";

    private static RaidGameData Game
    {
        get
        {
            RaidGameData game = RealMaps.Game(GameNames.Maps.BlueGate);
            if (!game.Map.Doors.Any(door => door.OpensForGood))
            {
                Assert.Skip("The game data was extracted before it told that the hatches open for good");
            }

            return game;
        }
    }

    [Fact]
    public void Only_the_locked_hatches_open_for_good()
    {
        DoorPlacement[] hatches = [.. Game.Map.Doors.Where(door => door.OpensForGood)];

        Assert.Equal(2, hatches.Length);
        Assert.All(hatches, hatch => Assert.StartsWith(Blueprint, hatch.Actor, StringComparison.Ordinal));
        Assert.All(hatches, hatch => Assert.True(hatch is { StartAsLocked: true, StartAsOpened: false }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_hatch_takes_the_key_and_opens_for_everyone_for_good(int hatch)
    {
        DoorKey key = Assert.Single(Hatch(new ScriptedPlayer(gameData: Game).Raid, hatch).Keys);
        ItemDefinition item = TestGameData.Data.Items.All.First(candidate => key.AssetIndexes.Contains((ushort)candidate.UsableIndex));
        ScriptedPlayer session = new(loadout: DoorUnlockTests.WithBackpackItem(InventoryTests.StandardLoadout(), item.AssetId), gameData: Game);
        RaidWorld raid = session.Raid;
        Door door = Hatch(raid, hatch);
        double at = Show(session, door, 100);
        Assert.Equal((DoorLockState.Locked, DoorOpenState.Closed), States(raid, door));

        session.Input(30, 33, door.Unlock!.Value);
        raid.Tick(at);
        Assert.Equal((1, 0), (session.Channels.DoorUnlocks, session.Member.Inventory.Carrying(key.AssetIndexes)));
        Assert.Equal((DoorLockState.Unlocked, DoorOpenState.Opening), States(raid, door));
        raid.Tick(at + raid.GameData.Map.Doors[door.Index].OpeningSeconds!.Value + 0.1);
        Assert.Equal((DoorLockState.Unlocked, DoorOpenState.Open), States(raid, door));

        // Its buttons are off, so nobody shuts it again.
        Assert.Equal(CurrentInteractionState.Disabled, raid.DoorStates.Buttons(door.Index).OpenClose);
        Assert.False(raid.DoorStates.Press(door.Index, at + 60));
        raid.Tick(at + 600);
        Assert.Equal(DoorOpenState.Open, States(raid, door).Open);

        // Who comes later finds it open.
        ScriptedPlayer late = new(session, 43);
        Show(late, door, at + 601);
        ChannelBunch open = Assert.Single(late.Sent, bunch => bunch.Opened && bunch.Channel == raid.Channels.Doors.Channel(door.Index));
        Assert.Equal(raid.Doors.OpenBunch(door, open.Channel, open.Sequence!.Value, raid.DoorStates.Buttons(door.Index), raid.DoorStates.Get(door.Index).State).Payload, open.Payload);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void The_way_down_is_blocked_until_the_hatch_opens(int hatch)
    {
        MapData map = Game.Map;
        MapCollision collision = RealMaps.Collision(GameNames.Maps.BlueGate);
        int index = map.Doors.Index().Where(door => door.Item.OpensForGood).ElementAt(hatch).Index;
        DoorPlacement placement = map.Doors[index];
        string[] layers = [placement.DataLayer!];
        DoorStates states = new(map.Doors, layers);
        CollisionWorld world = new(RealMaps.Trees(GameNames.Maps.BlueGate), layers) { Doors = new DoorCollision(collision, map.Doors, states) };
        BodyPlacement[] leaves =
        [
            .. collision.DoorParts.Where(part => part.Kind == DoorPartKind.ClosedLeaf && part.Door == placement.Actor).Select(part => collision.Placements[part.Placement])
                .Where(part => collision.Cells[part.CellIndex].PackageName == placement.Cell),
        ];

        // One of its boards is hollow where its middle is.
        Assert.Equal(leaves.Length - 1, leaves.Count(InTheWay));
        Assert.True(states.Unlock(index));
        states.Advance(0);
        Assert.Equal(leaves.Length - 1, leaves.Count(InTheWay));
        states.Advance(100);
        Assert.True(states.IsOpen(index));
        Assert.All(leaves, leaf => Assert.False(InTheWay(leaf)));
        return;

        bool InTheWay(BodyPlacement leaf) => world.OverlapCapsule(
            new Vector3D((leaf.WorldMinimum.X + leaf.WorldMaximum.X) / 2, (leaf.WorldMinimum.Y + leaf.WorldMaximum.Y) / 2, (leaf.WorldMinimum.Z + leaf.WorldMaximum.Z) / 2),
            Quaternion.Identity, 10, 10, PlacementFlags.BlocksPawn);
    }

    private static Door Hatch(RaidWorld raid, int hatch) => raid.Doors.Doors.Where(door => raid.GameData.Map.Doors[door.Index].OpensForGood).ElementAt(hatch);

    private static (DoorLockState Lock, DoorOpenState Open) States(RaidWorld raid, Door door) =>
        (raid.DoorStates.Get(door.Index).State.Lock, raid.DoorStates.Get(door.Index).State.Open);

    // Lets a client show the level of a hatch and gives it time to get what is in it; returns when that was.
    private static double Show(ScriptedPlayer session, Door door, double at)
    {
        session.Possess();
        session.ReportVisible((door.Cell, true, false));
        for (int step = 0; step < 60; step++)
        {
            session.Service(at += 0.5);
        }

        return at;
    }
}
