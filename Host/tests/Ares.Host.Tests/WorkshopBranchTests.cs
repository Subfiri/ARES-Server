using Ares.Common.Game.Content;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>Focused unit tests for <see cref="WorkshopBranch"/>.</summary>
public sealed class WorkshopBranchTests
{
    private static WorkshopContent Workshop => TestCatalog.Content.Workshop;

    private static InventoryItem MakeNode(long assetId, string path, IReadOnlyList<string> children) =>
        new(
            InstanceId: InventoryProjection.StructuralId(100, path),
            GameAssetId: assetId,
            Amount: 1,
            Slots: children,
            Durability: 0,
            MaxDurability: 0,
            LockedInRound: "",
            ETag: "etag-" + path,
            UpdatedAt: 0);

    [Fact]
    public void Null_workshop_produces_empty_items_but_still_recognizes_station_ids()
    {
        WorkshopBranch branch = new(Workshop, userId: 100, workshop: null, moved: false, MakeNode);
        long firstStation = Workshop.Stations.Values.First();
        string stationId = WorkshopBranch.StationInstanceId(Workshop, userId: 100, firstStation);

        Assert.Empty(branch.Items);
        Assert.True(branch.Contains(stationId));
        Assert.False(branch.Contains("not-a-station-or-slot"));
    }

    [Fact]
    public void StationInstanceId_is_stable_across_upgrade_levels_and_distinct_per_user()
    {
        long firstLevel = Workshop.Stations.Values.First(id => Workshop.FirstLevel(id) == id);
        long upgraded = Workshop.Stations.Values.FirstOrDefault(id => id != firstLevel && Workshop.FirstLevel(id) == firstLevel);

        string user100 = WorkshopBranch.StationInstanceId(Workshop, userId: 100, firstLevel);
        string user200 = WorkshopBranch.StationInstanceId(Workshop, userId: 200, firstLevel);

        Assert.NotEqual(user100, user200);
        if (upgraded != 0)
        {
            Assert.Equal(user100, WorkshopBranch.StationInstanceId(Workshop, userId: 100, upgraded));
        }
    }

    [Fact]
    public void Constructor_builds_root_room_slots_and_tags_station_etag_with_asset_id()
    {
        long stationAsset = Workshop.StartingStations[0];
        PlayerWorkshop workshop = new([new PlayerStation(stationAsset, Slot: 0)]);
        WorkshopBranch branch = new(Workshop, userId: 100, workshop, moved: false, MakeNode);

        // Expect: 1 station + StationSlots slots + room + roomSlot + root.
        Assert.Equal(Workshop.StationSlots + 4, branch.Items.Count);

        string stationId = WorkshopBranch.StationInstanceId(Workshop, userId: 100, stationAsset);
        InventoryItem stationItem = Assert.Single(branch.Items, item => item.InstanceId == stationId);
        Assert.Equal("ares-station-" + stationAsset, stationItem.ETag);
        Assert.True(branch.Contains(stationId));

        InventoryItem slotItem = Assert.Single(branch.Items, item => item.GameAssetId == Workshop.StationSlotAssetId && item.Slots.Contains(stationId));
        Assert.True(branch.Contains(slotItem.InstanceId));

        InventoryItem room = Assert.Single(branch.Items, item => item.GameAssetId == Workshop.RoomAssetId);
        Assert.Equal(Workshop.StationSlots, room.Slots.Count);
    }

    [Fact]
    public void Move_rejects_unknown_station_unknown_slot_and_unowned_station()
    {
        long ownedAsset = Workshop.StartingStations[0];
        PlayerWorkshop workshop = new([new PlayerStation(ownedAsset, Slot: 0)]);
        WorkshopBranch branch = new(Workshop, userId: 100, workshop, moved: false, MakeNode);

        string ownedId = WorkshopBranch.StationInstanceId(Workshop, userId: 100, ownedAsset);
        string validSlotId = branch.Items.First(item => item.GameAssetId == Workshop.StationSlotAssetId).InstanceId;

        Assert.Null(branch.Move(workshop, [new SetItemParents("unknown-station", [validSlotId])], out bool c1));
        Assert.False(c1);

        Assert.Null(branch.Move(workshop, [new SetItemParents(ownedId, ["unknown-slot"])], out bool c2));
        Assert.False(c2);

        long unownedAsset = Workshop.Stations.Values.First(id => Workshop.FirstLevel(id) != Workshop.FirstLevel(ownedAsset));
        string unownedId = WorkshopBranch.StationInstanceId(Workshop, userId: 100, unownedAsset);
        Assert.Null(branch.Move(workshop, [new SetItemParents(unownedId, [validSlotId])], out bool c3));
        Assert.False(c3);
    }

    [Fact]
    public void Move_on_fixed_station_order_keeps_workshop_unchanged()
    {
        Assert.NotEmpty(Workshop.StationOrder);
        long firstAsset = Workshop.StationOrder[0];
        PlayerWorkshop workshop = new([new PlayerStation(firstAsset, Slot: 0)]);
        WorkshopBranch branch = new(Workshop, userId: 100, workshop, moved: false, MakeNode);

        string stationId = WorkshopBranch.StationInstanceId(Workshop, userId: 100, firstAsset);
        string otherSlotId = branch.Items.Last(item => item.GameAssetId == Workshop.StationSlotAssetId).InstanceId;

        PlayerWorkshop? result = branch.Move(workshop, [new SetItemParents(stationId, [otherSlotId])], out bool changed);

        Assert.Same(workshop, result);
        Assert.False(changed);
    }
}
