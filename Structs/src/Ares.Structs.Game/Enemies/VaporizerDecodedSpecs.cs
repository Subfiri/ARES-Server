using System.Collections.Immutable;

namespace Ares.Structs.Game.Enemies;

/// <summary>Verified CDO values from <c>C_HeavyDrone_Laser</c>.</summary>
public sealed record VaporizerCdoSpec(
    string StyleClass,
    string Mesh,
    int SpawnBudgetCost,
    int ThreatLevel,
    bool HasNavData,
    double AgentRadius,
    double AgentHeight,
    ImmutableArray<string> QuestGroupTags);

/// <summary>One tier of <c>HoverMovementComponent1_GEN_VARIABLE.SpeedMatrix</c>.</summary>
public sealed record VaporizerSpeedTier(double MaxLean, double RotationSpeed, double AdditionalForce);

/// <summary>Verified hover movement values from <c>C_HeavyDrone_Laser</c>.</summary>
public sealed record VaporizerHoverMovementSpec(
    double WallAvoidanceStrength,
    bool UseSimpleThrustModel,
    double SimpleThrustModelHeaviness,
    double AdditionalSpeedFactorZ,
    double WindForceMultiplier,
    string AgentSize,
    double DestroyedThrusterUnstableFactor,
    double BrokenThrusterFastMultiplier,
    double BrokenThrusterVeryFastMultiplier,
    VaporizerSpeedTier VerySlow,
    VaporizerSpeedTier Slow,
    VaporizerSpeedTier Normal,
    VaporizerSpeedTier Fast,
    VaporizerSpeedTier VeryFast);

/// <summary>Verified damage/cooldown gameplay effect values for Vaporizer lasers.</summary>
public sealed record VaporizerEffectSpec(
    string Path,
    string DurationPolicy,
    double? DurationSeconds,
    double? PeriodSeconds,
    bool? ExecutePeriodicOnApplication,
    int? DamageType,
    double? DamageAmount);

/// <summary>Verified tracking/chase laser parameters from <c>CSM_HeavyDrone_LaserChase</c>.</summary>
public sealed record VaporizerChaseSpec(
    double MinChaseSpeed,
    double MinChaseDistance,
    double MaxChaseSpeed,
    double MaxChaseDistance,
    double MaxCapabilityTraceLength);

/// <summary>Verified laser ability specification decoded from Vaporizer's <c>GA_*</c> and <c>CSM_*</c> assets.</summary>
public sealed record VaporizerLaserAbilitySpec(
    string Name,
    string AbilityPath,
    string AbilityScript,
    string StateMachinePath,
    string StateMachineTemplate,
    bool IsTurret,
    string MuzzleSocketName,
    double LaserRadius,
    double LaserExtensionPastTarget,
    double? MaxScorchAllowedSlopeAngle,
    bool IgnoreAbilityOwner,
    double WindUpSeconds,
    double WindDownSeconds,
    double? DurationSeconds,
    bool? HitOnlyOnce,
    string? ActivationPattern,
    int? NumberOfActivations,
    double? TimeBetweenActivations,
    double? DesiredPatternDuration,
    double? TimeBetweenActivationsRandomness,
    double? ShootPastTargetAmount,
    bool? DispersionTracePath,
    VaporizerChaseSpec? Chase,
    int? MaxNumTargets,
    double? TimeBetweenWindups,
    double? TimeBetweenLastWindupAndFirstActivation,
    double? TimeBetweenShots,
    double? WindDownFailedSeconds);

/// <summary>Verified salvage part metadata from <c>DA_Item_Salvage_HeavyDroneLaser_Part</c>.</summary>
public sealed record VaporizerSalvagePartSpec(
    string Path,
    double Weight,
    int MaxStackCount,
    int ItemCategory,
    int Purpose,
    string DialogueObjectTag,
    ImmutableArray<string> DropTags,
    ImmutableArray<string> Tags,
    ImmutableArray<string> InventoryItemTypeTags);

/// <summary>Verified skeletal socket entry from <c>SK_HeavyDrone_Laser_01</c>.</summary>
public sealed record VaporizerSocketSpec(string Name, string Bone, double X, double Y, double Z);

/// <summary>One entry of <c>PotentialThreatRequirement.Values</c> from <c>DA_HeavyDroneLaser_AI</c>.</summary>
public sealed record VaporizerSensingThresholdSpec(string Sense, double ValueThreshold);

