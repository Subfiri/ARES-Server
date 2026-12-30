using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>End-to-end remote flare trap wiring inside <see cref="RaidWorld"/>.</summary>
public sealed class RaidWorldRemoteFlareTrapsTests
{
    private static DeployableTrapDefinition RemoteFlareTrap() => new(
        "DA_Item_Deployable_RemoteFlareTrap",
        "/Game/Pioneer/Items/Deployables/RemoteFlareTrap/BP_Item_Deployable_RemoteFlareTrap.BP_Item_Deployable_RemoteFlareTrap_C",
        1117029558,
        "/Game/Pioneer/Items/Deployables/RemoteFlareTrap/BP_WItem_Deployable_RemoteFlareTrap.BP_WItem_Deployable_RemoteFlareTrap_C",
        HoldDuration: 1,
        Cooldown: 0.5,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: true,
        BlockSprintDuringPrimaryUse: true,
        Placement: new DeployPlacementRules(400, AlignToSurface: true, AlignWithAim: true, LevelOnly: true, MostSlope: 45, GroundTrace: 150, SurfaceOffset: 0),
        ServerTriggers:
        [
            new DeployableTrapTriggerStep("OnDetonationEnd", "Manual", 0),
            new DeployableTrapTriggerStep("WORLDITEM_RemoteUse", "Manual", 0),
            new DeployableTrapTriggerStep("OnDetonationStart", "Manual", 0.5),
            new DeployableTrapTriggerStep("OnEffectSpawn", "Manual", 0),
            new DeployableTrapTriggerStep("OnDead", "GameplayTag", 0),
            new DeployableTrapTriggerStep("OnDisarmed", "Manual", 0),
        ],
        MaxHealth: 15,
        FriendlyFire: true);

    [Fact]
    public void Placed_remote_flare_trap_triggers_and_detonates_through_RaidWorld_Tick()
    {
        (ScriptedPlayer session, _, double at) = PlayerShellTests.Ready();
        RaidWorld raid = session.Raid;

        Vector3D location = session.Member.Motion?.Motion.Position ?? default;
        RaidRemoteFlareTrap placed = raid.PlaceRemoteFlareTrap(session.Member, RemoteFlareTrap(), location, new Rotator(0, 90, 0), at);
        Assert.Equal(RemoteFlareTrapPhase.Standing, placed.Phase);
        Assert.Single(raid.RemoteFlareTraps.Live);

        Assert.True(raid.TriggerRemoteFlareTrap(session.Member, placed.Index, at));
        Assert.Equal(RemoteFlareTrapPhase.Detonating, raid.RemoteFlareTraps.All[placed.Index].Phase);

        raid.Tick(at + 0.25);
        Assert.Equal(RemoteFlareTrapPhase.Detonating, raid.RemoteFlareTraps.All[placed.Index].Phase);

        raid.Tick(at + 0.6);
        Assert.Equal(RemoteFlareTrapPhase.Detonated, raid.RemoteFlareTraps.All[placed.Index].Phase);
        Assert.Empty(raid.RemoteFlareTraps.Live);
    }

    [Fact]
    public void Disarmed_remote_flare_trap_is_removed_on_lethal_hit_through_RaidWorld()
    {
        (ScriptedPlayer session, _, double at) = PlayerShellTests.Ready();
        RaidWorld raid = session.Raid;

        Vector3D location = session.Member.Motion?.Motion.Position ?? default;
        RaidRemoteFlareTrap placed = raid.PlaceRemoteFlareTrap(session.Member, RemoteFlareTrap(), location, new Rotator(0, 90, 0), at);
        Assert.True(raid.DisarmRemoteFlareTrap(placed.Index, at));
        Assert.Equal(RemoteFlareTrapPhase.Disarmed, raid.RemoteFlareTraps.All[placed.Index].Phase);

        Assert.True(raid.HitRemoteFlareTrap(placed.Index, 15, session.Member.Id, at + 0.1));
        Assert.Equal(RemoteFlareTrapPhase.Removed, raid.RemoteFlareTraps.All[placed.Index].Phase);
        Assert.Empty(raid.RemoteFlareTraps.Live);
    }
}
