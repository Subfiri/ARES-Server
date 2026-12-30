using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

public sealed class RaidWorldDoorBlockersTests
{
    private static readonly RoundShooter s_owner = new(100, 1, 10, default, false);

    private static DoorBlockerDefinition DoorBlocker() =>
        new(
            "DA_Item_DoorBlocker",
            "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_Item_DoorBlocker.BP_Item_DoorBlocker_C",
            -699310837,
            ConsumedOnUse: true,
            EquipTime: 0.25,
            UnequipTime: 0.3,
            ReEquipTime: 0.25,
            MaxStackCount: 3,
            Weight: 0.2,
            DeployedActorClass: "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_DeployedDoorBlocker.BP_DeployedDoorBlocker_C",
            PreviewActorClass: "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_Actor_DoorBlocker_PreviewMesh.BP_Actor_DoorBlocker_PreviewMesh_C",
            ItemActorClass: "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_ItemActor_DoorBlocker.BP_ItemActor_DoorBlocker_C",
            DeploymentEffect: "/Game/Pioneer/Effects/DataAssets/Items/DA_DeploymentProgress.DA_DeploymentProgress",
            CompleteSound: "/Game/Pioneer/Audio/Gadgets/DoorBlocker/DoorBlocker_Deploy.DoorBlocker_Deploy");

    [Fact]
    public void RaidWorld_places_hits_and_removes_door_blockers()
    {
        const double Now = 10.0;
        RaidWorlds worlds = new(TestGameData.Raid, () => Now, null, () => 7);
        worlds.Prepare("door-blocker-test", [1]);
        RaidWorld world = worlds.Current!;

        Assert.False(world.IsDoorBlocked(3));

        RaidDoorBlocker? placed = world.PlaceDoorBlocker(
            DoorBlocker(),
            s_owner,
            door: 3,
            new Vector3D(1, 2, 3),
            new Rotator(0, 90, 0),
            maxHealth: 40);

        Assert.NotNull(placed);
        Assert.True(world.IsDoorBlocked(3));
        Assert.Null(world.PlaceDoorBlocker(DoorBlocker(), s_owner, door: 3, default, default));

        Assert.True(world.HitDoorBlocker(placed.Index, 15));
        Assert.True(world.IsDoorBlocked(3));
        Assert.Equal(25, world.DoorBlockers.All[placed.Index].Health);

        Assert.True(world.HitDoorBlocker(placed.Index, 25));
        Assert.False(world.IsDoorBlocked(3));
        Assert.Equal(DoorBlockerPhase.Removed, world.DoorBlockers.All[placed.Index].Phase);

        RaidDoorBlocker? replaced = world.PlaceDoorBlocker(DoorBlocker(), s_owner, door: 3, default, default);
        Assert.NotNull(replaced);
        Assert.Null(replaced.Health);
        Assert.False(world.HitDoorBlocker(replaced.Index, 100));
        Assert.True(world.RemoveDoorBlockerAtDoor(3));
        Assert.False(world.IsDoorBlocked(3));
    }
}