/// <summary>
/// Verified <c>DA_HeavyDroneLaser_AI</c> (<c>/Script/EmbarkAI.AITemplateDataAsset</c>) properties decoded
/// from raw <c>.uasset</c> bytes against <c>ArcRaiders_2.3.0_UE5.7.4_CL1438640.usmap</c>.
/// </summary>
public sealed record VaporizerAiTemplateSpec(
    string NavigationCapability,
    double MinimumProximityRequiredDefault,
    double MinLookAheadDistance,
    double MaxLookAheadDistance,
    double MinimumHeightAboveGround,
    string FocusingFunction,
    string TargetingFunction,
    string AlertnessStateProgram,
    ImmutableArray<VaporizerSensingThresholdSpec> PotentialThreatThresholds,
    double LocalNetworkMessageRange,
    double LocalNetworkMessageBroadcastIntervalSeconds,
    string SmartObjectIdleGuardQuery);

/// <summary>
/// Additional decoded <c>C_HeavyDrone_Laser</c> (Vaporizer) specifications extracted from Arc Raiders Paks
/// into <c>vaporizer-decoded.json</c> and <c>DA_HeavyDroneLaser_AI.uasset</c> (10/10 Vaporizer exports decoded).
/// </summary>
public static class VaporizerDecodedSpecs
{
    /// <summary>Verified CDO values for <c>C_HeavyDrone_Laser</c>.</summary>
    public static VaporizerCdoSpec Cdo { get; } = new(
        StyleClass: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/CS_HeavyDrone_Laser.CS_HeavyDrone_Laser_C",
        Mesh: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Art/SK_HeavyDrone_Laser_01.SK_HeavyDrone_Laser_01",
        SpawnBudgetCost: 25,
        ThreatLevel: 60,
        HasNavData: true,
        AgentRadius: 250,
        AgentHeight: 500,
        QuestGroupTags:
        [
            "Quest.Groups.Enemies.AllARC",
            "Quest.Groups.Enemies.Flying",
            "Quest.Groups.Enemies.Bastion&Leaper&Rocketeer",
            "Quest.Groups.Enemies.Armored",
            "Quest.Groups.Enemies.ARCDealingFireDamage",
        ]);

    /// <summary>Verified hover movement values for <c>C_HeavyDrone_Laser</c>.</summary>
    public static VaporizerHoverMovementSpec HoverMovement { get; } = new(
        WallAvoidanceStrength: 0.7,
        UseSimpleThrustModel: true,
        SimpleThrustModelHeaviness: 0.8,
        AdditionalSpeedFactorZ: 0.2,
        WindForceMultiplier: 0.85,
        AgentSize: "/Script/Angelscript.EmbarkHpaAgentSize_Large",
        DestroyedThrusterUnstableFactor: 0.2,
        BrokenThrusterFastMultiplier: 0.95,
        BrokenThrusterVeryFastMultiplier: 0.9,
        VerySlow: new VaporizerSpeedTier(16, 0.8, 400),
        Slow: new VaporizerSpeedTier(24, 1.6, 800),
        Normal: new VaporizerSpeedTier(30, 2.6, 1400),
        Fast: new VaporizerSpeedTier(33.5, 5.3, 2700),
        VeryFast: new VaporizerSpeedTier(37.5, 6.5, 3600));

    /// <summary>Verified <c>GE_HeavyDrone_LaserDamage</c>.</summary>
    public static VaporizerEffectSpec LaserDamageEffect { get; } = new(
        "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserDamage.GE_HeavyDrone_LaserDamage_C",
        "Infinite",
        null,
        0.1,
        true,
        0,
        2);

    /// <summary>Verified <c>GE_HeavyDrone_LaserDeadEyeDamage</c>.</summary>
    public static VaporizerEffectSpec DeadEyeDamageEffect { get; } = new(
        "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserDeadEyeDamage.GE_HeavyDrone_LaserDeadEyeDamage_C",
        "HasDuration",
        0.1,
        1.0,
        true,
        2,
        40);

    /// <summary>Verified <c>GE_HeavyDrone_LaserFocusBeamDamage</c>.</summary>
    public static VaporizerEffectSpec FocusBeamDamageEffect { get; } = new(
        "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserFocusBeamDamage.GE_HeavyDrone_LaserFocusBeamDamage_C",
        "Infinite",
        null,
        0.1,
        true,
        2,
        10);

    /// <summary>Verified <c>GE_HeavyDrone_LaserAttackCooldown</c> (decoded via <c>ConstructableGameplayEffect</c> schema).</summary>
    public static VaporizerEffectSpec AttackCooldownEffect { get; } = new(
        "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserAttackCooldown.GE_HeavyDrone_LaserAttackCooldown_C",
        "HasDuration",
        1.0,
        null,
        null,
        null,
        null);

