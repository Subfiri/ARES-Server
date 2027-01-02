using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;
using VaporizerArc = Ares.Structs.Game.Enemies.VaporizerArc;

namespace Ares.Raid.Tests.World;

/// <summary>The Vaporizer ARC definition, shipped profile and flying procedural laser firing.</summary>
public sealed class VaporizerArcTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x7070;
    private const byte LaserCapabilityId = 0;

    [Fact]
    public void Vaporizer_is_registered_in_arcs_and_shares_heavy_drone_layout()
    {
        ArcClass arc = Arcs.Vaporizer;
        Assert.Contains(arc, Arcs.All);
        Assert.Same(arc, Arcs.Find("vaporizer"));
        Assert.Same(arc, Arcs.Find("VAPORIZER"));
        Assert.Equal("vaporizer", arc.Name);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/C_HeavyDrone_Laser.C_HeavyDrone_Laser_C", arc.Class.Class);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/C_HeavyDrone_Laser.Default__C_HeavyDrone_Laser_C", arc.Class.Archetype);
        Assert.Equal("DA_EnemyType_HeavyDrone_Laser", arc.EnemyType);
        ArcBlackboard expected = RocketeerArc.Class.Blackboard;
        Assert.Equal(expected.Field, arc.Blackboard.Field);
        Assert.Equal(expected.FieldCount, arc.Blackboard.FieldCount);
        Assert.Equal(expected.TransformSlot, arc.Blackboard.TransformSlot);
        Assert.Equal(expected.AiStateSlot, arc.Blackboard.AiStateSlot);
        Assert.Equal(expected.CombatRecordSlot, arc.Blackboard.CombatRecordSlot);
        Assert.Equal(expected.DamageSlot, arc.Blackboard.DamageSlot);
        Assert.Equal(expected.DebrisSlot, arc.Blackboard.DebrisSlot);
        Assert.Equal(expected.TurretAimSlot, arc.Blackboard.TurretAimSlot);
        Assert.Equal(expected.Thrusters, arc.Blackboard.Thrusters);
        Assert.Equal(expected.InitialState.Count, arc.Blackboard.InitialState.Count);
        Assert.Same(ArcAttributeSets.TwoPartSets, arc.AttributeSets);
        Assert.Equal(60000, arc.NetCullDistance);
        Assert.Equal(RocketeerArc.AnimationsSlot, VaporizerArc.AnimationsSlot);
        Assert.Equal(4, VaporizerArc.AnimationCount);
    }

    [Fact]
    public void Shipped_vaporizer_profile_loads_as_a_flying_heavy_drone()
    {
        ArcProfile profile = ShippedContent.Value.ArcProfiles[Arcs.Vaporizer];
        Assert.IsType<ArcMovementProfile>(profile.Movement);
        Assert.NotNull(profile.Awareness);
        Assert.NotNull(profile.Damage);
        Assert.NotNull(profile.Shooting);
    }

    [Fact]
    public void Flying_arc_fires_a_procedural_laser_without_ground_movement()
    {
        ArcProfile baseProfile = ShippedContent.Value.ArcProfiles[Arcs.Vaporizer];
        ArcProfile profile = baseProfile with
        {
            Lasers = new ArcLaserProfile(
                CombatSeconds: 0.1,
                AgainSeconds: 1,
                AimDegrees: 60,
                SpreadDegrees: 0,
                Grenades: [],
                Choices: [new ArcLaserChoice(LaserCapabilityId, [new ArcAttackScore(0, 1), new ArcAttackScore(10000, 1)], MaxUpAngle: null, LeastScore: 0.05)]),
        };
        ArcAbility ability = new(
            LaserCapabilityId,
            new AbilityStates(
                WindUp: new CapabilityStatePath([1, 10]),
                Ready: new CapabilityStatePath([1, 11]),
                Active: new CapabilityStatePath([1, 12]),
                Success: new CapabilityStatePath([1, 13]),
                Failure: new CapabilityStatePath([1, 14]),
                Ending: new CapabilityStatePath([1, 15]),
                EndingFailed: new CapabilityStatePath([1, 15]),
                WindDown: new CapabilityStatePath([1, 16]),
                WindDownFailed: new CapabilityStatePath([1, 16]),
                Idle: new CapabilityStatePath([1, 17])));
        ArcClass arcClass = new(
            "vaporizer-laser-test",
            new ArchetypeClass("/Game/Test/C_VaporizerLaserTest.C_VaporizerLaserTest_C", "/Game/Test/C_VaporizerLaserTest.Default__C_VaporizerLaserTest_C"),
            "DA_EnemyType_VaporizerLaserTest",
            RocketeerArc.Class.Blackboard,
            ArcAttributeSets.TwoPartSets,
            60000,
            new Dictionary<string, TurretStates>(StringComparer.Ordinal))
        {
            Lasers = [ability],
        };
        ArcDamageModel model = new(
            arcClass.Class.Class,
            FramePartId: 0,
            [new ArcDamagePart(0, "Frame_01", [], ArcResistanceGroup.Normal, -1, 1000, false, false, false, PreferParent: false)],
            [new ArcHealthGroup([0], -1, 1)],
            [],
            CanFly: true);
        ArcActivationPattern pattern = new(ArcActivationPatternKind.Procedural, 3, 0.25, 0.02, 0.75, true, ArcProceduralBurstType.Mixed);
        ArcLaser laser = new(
            LaserCapabilityId,
            "Procedural Laser",
            [0],
            1,
            "/Game/Test/CSM_VaporizerLaserTest.CSM_VaporizerLaserTest_C",
            WindUpSeconds: 0.2,
            WindDownSeconds: 0.2,
            Beams: 1,
            BeamGapSeconds: 0.25,
            BeamSeconds: 0.1,
            "/Game/Test/GA_VaporizerLaserTest.GA_VaporizerLaserTest_C",
            Radius: 30,
            Beyond: 1000,
            ShootPast: 0,
            HitsOwner: false,
            OncePerBeam: false,
            "/Game/Test/GE_VaporizerLaserTest.GE_VaporizerLaserTest_C",
            [new ArcAttackDamage(ArcDamageType.Thermal, 10)],
            DamageGapSeconds: 0.1,
            DamageOnTouch: true,
            [new ArcMuzzle(0, "Muzzle", new Transform(Quaternion.Identity, new Vector3D(100, 0, 0), Vector3D.One))])
        {
            Pattern = pattern,
        };
        GameDataSet data = new SyntheticGameData()
            .With(content => content with
            {
                ArcDamageModels = [model],
                ArcLasers = [new ArcLaserSet(arcClass.Class.Class, [laser])],
            })
            .Build();
        ArcBuild build = ArcBuild.From(data, arcClass, profile);
        Dictionary<ArcClass, ArcBuild> builds = new() { [arcClass] = build };
        RaidWorld raid = new ScriptedPlayer().Raid;
        Vector3D origin = new(10000, 10000, 1000);
        Vector3D playerLocation = new(12000, 10000, 910);
        List<ArcLaserLanding> landings = [];
        WorldArcs world = new(raid.State.Replication, raid.Imports, builds, ShippedContent.Value.ArcDamage, collision: null)
        {
            Players = () => [new ArcSensedPlayer(Target, playerLocation, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive }],
            LaserLanded = landings.Add,
        };

        ArcSpawner spawner = new("test", "test", "TestSpawner", origin, 0, "TestTable", [arcClass.EnemyType], [], GroupSearchRadius: 4500, SpawnAreaRadius: 2000);
        WorldArc arc = world.Spawn(arcClass, spawner, [], build.Profile.Movement!, null, 1)!;
        Assert.True(world.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));

        bool sawAim = false;
        for (int frame = 1; frame <= 180; frame++)
        {
            world.Advance(frame * Step);
            if (world.TurretAim(arc).Guns.Any(gun => gun.PartId == 0))
            {
                sawAim = true;
            }
        }

        ArcFireMessage[] messages = [.. world.FireLog(arc).Since(0)];
        Assert.Contains(messages, message => message is ArcActivationMessage { Activation.CapabilityId: LaserCapabilityId });
        Assert.True(sawAim);
        Assert.NotEmpty(landings);
        Assert.All(landings, hit => Assert.Equal(Target, hit.Target));
    }

    [Fact]
    public void Game_data_without_the_vaporizer_damage_model_builds_a_raid_without_it()
    {
        GameDataContent content = GadgetFoundationTests.BaseContent;
        string vaporizer = Arcs.Vaporizer.Class.Class;
        GameDataSet data = GameDataSet.Create(content with
        {
            ArcDamageModels = [.. content.ArcDamageModels.Where(model => model.ArcClass != vaporizer)],
        });

        RaidGameData raid = new(data, data.Map(GameNames.Maps.Dam), ShippedContent.Value);
        Assert.False(raid.ArcBuilds.ContainsKey(Arcs.Vaporizer));
    }
}
