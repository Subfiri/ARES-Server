using System.Collections.Immutable;

namespace Ares.Structs.Game.Enemies;

/// <summary>Verified part health entry from an enemy <c>BalancingEntryDataAsset</c>.</summary>
/// <param name="QueryName">Identifier query name from <c>AttributeData</c>.</param>
/// <param name="Health">Verified part health value.</param>
public sealed record EnemyPartHealthEntry(string QueryName, double Health);

/// <summary>Verified part damage entry from an enemy <c>BalancingEntryDataAsset</c>.</summary>
/// <param name="QueryName">Identifier query name from <c>DamageData</c>.</param>
/// <param name="DamageType">Serialized damage type name (e.g. <c>Thermal</c>).</param>
/// <param name="Damage">Verified damage magnitude.</param>
public sealed record EnemyDamageEntry(string QueryName, string DamageType, double Damage);

/// <summary>Verified force multiplier/limit row from an enemy <c>BalancingEntryDataAsset</c>.</summary>
/// <param name="QueryName">Identifier query name (or tag name when empty).</param>
/// <param name="VerySmall">Value for <c>VerySmall</c>.</param>
/// <param name="Small">Value for <c>Small</c>.</param>
/// <param name="Medium">Value for <c>Medium</c>.</param>
/// <param name="Heavy">Value for <c>Heavy</c>.</param>
/// <param name="VeryHeavy">Value for <c>VeryHeavy</c>.</param>
public sealed record EnemyForceRow(
    string QueryName,
    double VerySmall,
    double Small,
    double Medium,
    double Heavy,
    double VeryHeavy);

/// <summary>Verified enemy encounter kind inside an <c>EnemyGroupTable</c>.</summary>
/// <param name="EnemyTypePackage">Referenced <c>EnemyTypeDataAsset</c> package path.</param>
/// <param name="Role">Encounter role (e.g. <c>Guard</c>, <c>Hunt</c>).</param>
/// <param name="EncounterType">Encounter type (e.g. <c>Default</c>).</param>
/// <param name="MinCount">Minimum spawn count.</param>
/// <param name="MaxCount">Maximum spawn count.</param>
public sealed record EnemyEncounterKind(
    string EnemyTypePackage,
    string Role,
    string EncounterType,
    int MinCount,
    int MaxCount);

/// <summary>Verified weighted group inside an <c>EnemyGroupTable</c>.</summary>
/// <param name="Weight">Selection weight.</param>
/// <param name="Kinds">Enemy kinds spawned by this group.</param>
public sealed record EnemyGroupEntry(int Weight, ImmutableArray<EnemyEncounterKind> Kinds);

/// <summary>Verified enemy group table extracted from a cooked <c>EnemyGroupTable</c> asset.</summary>
/// <param name="Package">Unreal package path of the table asset.</param>
/// <param name="IdentifierTag">Gameplay tag identifier.</param>
/// <param name="Groups">Weighted spawn groups.</param>
public sealed record EnemyEncounterGroupTable(
    string Package,
    string IdentifierTag,
    ImmutableArray<EnemyGroupEntry> Groups);

/// <summary>Verified scorch periodic damage GameplayEffect (<c>GE_HeavyDrone_LaserScorchDamage</c>).</summary>
/// <param name="Package">Unreal package path of the GameplayEffect asset.</param>
/// <param name="DurationPolicy">Serialized duration policy.</param>
/// <param name="DurationSeconds">Effect duration in seconds.</param>
/// <param name="PeriodSeconds">Periodic tick interval in seconds.</param>
/// <param name="ExecutePeriodicEffectOnApplication">Whether the effect ticks immediately on application.</param>
/// <param name="FireDamageOverride">ScalableFloat override magnitude for <c>FireDamage</c>.</param>
/// <param name="StackingType">Serialized stacking type.</param>
/// <param name="StackLimitCount">Maximum stack count.</param>
/// <param name="StackPeriodResetPolicy">Serialized stack period reset policy.</param>
/// <param name="GrantedTags">Tags granted to the target.</param>
/// <param name="GameplayCueTags">Gameplay cue tags triggered by the effect.</param>
public sealed record ScorchDamageEffectSpec(
    string Package,
    string DurationPolicy,
    double DurationSeconds,
    double PeriodSeconds,
    bool ExecutePeriodicEffectOnApplication,
    double FireDamageOverride,
    string StackingType,
    int StackLimitCount,
    string StackPeriodResetPolicy,
    ImmutableArray<string> GrantedTags,
    ImmutableArray<string> GameplayCueTags);