    /// <summary>Verified <c>Tracking Laser</c> ability specification.</summary>
    public static VaporizerLaserAbilitySpec TrackingLaser { get; } = new(
        Name: "Tracking Laser",
        AbilityPath: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GA_HeavyDroneLaser_Tracking.GA_HeavyDroneLaser_Tracking_C",
        AbilityScript: "ULaserAbility",
        StateMachinePath: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/CSM_HeavyDrone_LaserChase.CSM_HeavyDrone_LaserChase_C",
        StateMachineTemplate: "SM_ChaseTarget_NoFreeze",
        IsTurret: false,
        MuzzleSocketName: "Muzzle",
        LaserRadius: 8.0,
        LaserExtensionPastTarget: 5000.0,
        MaxScorchAllowedSlopeAngle: null,
        IgnoreAbilityOwner: false,
        WindUpSeconds: 1.0,
        WindDownSeconds: 2.0,
        DurationSeconds: null,
        HitOnlyOnce: null,
        ActivationPattern: "Duration",
        NumberOfActivations: null,
        TimeBetweenActivations: 5.0,
        DesiredPatternDuration: null,
        TimeBetweenActivationsRandomness: null,
        ShootPastTargetAmount: null,
        DispersionTracePath: null,
        Chase: new VaporizerChaseSpec(500, 1000, 650, 3500, 18000.0),
        MaxNumTargets: null,
        TimeBetweenWindups: null,
        TimeBetweenLastWindupAndFirstActivation: null,
        TimeBetweenShots: null,
        WindDownFailedSeconds: null);

    /// <summary>Verified <c>Focused Beams</c> ability specification.</summary>
    public static VaporizerLaserAbilitySpec FocusedBeamLaser { get; } = new(
        Name: "Focused Beams",
        AbilityPath: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GA_HeavyDrone_LaserFocusedBeam.GA_HeavyDrone_LaserFocusedBeam_C",
        AbilityScript: "ULaserAbility",
        StateMachinePath: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/CSM_HeavyDroneLaser_FocusedBeam.CSM_HeavyDroneLaser_FocusedBeam_C",
        StateMachineTemplate: "SM_BasicTurretCapability",
        IsTurret: true,
        MuzzleSocketName: "Muzzle",
        LaserRadius: 5.0,
        LaserExtensionPastTarget: 1000.0,
        MaxScorchAllowedSlopeAngle: -1.0,
        IgnoreAbilityOwner: false,
        WindUpSeconds: 1.0,
        WindDownSeconds: 2.0,
        DurationSeconds: 0.1,
        HitOnlyOnce: true,
        ActivationPattern: "Procedural",
        NumberOfActivations: 8,
        TimeBetweenActivations: 0.3,
        DesiredPatternDuration: 1.25,
        TimeBetweenActivationsRandomness: 0.05,
        ShootPastTargetAmount: 5000.0,
        DispersionTracePath: true,
        Chase: null,
        MaxNumTargets: null,
        TimeBetweenWindups: null,
        TimeBetweenLastWindupAndFirstActivation: null,
        TimeBetweenShots: null,
        WindDownFailedSeconds: null);

    /// <summary>Verified <c>Dead Eye</c> multi-target laser ability specification.</summary>
    public static VaporizerLaserAbilitySpec DeadEyeLaser { get; } = new(
        Name: "Dead Eye",
        AbilityPath: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GA_HeavyDrone_DeadEye.GA_HeavyDrone_DeadEye_C",
        AbilityScript: "UMultiTargetLaserAbility",
        StateMachinePath: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/CSM_HeavyDroneLaser_DeadEye.CSM_HeavyDroneLaser_DeadEye_C",
        StateMachineTemplate: "SM_BasicCapability",
        IsTurret: false,
        MuzzleSocketName: "Muzzle",
        LaserRadius: 5.0,
        LaserExtensionPastTarget: 1000.0,
        MaxScorchAllowedSlopeAngle: -1.0,
        IgnoreAbilityOwner: false,
        WindUpSeconds: 1.0,
        WindDownSeconds: 5.0,
        DurationSeconds: 0.1,
        HitOnlyOnce: true,
        ActivationPattern: null,
        NumberOfActivations: null,
        TimeBetweenActivations: null,
        DesiredPatternDuration: null,
        TimeBetweenActivationsRandomness: null,
        ShootPastTargetAmount: null,
        DispersionTracePath: null,
        Chase: null,
        MaxNumTargets: 9,
        TimeBetweenWindups: 0.25,
        TimeBetweenLastWindupAndFirstActivation: 0.8,
        TimeBetweenShots: 0.15,
        WindDownFailedSeconds: 5.0);

