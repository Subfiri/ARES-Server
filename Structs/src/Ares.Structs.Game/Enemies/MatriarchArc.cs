using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>What the Matriarch is: a giant with the Queen's body, legs and blackboard and a heavier armoured head.</summary>
public static class MatriarchArc
{
    /// <summary>The body, which holds the Matriarch's life.</summary>
    public const int FramePartId = 0;

    /// <summary>The head, which sits on the body.</summary>
    public const int HeadPartId = 1;

    /// <summary>The core, which is searched once the Matriarch is dead.</summary>
    public const int CorePartId = 2;

    /// <summary>The capability id of its stomp.</summary>
    public const byte StompCapabilityId = 0;

    /// <summary>The capability id of its shield; the one of the same shield that stays up for longer is 12.</summary>
    public const byte ShieldCapabilityId = 6;

    /// <summary>Capability id of the call that brings its strongest ARCs.</summary>
    public const byte IntimidatingCallCapabilityId = 7;

    /// <summary>Capability id of the call that brings ARCs for a close fight.</summary>
    public const byte CloseRangeCallCapabilityId = 8;

    /// <summary>Capability id of the call that brings fast ARCs. The one before it is of a call the Matriarch never chooses.</summary>
    public const byte MobilityCallCapabilityId = 10;

    // The state machine of its shield and of each of its calls.
    private static readonly AbilityStates s_abilityStates = new(
        WindUp: new CapabilityStatePath([10, 32]),
        Ready: new CapabilityStatePath([10, 26]),
        Active: new CapabilityStatePath([10, 2]),
        Success: new CapabilityStatePath([10, 36]),
        Failure: new CapabilityStatePath([10, 4]),
        Ending: new CapabilityStatePath([10, 15]),
        EndingFailed: new CapabilityStatePath([10, 9]),
        WindDown: new CapabilityStatePath([10, 8]),
        WindDownFailed: new CapabilityStatePath([10, 1]),
        Idle: new CapabilityStatePath([10, 20]));

    // Of each leg the upper and the lower half and the armor on both.
    private static readonly int[] s_legParts = [30, 33, 38, 40, 41, 44, 49, 51, 52, 55, 60, 62, 63, 66, 71, 73, 74, 77, 82, 84, 85, 88, 93, 95];

    /// <summary>The Matriarch.</summary>
    public static ArcClass Class { get; } = new(
        "matriarch",
        new ArchetypeClass("/Game/Pioneer/Enemies/MintType/Spearmint/C_Spearmint.C_Spearmint_C", "/Game/Pioneer/Enemies/MintType/Spearmint/C_Spearmint.Default__C_Spearmint_C"),
        "DA_EnemyType_Spearmint",
        QueenArc.Blackboard,
        ArcAttributeSets.ThreePartSets,
        100000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [MatriarchMissiles.StateMachineClass] = MatriarchMissiles.States })
    {
        GroundAgent = GroundAgents.Giant,
        PartPosesSlot = QueenArc.PartPosesSlot,
        Feet = new ArcFeetSlots(QueenArc.FeetSlot, QueenArc.StepCycleSlot, [66, 33, 44, 77, 88, 55]),
        HeadPartId = HeadPartId,
        SearchedPart = (LeaperArc.CorePartKind, CorePartId),
        Stomp = new ArcAbility(StompCapabilityId, LeaperArc.ShockwaveStates),
        Shield = new ArcAbility(ShieldCapabilityId, s_abilityStates),
        // As the Queen, which is a guess.
        OneAttackAtATime = true,
        Backup = (
        [
            ("mobility", new ArcAbility(MobilityCallCapabilityId, s_abilityStates)),
            ("closeRange", new ArcAbility(CloseRangeCallCapabilityId, s_abilityStates)),
            ("intimidating", new ArcAbility(IntimidatingCallCapabilityId, s_abilityStates)),
        ], FramePartId),
        OtherSearchedParts = s_legParts,
        OtherSearchedKinds = QueenArc.LegPartKinds(s_legParts, "Scavenge Part - LEG"),

        // The weak point of each leg takes the lower half of the leg along.
        ChainedParts = new Dictionary<int, IReadOnlyList<int>> { [39] = [33], [50] = [44], [61] = [55], [72] = [66], [83] = [77], [94] = [88] },

        // The cover of its core is open while its shield is up or it is stunned.
        Animations = new ArcAnimationSet(QueenArc.AnimationsSlot, QueenArc.AnimationCount, []) { CoreCover = new ArcCoreCover(3, WhileStunned: true, WhileShielded: true), Stagger = QueenArc.StaggerAnimation },
    };
}