/// <summary>Verified perception sense configuration extracted from <c>DA_SnitchBot_01_Perception</c>.</summary>
/// <param name="SightRadius">Sight radius in centimetres.</param>
/// <param name="LoseSightRadius">Lose-sight radius in centimetres.</param>
/// <param name="PeripheralVisionAngleDegrees">Peripheral vision half-angle in degrees.</param>
/// <param name="MacularVisionAngleDegrees">Macular vision half-angle in degrees.</param>
/// <param name="StrengthScalar">Sight strength scalar.</param>
/// <param name="VerticalPeripheralFactor">Vertical peripheral vision factor.</param>
/// <param name="VisionFalloff">Vision falloff factor.</param>
/// <param name="AutoSuccessRangeFromLastSeenLocation">Auto-success range from last seen location in centimetres.</param>
/// <param name="SightMaxAgeSeconds">Sight stimulus max age in seconds.</param>
/// <param name="DetectNeutrals">Whether neutrals are detected.</param>
/// <param name="DamageMaxAgeSeconds">Damage stimulus max age in seconds.</param>
/// <param name="HearingInterestRange">Hearing interest range enum name.</param>
/// <param name="HearingMaxAgeSeconds">Hearing stimulus max age in seconds.</param>
/// <param name="NetworkMaxAgeSeconds">Network stimulus max age in seconds.</param>
/// <param name="TouchMaxAgeSeconds">Touch stimulus max age in seconds.</param>
public sealed record SnitchPerceptionSpec(
    double SightRadius,
    double LoseSightRadius,
    double PeripheralVisionAngleDegrees,
    double MacularVisionAngleDegrees,
    double StrengthScalar,
    double VerticalPeripheralFactor,
    double VisionFalloff,
    double AutoSuccessRangeFromLastSeenLocation,
    double SightMaxAgeSeconds,
    bool DetectNeutrals,
    double DamageMaxAgeSeconds,
    string HearingInterestRange,
    double HearingMaxAgeSeconds,
    double NetworkMaxAgeSeconds,
    double TouchMaxAgeSeconds);

/// <summary>
/// Verified definition for Vaporizer (<c>HeavyDrone_Laser</c>) extracted from <c>vaporizer-snitch-v2.json</c>,
/// <c>vaporizer-decoded.json</c>, and <c>DA_HeavyDroneLaser_AI.uasset</c> (10/10 exports decoded).
/// </summary>
public sealed record VaporizerEnemyDefinition(
    string EnemyTypeClass,
    int EnemyTypeId,
    string EnemyTag,
    string DevelopmentAvailability,
    ImmutableArray<string> Tags,
    string PersistenceIdentifier,
    int PersistenceAssetId,
    string EnemyImage,
    string EnemyNameKey,
    string BalancingEntryName,
    string PullResistance,
    bool MultiplyForceOnDestroyed,
    ImmutableArray<EnemyPartHealthEntry> AttributeData,
    ImmutableArray<EnemyDamageEntry> DamageData,
    ImmutableArray<EnemyForceRow> ForceData,
    ImmutableArray<EnemyForceRow> ForceDataConstants,
    ImmutableArray<EnemyForceRow> ForceDataGrabs,
    ImmutableArray<EnemyForceRow> ForceDataDestroyed,
    ScorchDamageEffectSpec ScorchDamageEffect,
    ImmutableArray<string> AttackCooldownGrantedTags,
    EnemyEncounterGroupTable WorldEncounterGroupTable,
    string? AiTemplate,
    string? MeshStyleConfig,
    string? FocusedBeamAbility,
    string? TrackingAbility,
    string? DeadEyeAbility,
    string? AttackCooldownEffect,
    string? LaserDamageEffect,
    string? DeadEyeDamageEffect,
    string? FocusBeamDamageEffect,
    string? SalvagePartItem);

