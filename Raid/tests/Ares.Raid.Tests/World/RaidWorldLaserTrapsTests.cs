using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>End-to-end laser tripwire trap wiring inside <see cref="RaidWorld"/>.</summary>
public sealed class RaidWorldLaserTrapsTests
{
    private const double DestroyDelay = 0.20000000298023224;

    private static readonly DeployableTrapTriggerStep[] s_laserTriggers =
    [
        new(WorldLaserTraps.OnArmedServer, "Manual", 0),
        new(WorldLaserTraps.OnTriggeredServer, "Manual", 0),
        new(WorldLaserTraps.OnDestroyServer, "Manual", DestroyDelay),
        new(WorldLaserTraps.OnHealthDepletedArmed, "GameplayTag", 0),
        new(WorldLaserTraps.OnHealthDepletedDisarmed, "GameplayTag", 0),
        new(WorldLaserTraps.OnManualTriggerServer, "Manual", 0),
        new(WorldLaserTraps.OnDisarmed, "Manual", 0),
    ];

    private static readonly DeployPlacementRules s_placement = new(500, true, true, false, 45, 0, 0);

    private static DeployableTrapDefinition LaserTrap(string technicalName, long assetId, string leaves) =>
        new(
            technicalName,
            $"/Game/Pioneer/Items/Deployables/{technicalName}/BP_Item_{technicalName}.BP_Item_{technicalName}_C",
            assetId,
            $"/Game/Pioneer/Items/Deployables/{technicalName}/BP_WItem_{technicalName}.BP_WItem_{technicalName}_C",
            1,
            0.5,
            true,
            false,
            true,
            s_placement,
            s_laserTriggers,
            MaxHealth: 5,
            FriendlyFire: true,
            Leaves: leaves);

    [Theory]
    [InlineData("DA_Item_LaserTrap_DoTGrenade", -1996442482L, "/Game/Pioneer/Items/Throwable/DoTGrenade/BP_WItem_IncendiaryGrenade.BP_WItem_IncendiaryGrenade_C")]
    [InlineData("DA_Item_LaserTrap_SmokeGrenade", 1117674957L, "/Game/Pioneer/Items/Throwable/SmokeGrenade/BP_WItem_SmokeGrenade_NEW.BP_WItem_SmokeGrenade_NEW_C")]
    [InlineData("DA_Item_LaserTrap_StaminaDoT", -871523219L, "/Game/Pioneer/Items/Throwable/StaminaDoTGrenade/BP_WItem_Throwable_StaminaDoTGrenade.BP_WItem_Throwable_StaminaDoTGrenade_C")]
    [InlineData("DA_Item_LaserTrap_ThrowableDecoy", 305351814L, "/Game/Pioneer/Items/Throwable/ThrowableDecoy/BP_WItem_ThrowableDecoy.BP_WItem_ThrowableDecoy_C")]
    public void PutDown_arm_trigger_and_tick_spends_trap_in_RaidWorld(string name, long assetId, string leaves)
    {
        (ScriptedPlayer session, _, double at) = PlayerShellTests.Ready();
        RaidWorld raid = session.Raid;
        DeployableTrapDefinition def = LaserTrap(name, assetId, leaves);

        RaidLaserTrap placed = raid.PutDownLaserTrap(session.Member, def, new Vector3D(10, 20, 30), new Rotator(0, 90, 0), at);
        Assert.Equal(LaserTrapPhase.Placed, placed.Phase);
        Assert.Equal(session.Member.Id, placed.Owner.Id);
        Assert.Single(raid.LaserTraps.Live);

        Assert.True(raid.LaserTraps.Arm(placed.Index, raid.WorldSeconds(at)));
        Assert.True(raid.LaserTraps.Trigger(placed.Index, raid.WorldSeconds(at)));
        Assert.Equal(LaserTrapPhase.Triggered, raid.LaserTraps.All[placed.Index].Phase);

        raid.Tick(at + DestroyDelay - 0.05);
        Assert.Empty(raid.SpentLaserTraps);

        raid.Tick(at + DestroyDelay + 0.05);
        RaidLaserTrap spent = Assert.Single(raid.SpentLaserTraps);
        Assert.Equal(leaves, spent.Trap.Leaves);
        Assert.Equal(LaserTrapPhase.Spent, raid.LaserTraps.All[placed.Index].Phase);
        Assert.Empty(raid.LaserTraps.Live);
    }

    [Fact]
    public void Disarm_and_lethal_hit_removes_without_spending_in_RaidWorld()
    {
        (ScriptedPlayer session, _, double at) = PlayerShellTests.Ready();
        RaidWorld raid = session.Raid;
        DeployableTrapDefinition def = LaserTrap("DA_Item_LaserTrap_SmokeGrenade", 1117674957L, "/Game/Pioneer/Items/Throwable/SmokeGrenade/BP_WItem_SmokeGrenade_NEW.BP_WItem_SmokeGrenade_NEW_C");

        RaidLaserTrap placed = raid.PutDownLaserTrap(session.Member, def, default, default, at);
        double world = raid.WorldSeconds(at);
        Assert.True(raid.LaserTraps.Arm(placed.Index, world));
        Assert.True(raid.LaserTraps.Disarm(placed.Index, world));
        Assert.True(raid.LaserTraps.Hit(placed.Index, 5, session.Member.Id, world));

        raid.Tick(at + 1.0);
        Assert.Equal(LaserTrapPhase.Removed, raid.LaserTraps.All[placed.Index].Phase);
        Assert.Empty(raid.SpentLaserTraps);
        Assert.Empty(raid.LaserTraps.Live);
    }
}