/// <summary>The homing missiles the Matriarch fires from its head: their capability and their state machine.</summary>
public static class MatriarchMissiles
{
    /// <summary>
    /// The missiles' capability id. The Matriarch lists a shockwave of the map before it, as the Queen does, but has no part for
    /// that one, so it takes no id.
    /// </summary>
    public const byte CapabilityId = 5;

    /// <summary>Class path of their state machine.</summary>
    public const string StateMachineClass =
        "/Game/Pioneer/Enemies/MintType/Spearmint/Capabilities/HomingMissile/CSM_Spearmint_HomingMissiles.CSM_Spearmint_HomingMissiles_C";

    /// <summary>
    /// The states of their state machine, which has the same salvo twice: for few targets, and for many. After each missile it
    /// goes back from the state of one that worked to fire the next.
    /// </summary>
    public static TurretStates States { get; } = Salvo(73, windup: 57, ready: 62, active: 60, success: 65, ending: 19, windDown: 69, end: 64, windDownFailed: 67) with
    {
        Crowded = Salvo(54, windup: 45, ready: 58, active: 56, success: 21, ending: 2, windDown: 44, end: 63, windDownFailed: 43),
    };

    private static TurretStates Salvo(byte salvo, byte windup, byte ready, byte active, byte success, byte ending, byte windDown, byte end, byte windDownFailed) => new(
        Windup: new CapabilityStatePath([salvo, windup]),
        Ready: new CapabilityStatePath([salvo, ready]),
        Shot: new CapabilityStatePath([salvo, active]),
        Wait: new CapabilityStatePath([salvo, success]),
        PatternEnd: new CapabilityStatePath([salvo, ending]),
        Cooldown: new CapabilityStatePath([salvo, windDown]),
        Idle: new CapabilityStatePath([salvo, end]),
        Interrupted: new CapabilityStatePath([salvo, windDownFailed]));
}

/// <summary>A target-count-gated salvo profile extracted from a Matriarch state machine.</summary>
public sealed record MatriarchSalvoProfile(
    int? MaxTargets,
    int? MinTargets,
    float WindUpTime,
    float WindDownTime,
    float WindDownFailedTime,
    int ActivationPattern,
    int NumberOfActivations,
    float TimeBetweenActivations,
    IReadOnlyList<int> ActivationPatternTimings);

/// <summary>A linear keyframe point extracted from a Matriarch DataAsset float curve.</summary>
public sealed record MatriarchCurveKey(float Time, float Value, string Interpolation);

/// <summary>The Matriarch's gas grenade attack extracted from <c>CSM_Spearmint_GasGrenade</c>, <c>GA_Spearmint_GasGrenade</c>, and <c>BP_Spearmint_WItem_GasGrenade</c>.</summary>
public static class MatriarchGasGrenade
{
    /// <summary>Class path of the gas grenade state machine.</summary>
    public const string StateMachineClass =
        "/Game/Pioneer/Enemies/MintType/Spearmint/GasGrenade/CSM_Spearmint_GasGrenade.CSM_Spearmint_GasGrenade_C";

    /// <summary>Asset path of the gas grenade gameplay ability.</summary>
    public const string AbilityAssetPath =
        "/Game/Pioneer/Enemies/MintType/Spearmint/GasGrenade/GA_Spearmint_GasGrenade";

    /// <summary>Asset path of the gas grenade world item Blueprint.</summary>
    public const string WorldItemAssetPath =
        "/Game/Pioneer/Enemies/MintType/Spearmint/GasGrenade/BP_Spearmint_WItem_GasGrenade";

    /// <summary>Asset path of the stamina DoT grenade spawned when the world item explodes.</summary>
    public const string SpawnedThrowableAssetPath =
        "/Game/Pioneer/Items/Throwable/Shared/BP_WItem_Spread_Throwable_StaminaDoTGrenade";

    /// <summary>Asset path of the stamina DoT gameplay effect referenced by the ability.</summary>
    public const string StatusEffectAssetPath =
        "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_StaminaDotGrenade";

    /// <summary>Asset path of the explosion data asset imported by the gas grenade world item.</summary>
    public const string ExplosionDataAssetPath =
        "/Game/Pioneer/Effects/DataAssets/Explosions/Grenades/DA_StaminaDoTGrenade";