/// <summary>
/// Verified definition for Snitch Onboarding (<c>SnitchBot_Onboarding</c>) extracted from <c>vaporizer-snitch-v2.json</c>.
/// The 3 undecoded Snitch exports remain explicitly <see langword="null"/>.
/// </summary>
public sealed record SnitchOnboardingEnemyDefinition(
    string EnemyTypeClass,
    int EnemyTypeId,
    string EnemyTag,
    string DevelopmentAvailability,
    ImmutableArray<string> Tags,
    string PersistenceIdentifier,
    int PersistenceAssetId,
    string EnemyImage,
    string EnemyNameKey,
    bool ShowInPlayerStats,
    string BalancingEntryName,
    string PullResistance,
    ImmutableArray<EnemyPartHealthEntry> AttributeData,
    ImmutableArray<EnemyForceRow> ForceData,
    ImmutableArray<EnemyForceRow> ForceDataConstants,
    ImmutableArray<EnemyForceRow> ForceDataGrabs,
    SnitchPerceptionSpec Perception,
    EnemyEncounterGroupTable WorldEncounterGroupTable,
    EnemyEncounterGroupTable ReinforcementGroupTable,
    string? SpawnWaveOnboardingAbility,
    string? SpawnWaveAbility,
    string? AiTemplate);

/// <summary>
/// Verified catalog entries for Vaporizer (<c>HeavyDrone_Laser</c>) and Snitch Onboarding (<c>SnitchBot_Onboarding</c>)
/// extracted from cooked Arc Raiders 2.3.0 (UE 5.7.4, CL1438640) assets (89/92 exports decoded; 3 Snitch exports kept null).
/// </summary>
public static class VaporizerSnitchOnboardingCatalog
{
    /// <summary>Total export count recorded in <c>vaporizer-snitch-v2.json</c>.</summary>
    public const int TotalExports = 92;

    /// <summary>Successfully decoded export count (79 baseline + 10 Vaporizer exports decoded via <c>ARES-GameDataExtract</c>).</summary>
    public const int DecodedExports = 89;

