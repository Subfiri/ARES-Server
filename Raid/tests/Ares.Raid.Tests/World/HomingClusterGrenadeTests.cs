using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Unit tests for Seeker Grenade and Wolfpack homing cluster rocket targeting and launch planning.</summary>
public sealed class HomingClusterGrenadeTests
{
    private static readonly RoundShooter s_owner = new(1, 100, 1, default, false);

    private static ThrowableDefinition Seeker(double searchRadius = 2500, double targetDelay = 0.2) => new(
        HomingCluster.SeekerGrenadeTechnicalName,
        "/Game/Pioneer/Items/Throwable/HomingMissileGrenade_01/BP_Item_HomingMissileGrenade.BP_Item_HomingMissileGrenade_C",
        -922322200,
        "/Game/Pioneer/Items/Throwable/HomingMissileGrenade_01/BP_WItem_HomingMissileGrenade.BP_WItem_HomingMissileGrenade_C",
        RemoteTrigger: false,
        ThrowingDuration: 1,
        MaxLaunchVelocity: 1800,
        LowestLaunchVelocityFactor: 0.05,
        SpawnOnThrow: true,
        TriggerType: "Impact",
        Cluster: new HomingClusterSpec(
            Count: 1,
            SearchRadius: searchRadius,
            TargetDelaySeconds: targetDelay,
            SubMunitionBlast: new JumpMineBlast(
                new BlastArea("GETT_HomingMissile_C", 400, [], true),
                false,
                [],
                new ArcAttackDamage(ArcDamageType.Explosive, 90))));

    private static ThrowableDefinition Wolfpack(
        int count = 6,
        double searchRadius = 3000,
        double secondaryRadius = 0,
        double targetDelay = 0.15) => new(
        HomingCluster.WolfpackTechnicalName,
        "/Game/Pioneer/Items/Throwable/ScatterMissileGrenade/BP_Item_ScatterMissileGrenade.BP_Item_ScatterMissileGrenade_C",
        -1074160440,
        "/Game/Pioneer/Items/Throwable/ScatterMissileGrenade/BP_WItem_ScatterMissileGrenade.BP_WItem_ScatterMissileGrenade_C",
        RemoteTrigger: false,
        ThrowingDuration: 1,
        MaxLaunchVelocity: 1600,
        LowestLaunchVelocityFactor: 0.05,
        SpawnOnThrow: true,
        TriggerType: "Start",
        FuseSeconds: 2.0,
        Cluster: new HomingClusterSpec(
            Count: count,
            SearchRadius: searchRadius,
            TargetingRadiusBeyondFirstTarget: secondaryRadius,
            TargetDelaySeconds: targetDelay));

    private static RaidGrenade GrenadeAt(ThrowableDefinition definition, Vector3D location) =>
        new(0, s_owner, definition, thrownAt: 0, fuseSeconds: definition.FuseSeconds ?? double.PositiveInfinity, location, default, default);

    [Fact]
    public void Homing_cluster_filter_accepts_seeker_and_wolfpack_and_rejects_invalid()
    {
        ThrowableDefinition seeker = Seeker();
        ThrowableDefinition wolfpack = Wolfpack();

        Assert.True(WorldGrenades.IsHomingCluster(seeker));
        Assert.True(WorldGrenades.IsSupported(seeker));
        Assert.True(WorldGrenades.IsHomingCluster(wolfpack));
        Assert.True(WorldGrenades.IsSupported(wolfpack));

        Assert.False(WorldGrenades.IsHomingCluster(seeker with { RemoteTrigger = true }));
        Assert.False(WorldGrenades.IsHomingCluster(seeker with { Cluster = null }));
        Assert.False(WorldGrenades.IsHomingCluster(seeker with { Cluster = seeker.Cluster! with { Count = 0 } }));
        Assert.False(WorldGrenades.IsHomingCluster(seeker with { Cluster = seeker.Cluster! with { SearchRadius = 0 } }));
        Assert.False(WorldGrenades.IsHomingCluster(wolfpack with { FuseSeconds = null }));
        Assert.True(WorldGrenades.IsHomingCluster(wolfpack with { TriggerType = "Manual" }));
        Assert.False(WorldGrenades.IsHomingCluster(wolfpack with { TriggerType = "Manual", FuseSeconds = null }));
        Assert.False(WorldGrenades.IsHomingCluster(wolfpack with { TriggerType = "End" }));
    }