    /// <summary>Asset path of the shared grenade damage gameplay effect imported by the gas grenade world item.</summary>
    public const string SharedDamageEffectAssetPath =
        "/Game/Pioneer/Enemies/Shared/Capabilities/Grenade/GE_Shared_GrenadeDamage";

    /// <summary>Asset path of the prepare sound from <c>DA_Spearmint_GasGrenade_Prepare</c>.</summary>
    public const string PrepareSoundPath =
        "/Game/Pioneer/Audio/Drones/Peppermint/Peppermint_GrenadeLauncher_Prepare.Peppermint_GrenadeLauncher_Prepare";

    /// <summary>Projectile collision radius in Unreal units.</summary>
    public const float ProjectileRadius = 50f;

    /// <summary>Low-arc trajectory bias from <c>GA_Spearmint_GasGrenade</c>.</summary>
    public const float LowArcBias = 50f;

    /// <summary>Arc start offset in Unreal units.</summary>
    public const float ArcStartOffset = 10f;

    /// <summary>Minimum launch base angle indoors in degrees.</summary>
    public const float MinimumBaseAngleIndoors = 60f;

    /// <summary>Maximum projectile speed in Unreal units per second.</summary>
    public const float MaxSpeed = 30000f;

    /// <summary>Muzzle launch speed in Unreal units per second.</summary>
    public const float MuzzleSpeed = 3000f;

    /// <summary>Gravity scale applied to the projectile.</summary>
    public const float ProjectileGravityScale = 2f;

    /// <summary>Whether the projectile spawns with collision disabled.</summary>
    public const bool StartWithNoCollision = true;

    /// <summary>Whether the launcher predicts target movement.</summary>
    public const bool PredictTargetMovement = true;

    /// <summary>Prediction weight applied to target velocity.</summary>
    public const float PredictionWeight = 5f;

    /// <summary>Whether the ability performs a utility line trace.</summary>
    public const bool UtilityLineTrace = false;

    /// <summary>Downward target projection offset in Unreal units.</summary>
    public const float ProjectTargetDownAmount = 100f;

    /// <summary>Outward spawn location offset in Unreal units.</summary>
    public const float SpawnLocationOutOffset = -50f;

    /// <summary>Arming delay in seconds before <c>OnExplode</c> fires and destroys the world item.</summary>
    public const float OnArmedDelaySeconds = 1f;

    /// <summary>World item maximum health.</summary>
    public const float WorldItemMaxHealth = 1f;

    /// <summary>Whether the gas grenade world item accepts friendly fire.</summary>
    public const bool WorldItemFriendlyFire = true;

    /// <summary>Head dispenser muzzle socket overrides.</summary>
    public static IReadOnlyList<string> MuzzleSocketOverrides { get; } =
    [
        "Head_Dispenser_1",
        "Head_Dispenser_2",
        "Head_Dispenser_3",
        "Head_Dispenser_4",
    ];

    /// <summary>Rain 1 salvo profile (up to 3 targets).</summary>
    public static MatriarchSalvoProfile Rain1 { get; } = new(
        MaxTargets: 3,
        MinTargets: null,
        WindUpTime: 2f,
        WindDownTime: 3f,
        WindDownFailedTime: 3f,
        ActivationPattern: 1,
        NumberOfActivations: 3,
        TimeBetweenActivations: 0.5f,
        ActivationPatternTimings: [0, 1]);

    /// <summary>Rain 2 salvo profile (4 or more targets).</summary>
    public static MatriarchSalvoProfile Rain2 { get; } = new(
        MaxTargets: null,
        MinTargets: 4,
        WindUpTime: 2f,
        WindDownTime: 3f,
        WindDownFailedTime: 3f,
        ActivationPattern: 1,
        NumberOfActivations: 6,
        TimeBetweenActivations: 0.5f,
        ActivationPatternTimings: [0, 1, 1]);
}

/// <summary>The Matriarch's flashbang attack extracted from <c>CSM_Spearmint_Flashbang</c>, <c>GA_Spearmint_Flashbang</c>, <c>DA_Spearmint_FlashbangProperties</c>, and <c>DA_Spearmint_Flashbang_Detonate</c>.</summary>
public static class MatriarchFlashbang
{
    /// <summary>Class path of the flashbang state machine.</summary>
    public const string StateMachineClass =
        "/Game/Pioneer/Enemies/MintType/Spearmint/Capabilities/Flashbang/CSM_Spearmint_Flashbang.CSM_Spearmint_Flashbang_C";