    /// <summary>Verified Vaporizer (<c>HeavyDrone_Laser</c>) definition.</summary>
    public static VaporizerEnemyDefinition Vaporizer { get; } = new(
        EnemyTypeClass: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/C_HeavyDrone_Laser.C_HeavyDrone_Laser_C",
        EnemyTypeId: 1639912088,
        EnemyTag: "Enemy.HeavyDrone.Missile",
        DevelopmentAvailability: "UserFacing",
        Tags: ["Online.Release.1.22"],
        PersistenceIdentifier: "Online.Enemy.HeavyDrone_Laser",
        PersistenceAssetId: 1639912088,
        EnemyImage: "/Game/Pioneer/UI/Assets/Images/ARC/T_UI_ARC_LaserRocketeer.T_UI_ARC_LaserRocketeer",
        EnemyNameKey: "ID_ENEMY_LASERROCKETEER_NAME",
        BalancingEntryName: "C_HeavyDrone_Laser",
        PullResistance: "TargetAnchored",
        MultiplyForceOnDestroyed: true,
        AttributeData:
        [
            new EnemyPartHealthEntry("Part.Decorator.ID.Frame", 1500),
            new EnemyPartHealthEntry("Part.Decorator.ID.Hatch", 200),
            new EnemyPartHealthEntry("Part.Decorator.ID.Armor.Light", 240),
            new EnemyPartHealthEntry("Part.Decorator.ID.Flap", 20),
            new EnemyPartHealthEntry("Part.Decorator.ID.Armor.Heavy", 60),
            new EnemyPartHealthEntry("Part.Decorator.ID.Thruster", 104),
            new EnemyPartHealthEntry("Part.HealthGroup.Thruster", 114),
            new EnemyPartHealthEntry("Part.HealthGroup.Armor", 28),
            new EnemyPartHealthEntry("Part.Decorator.ID.Weapon.Laser", 10000),
            new EnemyPartHealthEntry("[Part.Decorator.Group.Indestructible] [Part.Decorator.ID.Weapon.Laser] ", 10000),
            new EnemyPartHealthEntry("Part.Decorator.Group.Critical", 1340),
        ],
        DamageData:
        [
            new EnemyDamageEntry("Part.Decorator.ID.Weapon.Laser", "Thermal", 2),
        ],
        ForceData:
        [
            new EnemyForceRow("ForceCollector.BaseMultiplier", 18, 13, 9.5, 7, 5),
            new EnemyForceRow("ForceCollector.TypeLimit", 4, 2, 2, 1, 1),
        ],
        ForceDataConstants:
        [
            new EnemyForceRow("ForceCollector.BaseMultiplier", 22, 20, 15, 20, 21),
            new EnemyForceRow("ForceCollector.TypeLimit", 4, 2, 2, 1, 1),
        ],
        ForceDataGrabs:
        [
            new EnemyForceRow("ForceCollector.BaseMultiplier", 10, 5, 10, 15, 5),
            new EnemyForceRow("Part.Decorator.ID.Thruster", 10, 5, 10, 15, 5),
        ],
        ForceDataDestroyed:
        [
            new EnemyForceRow("ForceCollector.DestroyedBaseMultiplier", 28, 20, 15, 10, 8),
        ],
        ScorchDamageEffect: new ScorchDamageEffectSpec(
            Package: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserScorchDamage",
            DurationPolicy: "HasDuration",
            DurationSeconds: 1.5,
            PeriodSeconds: 0.1,
            ExecutePeriodicEffectOnApplication: false,
            FireDamageOverride: 0.75,
            StackingType: "AggregateByTarget",
            StackLimitCount: 1,
            StackPeriodResetPolicy: "NeverReset",
            GrantedTags: ["Status.Burning"],
            GameplayCueTags: ["GameplayCue.StatusEffect.Burning"]),
        AttackCooldownGrantedTags: ["Ability.Laser.Cooldown"],
        WorldEncounterGroupTable: new EnemyEncounterGroupTable(
            Package: "/Game/Pioneer/Enemies/EnemyGroupTables/WorldEncountersTable/EGT_StaticWorld_VaporizerGroup_01",
            IdentifierTag: "EnemyTable.StaticWorld.MissileHeavyGroup",
            Groups:
            [
                new EnemyGroupEntry(
                    Weight: 1,
                    Kinds:
                    [
                        new EnemyEncounterKind("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/DataAssets/DA_EnemyType_HeavyDrone_Laser.DA_EnemyType_HeavyDrone_Laser", "Guard", "Default", 1, 1),
                        new EnemyEncounterKind("/Game/Pioneer/Enemies/EliteDrone/Flamethrower/DataAssets/DA_EnemyType_EliteDrone_Flamethrower.DA_EnemyType_EliteDrone_Flamethrower", "Guard", "Default", 1, 1),
                        new EnemyEncounterKind("/Game/Pioneer/Enemies/LightDrone/Wasp/DA_EnemyType_LightDrone_02.DA_EnemyType_LightDrone_02", "Guard", "Default", 2, 2),
                    ]),
                new EnemyGroupEntry(
                    Weight: 1,
                    Kinds:
                    [
                        new EnemyEncounterKind("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/DataAssets/DA_EnemyType_HeavyDrone_Laser.DA_EnemyType_HeavyDrone_Laser", "Guard", "Default", 1, 1),
                        new EnemyEncounterKind("/Game/Pioneer/Enemies/EliteDrone/Flamethrower/DataAssets/DA_EnemyType_EliteDrone_Flamethrower.DA_EnemyType_EliteDrone_Flamethrower", "Guard", "Default", 1, 1),
                        new EnemyEncounterKind("/Game/Pioneer/Enemies/EliteDrone/Hornet/DataAssets/DA_EnemyType_LightDroneElite.DA_EnemyType_LightDroneElite", "Guard", "Default", 1, 1),
                    ]),
            ]),
        AiTemplate: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/DataAssets/DA_HeavyDroneLaser_AI.DA_HeavyDroneLaser_AI",
        MeshStyleConfig: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/DataAssets/CSSC_HeavyDroneLaser.CSSC_HeavyDroneLaser",
        FocusedBeamAbility: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GA_HeavyDrone_LaserFocusedBeam.GA_HeavyDrone_LaserFocusedBeam_C",
        TrackingAbility: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GA_HeavyDroneLaser_Tracking.GA_HeavyDroneLaser_Tracking_C",
        DeadEyeAbility: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GA_HeavyDrone_DeadEye.GA_HeavyDrone_DeadEye_C",
        AttackCooldownEffect: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserAttackCooldown.GE_HeavyDrone_LaserAttackCooldown_C",
        LaserDamageEffect: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserDamage.GE_HeavyDrone_LaserDamage_C",
        DeadEyeDamageEffect: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserDeadEyeDamage.GE_HeavyDrone_LaserDeadEyeDamage_C",
        FocusBeamDamageEffect: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserFocusBeamDamage.GE_HeavyDrone_LaserFocusBeamDamage_C",
        SalvagePartItem: "/Game/Pioneer/Items/Salvage/LaserRocketeerPart_01/DA_Item_Salvage_HeavyDroneLaser_Part.DA_Item_Salvage_HeavyDroneLaser_Part");

