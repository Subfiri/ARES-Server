using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

public sealed class WorldDoorBlockersTests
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
    public void Place_blocks_door_and_rejects_duplicate()
    {
        WorldDoorBlockers blockers = new();
        DoorBlockerDefinition def = DoorBlocker();

        RaidDoorBlocker? first = blockers.Place(def, s_owner, door: 7, new Vector3D(1, 2, 3), new Rotator(0, 90, 0), world: 1.0);
        Assert.NotNull(first);
        Assert.True(first.Active);
        Assert.Null(first.Health);
        Assert.True(blockers.IsBlocked(7));
        Assert.Same(first, blockers.OnDoor(7));
        Assert.Single(blockers.Live);

        // Duplicate placement on an already-blocked door is rejected.
        Assert.Null(blockers.Place(def, s_owner, door: 7, default, default, world: 2.0));
        Assert.Single(blockers.All);
    }

    [Fact]
    public void Hit_ignores_unbounded_health_and_breaks_when_health_is_supplied()
    {
        WorldDoorBlockers blockers = new();
        DoorBlockerDefinition def = DoorBlocker();

        RaidDoorBlocker unbounded = blockers.Place(def, s_owner, door: 1, default, default, world: 0.0)!;
        Assert.False(blockers.Hit(unbounded.Index, 100, world: 0.5));
        Assert.True(blockers.IsBlocked(1));

        RaidDoorBlocker bounded = blockers.Place(def, s_owner, door: 2, default, default, world: 1.0, maxHealth: 50)!;
        Assert.True(blockers.Hit(bounded.Index, 20, world: 1.5));
        Assert.Equal(30, blockers.All[bounded.Index].Health);
        Assert.True(blockers.IsBlocked(2));

        Assert.True(blockers.Hit(bounded.Index, 40, world: 2.0));
        Assert.Equal(DoorBlockerPhase.Removed, blockers.All[bounded.Index].Phase);
        Assert.False(blockers.IsBlocked(2));
        Assert.Null(blockers.OnDoor(2));
    }

    [Fact]
    public void Remove_and_RemoveAtDoor_unblock_and_allow_reblocking()
    {
        WorldDoorBlockers blockers = new();
        DoorBlockerDefinition def = DoorBlocker();

        RaidDoorBlocker first = blockers.Place(def, s_owner, door: 4, default, default, world: 0.0)!;
        Assert.True(blockers.Remove(first.Index, world: 1.0));
        Assert.False(blockers.Remove(first.Index, world: 1.5));
        Assert.False(blockers.IsBlocked(4));

        RaidDoorBlocker second = blockers.Place(def, s_owner, door: 4, default, default, world: 2.0)!;
        Assert.True(blockers.IsBlocked(4));
        Assert.Equal(second.Index, blockers.OnDoor(4)!.Index);

        Assert.True(blockers.RemoveAtDoor(4, world: 3.0));
        Assert.False(blockers.RemoveAtDoor(4, world: 3.5));
        Assert.False(blockers.IsBlocked(4));
        Assert.Empty(blockers.Live);
    }

    [Fact]
    public void Rejects_non_positive_max_health()
    {
        WorldDoorBlockers blockers = new();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            blockers.Place(DoorBlocker(), s_owner, door: 9, default, default, world: 0.0, maxHealth: 0));
    }
}