    /// <summary>Asset path of the flashbang gameplay ability.</summary>
    public const string AbilityAssetPath =
        "/Game/Pioneer/Enemies/MintType/Spearmint/Capabilities/Flashbang/GA_Spearmint_Flashbang";

    /// <summary>Asset path of the flashbang properties DataAsset.</summary>
    public const string PropertiesAssetPath =
        "/Game/Pioneer/Enemies/MintType/Spearmint/Capabilities/Flashbang/DA_Spearmint_FlashbangProperties";

    /// <summary>Asset path of the flashbang detonation Niagara system.</summary>
    public const string DetonateNiagaraPath =
        "/Game/Pioneer/Effects/Systems/Lensflare/NS_Flashactive_Drone.NS_Flashactive_Drone";

    /// <summary>Asset path of the flashbang detonation sound.</summary>
    public const string DetonateSoundPath =
        "/Game/Pioneer/Audio/Explosions/Explosion_Flashbang.Explosion_Flashbang";

    /// <summary>Projectile collision radius in Unreal units.</summary>
    public const float ProjectileRadius = 50f;

    /// <summary>Low-arc trajectory bias from <c>GA_Spearmint_Flashbang</c>.</summary>
    public const float LowArcBias = 100f;

    /// <summary>Maximum launch angle in degrees.</summary>
    public const float MaxAngle = 60f;

    /// <summary>Arc start offset in Unreal units.</summary>
    public const float ArcStartOffset = 10f;

    /// <summary>Minimum launch base angle in degrees.</summary>
    public const float MinimumBaseAngle = 20f;

    /// <summary>Minimum launch base angle indoors in degrees.</summary>
    public const float MinimumBaseAngleIndoors = 20f;

    /// <summary>Maximum projectile speed in Unreal units per second.</summary>
    public const float MaxSpeed = 30000f;

    /// <summary>Muzzle launch speed in Unreal units per second.</summary>
    public const float MuzzleSpeed = 3000f;

    /// <summary>Whether physics is simulated to compute launch velocity.</summary>
    public const bool SimulatePhysicsForVelocity = true;

    /// <summary>Whether the launcher predicts target movement.</summary>
    public const bool PredictTargetMovement = true;

    /// <summary>Prediction weight applied to target velocity.</summary>
    public const float PredictionWeight = 5f;

    /// <summary>Whether the ability performs a utility line trace.</summary>
    public const bool UtilityLineTrace = false;

    /// <summary>Downward target projection offset in Unreal units.</summary>
    public const float ProjectTargetDownAmount = 100f;

    /// <summary>Outward spawn location offset in Unreal units.</summary>
    public const float SpawnLocationOutOffset = 50f;

    /// <summary>Maximum flashblind duration in seconds.</summary>
    public const float MaxFlashDurationSeconds = 4f;

    /// <summary>Whether the flashbang applies knockback.</summary>
    public const bool ApplyKnockback = true;

    /// <summary>Camera shake inner radius from <c>DA_Spearmint_Flashbang_Detonate</c>.</summary>
    public const float CameraShakeInnerRadius = 300f;

    /// <summary>Audio fade-out time in seconds from <c>DA_Spearmint_Flashbang_Detonate</c>.</summary>
    public const float AudioFadeOutTimeSeconds = 3f;

    /// <summary>Decal radius extents (X, Y, Z) from <c>DA_Spearmint_Flashbang_Detonate</c>.</summary>
    public const float DecalRadiusX = 16f;

    /// <summary>Decal radius Y extent from <c>DA_Spearmint_Flashbang_Detonate</c>.</summary>
    public const float DecalRadiusY = 256f;

    /// <summary>Decal radius Z extent from <c>DA_Spearmint_Flashbang_Detonate</c>.</summary>
    public const float DecalRadiusZ = 256f;

    /// <summary>Head dispenser muzzle socket overrides.</summary>
    public static IReadOnlyList<string> MuzzleSocketOverrides { get; } =
    [
        "Head_Dispenser_1",
        "Head_Dispenser_2",
        "Head_Dispenser_3",
        "Head_Dispenser_4",
    ];