    /// <summary>Verified Snitch Onboarding (<c>SnitchBot_Onboarding</c>) definition.</summary>
    public static SnitchOnboardingEnemyDefinition SnitchOnboarding { get; } = new(
        EnemyTypeClass: "/Game/Pioneer/Enemies/SnitchBot/Snitch_02/Onboarding_Variants/SnitchBot_Onboarding/C_SnitchBot_Onboarding.C_SnitchBot_Onboarding_C",
        EnemyTypeId: -688136541,
        EnemyTag: "Enemy.ScoutDrone.SnitchOnboarding",
        DevelopmentAvailability: "UserFacing",
        Tags: ["Online.Release.Base"],
        PersistenceIdentifier: "Online.Enemy.ScoutDroneOnboarding",
        PersistenceAssetId: -688136541,
        EnemyImage: "/Game/Pioneer/UI/Assets/Images/ARC/T_UI_ARC_Snitch.T_UI_ARC_Snitch",
        EnemyNameKey: "ID_ENEMY_SNITCHBOT_NAME",
        ShowInPlayerStats: false,
        BalancingEntryName: "C_SnitchBot_Onboarding",
        PullResistance: "Yeeted",
        AttributeData:
        [
            new EnemyPartHealthEntry("Part.Decorator.ID.Frame", 144),
            new EnemyPartHealthEntry("Part.Decorator.ID.Radar", 150),
            new EnemyPartHealthEntry("Part.Decorator.ID.Head", 100),
            new EnemyPartHealthEntry("Part.Decorator.ID.Armor.Light", 5),
            new EnemyPartHealthEntry("Part.Decorator.HealthGroup.SubParts", 48),
        ],
        ForceData:
        [
            new EnemyForceRow("ForceCollector.BaseMultiplier", 4.8, 3.4, 2.4, 1.7, 1.2),
            new EnemyForceRow("ForceCollector.TypeLimit", 4, 3, 2, 1, 1),
        ],
        ForceDataConstants:
        [
            new EnemyForceRow("ForceCollector.BaseMultiplier", 6, 5.4, 4.8, 4.2, 3.6),
            new EnemyForceRow("ForceCollector.TypeLimit", 4, 3, 2, 1, 1),
        ],
        ForceDataGrabs:
        [
            new EnemyForceRow("ForceCollector.BaseMultiplier", 60, 30, 25, 10, 5),
        ],
        Perception: new SnitchPerceptionSpec(
            SightRadius: 10000,
            LoseSightRadius: 10500,
            PeripheralVisionAngleDegrees: 28,
            MacularVisionAngleDegrees: 8,
            StrengthScalar: 0.3,
            VerticalPeripheralFactor: 1,
            VisionFalloff: 0.55,
            AutoSuccessRangeFromLastSeenLocation: 3000,
            SightMaxAgeSeconds: 15,
            DetectNeutrals: true,
            DamageMaxAgeSeconds: 10,
            HearingInterestRange: "Long",
            HearingMaxAgeSeconds: 20,
            NetworkMaxAgeSeconds: 15,
            TouchMaxAgeSeconds: 10),
        WorldEncounterGroupTable: new EnemyEncounterGroupTable(
            Package: "/Game/Pioneer/Enemies/EnemyGroupTables/WorldEncountersTable/EGT_StaticWorld_Snitch_Onboarding",
            IdentifierTag: "EnemyTable.StaticWorld.SnitchGroup",
            Groups:
            [
                new EnemyGroupEntry(
                    Weight: 1,
                    Kinds:
                    [
                        new EnemyEncounterKind("/Game/Pioneer/Enemies/SnitchBot/Snitch_02/Onboarding_Variants/SnitchBot_Onboarding/DA_EnemyType_SnitchDrone_Onboarding.DA_EnemyType_SnitchDrone_Onboarding", "Guard", "Default", 1, 1),
                    ]),
            ]),
        ReinforcementGroupTable: new EnemyEncounterGroupTable(
            Package: "/Game/Pioneer/Enemies/EnemyGroupTables/Reinforce/EGT_ScoutReinforcements_Onboarding",
            IdentifierTag: "EnemyTable.StaticWorld.SnitchReinforcement",
            Groups:
            [
                new EnemyGroupEntry(
                    Weight: 1,
                    Kinds:
                    [
                        new EnemyEncounterKind("/Game/Pioneer/Enemies/LightDrone/Wasp/DA_EnemyType_LightDrone_02.DA_EnemyType_LightDrone_02", "Hunt", "Default", 1, 1),
                    ]),
            ]),
        SpawnWaveOnboardingAbility: null,
        SpawnWaveAbility: null,
        AiTemplate: null);
}