    [Fact]
    public void Sub_munitions_target_valid_arcs_within_radius_and_ignore_out_of_range()
    {
        ThrowableDefinition wolfpack = Wolfpack(count: 4, searchRadius: 1000, targetDelay: 0.25);
        RaidGrenade grenade = GrenadeAt(wolfpack, new Vector3D(0, 0, 0));
        ArcBlastBody[] arcs =
        [
            new(10, new Vector3D(900, 0, 0), 50),
            new(2, new Vector3D(400, 0, 0), 50),
            new(99, new Vector3D(1001, 0, 0), 50),
            new(100, new Vector3D(5000, 0, 0), 50),
        ];

        IReadOnlyList<HomingSubMunition> rockets = RaidWorld.PlanClusterRockets(grenade, arcs, wolfpack.Cluster!, now: 12.0);

        Assert.Equal(4, rockets.Count);
        Assert.Equal([2, 10, 2, 10], rockets.Select(r => r.TargetArcIndex));
        foreach (HomingSubMunition rocket in rockets)
        {
            Assert.True(rocket.Distance <= 1000);
            Assert.Equal(12.25, rocket.LaunchAt, 6);
            Assert.Equal(grenade.Location, rocket.Origin);
        }
    }

    [Fact]
    public void Sub_munitions_return_empty_when_no_arcs_within_radius()
    {
        ThrowableDefinition seeker = Seeker(searchRadius: 500);
        RaidGrenade grenade = GrenadeAt(seeker, new Vector3D(0, 0, 0));
        ArcBlastBody[] arcs = [new(1, new Vector3D(600, 0, 0), 50)];

        IReadOnlyList<HomingSubMunition> rockets = RaidWorld.PlanClusterRockets(grenade, arcs, seeker.Cluster!, now: 5.0);

        Assert.Empty(rockets);
    }

    [Fact]
    public void Secondary_radius_limits_additional_targets_around_first_target()
    {
        ThrowableDefinition wolfpack = Wolfpack(count: 4, searchRadius: 2000, secondaryRadius: 500);
        RaidGrenade grenade = GrenadeAt(wolfpack, new Vector3D(0, 0, 0));
        ArcBlastBody[] arcs =
        [
            new(1, new Vector3D(500, 0, 0), 50),
            new(2, new Vector3D(900, 0, 0), 50),
            new(3, new Vector3D(-600, 0, 0), 50),
        ];

        IReadOnlyList<HomingSubMunition> rockets = RaidWorld.PlanClusterRockets(grenade, arcs, wolfpack.Cluster!, now: 1.0);

        Assert.Equal([1, 2, 1, 2], rockets.Select(r => r.TargetArcIndex));
    }

    [Fact]
    public void Timed_wolfpack_and_impact_seeker_can_be_thrown_and_detonated()
    {
        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(null, detonated.Add);

        RaidGrenade wolfpack = grenades.Throw(s_owner, Wolfpack(), default, new Vector3D(1, 0, 0), 7, now: 0);
        grenades.Tick(1.9);
        Assert.False(wolfpack.Detonated);
        grenades.Tick(2.1);
        Assert.True(wolfpack.Detonated);
        Assert.Single(detonated);

        RaidGrenade seeker = grenades.Throw(s_owner, Seeker(), default, new Vector3D(1, 0, 0), 7, now: 2.1);
        Assert.False(seeker.Detonated);
        Assert.Equal(double.PositiveInfinity, seeker.FuseSeconds);
    }
}