    /// <summary>Rain 1 salvo profile (up to 3 targets).</summary>
    public static MatriarchSalvoProfile Rain1 { get; } = new(
        MaxTargets: 3,
        MinTargets: null,
        WindUpTime: 2f,
        WindDownTime: 3f,
        WindDownFailedTime: 3f,
        ActivationPattern: 1,
        NumberOfActivations: 3,
        TimeBetweenActivations: 1f,
        ActivationPatternTimings: [0, 1]);

    /// <summary>Rain 2 salvo profile (4 or more targets).</summary>
    public static MatriarchSalvoProfile Rain2 { get; } = new(
        MaxTargets: null,
        MinTargets: 4,
        WindUpTime: 2f,
        WindDownTime: 3f,
        WindDownFailedTime: 3f,
        ActivationPattern: 1,
        NumberOfActivations: 6,
        TimeBetweenActivations: 1f,
        ActivationPatternTimings: [0, 1, 1]);

    /// <summary>Normalized distance falloff curve shared by intensity and duration.</summary>
    public static IReadOnlyList<MatriarchCurveKey> DistanceFalloffCurve { get; } =
    [
        new(0f, 1f, "Linear"),
        new(0.4f, 1f, "Linear"),
        new(0.6f, 0.75f, "Linear"),
        new(1f, 0f, "Linear"),
    ];

    /// <summary>View-angle dot-product falloff curve shared by intensity and duration.</summary>
    public static IReadOnlyList<MatriarchCurveKey> ViewAngleFalloffCurve { get; } =
    [
        new(-1f, 0.5f, "Linear"),
        new(0f, 0.85f, "Linear"),
        new(0.5f, 1f, "Linear"),
    ];
}

/// <summary>The Matriarch's smoke grenade attack extracted from <c>CSM_Spearmint_Smoke</c> and <c>DA_Spearmint_SmokeGrenade</c>. Undecoded <c>GA_Spearmint_Smoke</c> fields remain <see langword="null"/>.</summary>
public static class MatriarchSmoke
{
    /// <summary>Class path of the smoke grenade state machine.</summary>
    public const string StateMachineClass =
        "/Game/Pioneer/Enemies/MintType/Spearmint/Capabilities/SmokeGrenade/CSM_Spearmint_Smoke.CSM_Spearmint_Smoke_C";

    /// <summary>Asset path of the smoke grenade gameplay ability (CDO overrides undecoded).</summary>
    public const string AbilityAssetPath =
        "/Game/Pioneer/Enemies/MintType/Spearmint/Capabilities/SmokeGrenade/GA_Spearmint_Smoke";

    /// <summary>Asset path of the smoke detonation Niagara system.</summary>
    public const string DetonateNiagaraPath =
        "/Game/Pioneer/Effects/Systems/Items/Smoke/NS_Spearmint_SmokeGrenade.NS_Spearmint_SmokeGrenade";

    /// <summary>Asset path of the smoke detonation sound.</summary>
    public const string DetonateSoundPath =
        "/Game/Pioneer/Audio/Gadgets/Grenades/SmokeGrenade/SmokeGrenade_Explosion.SmokeGrenade_Explosion";

    /// <summary>Wind-up time in seconds from <c>CSM_Spearmint_Smoke</c>.</summary>
    public const float WindUpTimeSeconds = 3f;

    /// <summary>Wind-down cooldown time in seconds from <c>CSM_Spearmint_Smoke</c>.</summary>
    public const float WindDownTimeSeconds = 30f;

    /// <summary>Whether cancelling the smoke state enters cooldown.</summary>
    public const bool EnterCoolingDownOnCancel = true;

    /// <summary>Audio fade-out time in seconds from <c>DA_Spearmint_SmokeGrenade</c>.</summary>
    public const float AudioFadeOutTimeSeconds = 3f;

    /// <summary>Undecoded smoke projectile radius (<c>GA_Spearmint_Smoke</c> returned no CDO overrides).</summary>
    public static float? ProjectileRadius => null;

    /// <summary>Undecoded smoke muzzle speed (<c>GA_Spearmint_Smoke</c> returned no CDO overrides).</summary>
    public static float? MuzzleSpeed => null;

    /// <summary>Undecoded smoke cloud radius (<c>GA_Spearmint_Smoke</c> returned no CDO overrides).</summary>
    public static float? CloudRadius => null;

    /// <summary>Undecoded smoke cloud duration (<c>GA_Spearmint_Smoke</c> returned no CDO overrides).</summary>
    public static float? CloudDurationSeconds => null;
}
