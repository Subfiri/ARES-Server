using Ares.Raid.Tests.World;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests;

/// <summary>Covers Seeker Grenade detonation, homing rocket target cap, no-target fallback, and post-detonation cleanup.</summary>
public sealed class SeekerGrenadeTests
{
    private static readonly RoundShooter s_owner = new(1, 100, 1, default, false);

    private static ThrowableDefinition Seeker(int count = 1, double searchRadius = 2500, double targetDelay = 0.2) => new(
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
            Count: count,
            SearchRadius: searchRadius,
            TargetDelaySeconds: targetDelay,
            SubMunitionBlast: new JumpMineBlast(
                new BlastArea("GETT_HomingMissile_C", 400, [], true),
                false,
                [],
                new ArcAttackDamage(ArcDamageType.Explosive, 90))));

    private static ThrowableDefinition TimedSeeker(int count = 2, double searchRadius = 2000, double fuseSeconds = 1.0) =>
        Seeker(count, searchRadius) with { TriggerType = "Start", FuseSeconds = fuseSeconds };

    private static RaidGrenade GrenadeAt(ThrowableDefinition definition, Vector3D location) =>
        new(0, s_owner, definition, thrownAt: 0, fuseSeconds: definition.FuseSeconds ?? double.PositiveInfinity, location, default, default);

    [Fact]
    public void Detonate_spawns_homing_rocket_for_closest_arc()
    {
        ThrowableDefinition seeker = Seeker(count: 1, searchRadius: 2000, targetDelay: 0.25);
        RaidGrenade grenade = GrenadeAt(seeker, new Vector3D(0, 0, 0));
        ArcBlastBody[] arcs =
        [
            new(11, new Vector3D(1200, 0, 0), 50),
            new(4, new Vector3D(350, 0, 0), 50),
            new(9, new Vector3D(800, 0, 0), 50),
        ];

        IReadOnlyList<HomingSubMunition> rockets = RaidWorld.PlanClusterRockets(grenade, arcs, seeker.Cluster!, now: 10.0);

        HomingSubMunition rocket = Assert.Single(rockets);
        Assert.Equal(4, rocket.TargetArcIndex);
        Assert.Equal(grenade.Index, rocket.GrenadeIndex);
        Assert.Equal(0, rocket.Index);
        Assert.Equal(350, rocket.Distance, 6);
        Assert.Equal(10.25, rocket.LaunchAt, 6);
    }

    [Fact]
    public void Target_cap_limits_spawned_rockets_to_cluster_count()
    {
        ThrowableDefinition seeker = Seeker(count: 2, searchRadius: 3000);
        RaidGrenade grenade = GrenadeAt(seeker, new Vector3D(0, 0, 0));
        ArcBlastBody[] arcs =
        [
            new(1, new Vector3D(300, 0, 0), 50),
            new(2, new Vector3D(500, 0, 0), 50),
            new(3, new Vector3D(700, 0, 0), 50),
            new(4, new Vector3D(900, 0, 0), 50),
        ];

        IReadOnlyList<HomingSubMunition> rockets = RaidWorld.PlanClusterRockets(grenade, arcs, seeker.Cluster!, now: 2.0);

        Assert.Equal(2, rockets.Count);
        Assert.Equal([1, 2], rockets.Select(rocket => rocket.TargetArcIndex));
    }

    [Fact]
    public void No_target_fallback_returns_empty_without_errors()
    {
        ThrowableDefinition seeker = Seeker(count: 3, searchRadius: 500);
        RaidGrenade grenade = GrenadeAt(seeker, new Vector3D(0, 0, 0));

        Assert.Empty(RaidWorld.PlanClusterRockets(grenade, [], seeker.Cluster!, now: 1.0));
        Assert.Empty(RaidWorld.PlanClusterRockets(grenade, [new ArcBlastBody(1, new Vector3D(501, 0, 0), 50)], seeker.Cluster!, now: 1.0));
        Assert.Empty(RaidWorld.PlanClusterRockets(grenade, [new ArcBlastBody(1, new Vector3D(10, 0, 0), 50)], seeker.Cluster! with { Count = 0 }, now: 1.0));
    }

    [Fact]
    public void Detonated_seeker_is_cleaned_up_and_does_not_detonate_twice()
    {
        List<RaidGrenade> detonated = [];
        WorldGrenades grenades = new(null, detonated.Add);
        RaidGrenade thrown = grenades.Throw(s_owner, TimedSeeker(fuseSeconds: 1.0), default, new Vector3D(1, 0, 0), 5, now: 0);

        grenades.Tick(1.1);
        Assert.True(thrown.Detonated);
        Assert.Single(detonated);

        grenades.Tick(2.0);
        grenades.Tick(5.0);
        Assert.Single(detonated);
    }

    [Fact]
    public void Cluster_rockets_list_starts_empty_in_a_new_raid()
    {
        ScriptedPlayer session = new();
        Assert.Empty(session.Raid.ClusterRockets);
    }
}