    /// <summary>Verified <c>DA_Item_Salvage_HeavyDroneLaser_Part</c> metadata.</summary>
    public static VaporizerSalvagePartSpec SalvagePart { get; } = new(
        Path: "/Game/Pioneer/Items/Salvage/LaserRocketeerPart_01/DA_Item_Salvage_HeavyDroneLaser_Part.DA_Item_Salvage_HeavyDroneLaser_Part",
        Weight: 0.5,
        MaxStackCount: 3,
        ItemCategory: 14,
        Purpose: 12,
        DialogueObjectTag: "DialogueBucketParameter.Item.VaporizerRegulator",
        DropTags: ["Item.Drop.Category.Area.ARC", "Item.Drop.Tier.High", "Item.Drop.Enemy.LaserRocketeer"],
        Tags: ["Online.Release.1.22"],
        InventoryItemTypeTags: ["Inventory.ItemType.Misc"]);

    /// <summary>Verified sockets from <c>SK_HeavyDrone_Laser_01</c>.</summary>
    public static ImmutableArray<VaporizerSocketSpec> Sockets { get; } =
    [
        new("Muzzle", "WeaponBarrel", 21.593335266660628, -4.1296163623244275e-9, -3.849379624790501),
        new("Thruster_L_01_Socket", "ThrusterRoot_L_01", 60, 25, 0),
        new("Thruster_L_02_Socket", "ThrusterRoot_L_02", 50, -10, 0),
        new("Thruster_R_01_Socket", "ThrusterRoot_R_01", 60, -25, 0),
        new("Thruster_R_02_Socket", "ThrusterRoot_R_02", 50, 10, 0),
        new("ThrusterPart_L_01_Socket", "ThrusterPart_L_01", 0, 0, 0),
        new("ThrusterPart_L_02_Socket", "ThrusterPart_L_02", 0, 0, 0),
        new("ThrusterPart_L_03_Socket", "ThrusterPart_L_03", 0, 0, 0),
        new("ThrusterPart_L_04_Socket", "ThrusterPart_L_04", 0, 0, 0),
        new("ThrusterPart_R_01_Socket", "ThrusterPart_R_01", 0, 0, 0),
        new("ThrusterPart_R_02_Socket", "ThrusterPart_R_02", 0, 0, 0),
        new("ThrusterPart_R_03_Socket", "ThrusterPart_R_03", 0, 0, 0),
        new("ThrusterPart_R_04_Socket", "ThrusterPart_R_04", 0, 0, 0),
    ];

    /// <summary>
    /// Verified <c>DA_HeavyDroneLaser_AI</c> (<c>/Script/EmbarkAI.AITemplateDataAsset</c>) values decoded
    /// against <c>ArcRaiders_2.3.0_UE5.7.4_CL1438640.usmap</c>.
    /// Trailing <c>SmartObjectSettings</c> floats (<c>5.0</c>, <c>30.0</c>, <c>6000.0</c>) are omitted pending exact nested fragment decode.
    /// </summary>
    public static VaporizerAiTemplateSpec AiTemplate { get; } = new(
        NavigationCapability: "Flying",
        MinimumProximityRequiredDefault: 500.0,
        MinLookAheadDistance: 600.0,
        MaxLookAheadDistance: 1200.0,
        MinimumHeightAboveGround: 100.0,
        FocusingFunction: "/Script/Angelscript.AIFocusingDefault",
        TargetingFunction: "/Game/Pioneer/Core/AI/Shared/Targeting/BP_TargetingDefault.BP_TargetingDefault_C",
        AlertnessStateProgram: "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Behavior/ASM_HeavyDroneLaser.ASM_HeavyDroneLaser_C",
        PotentialThreatThresholds:
        [
            new VaporizerSensingThresholdSpec("Sight", 0.2),
            new VaporizerSensingThresholdSpec("Hearing", 0.05),
            new VaporizerSensingThresholdSpec("Network", 0.001),
            new VaporizerSensingThresholdSpec("Damage", 0.05),
        ],
        LocalNetworkMessageRange: 4000.0,
        LocalNetworkMessageBroadcastIntervalSeconds: 2.0,
        SmartObjectIdleGuardQuery: "ALL( SmartObject.Behavior.Guard, SmartObject.Dynamic.Recent )");
}
