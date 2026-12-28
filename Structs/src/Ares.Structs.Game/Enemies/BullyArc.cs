using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Bully is: a body on four high legs of two parts each, whose head turns on a neck and carries a grenade launcher
/// and a shotgun. No blackboard of one was seen: it has the <see cref="BombardierArc"/>'s components in the same order, so its slots are taken to be the same.
/// </summary>
public static class BullyArc
{
    /// <summary>The body, which holds the Bully's life.</summary>
    public const int FramePartId = 0;

    /// <summary>What the head turns on: it stays level while the body tilts. Clients are told nothing about it.</summary>
    public const int HeadPivotPartId = 19;

    /// <summary>The head, which is searched once the Bully is dead.</summary>
    public const int HeadPartId = 20;

    /// <summary>The capability id of its shotgun, which is on its head.</summary>
    public const byte ShotgunCapabilityId = 1;

    /// <summary>Capability id of its charge.</summary>
    public const byte ChargeCapabilityId = 0;

    /// <summary>Capability id with which it throws players off its back.</summary>
    public const byte ThrowOffCapabilityId = 7;

    /// <summary>How many animations it has (<see cref="ArcAnimations"/>).</summary>
    public const int AnimationCount = 7;

    /// <summary>The animation with which it gets ready when it is alerted. The next one is the same for when it starts to fight.</summary>
    public const int AlertedAnimation = 0;

    /// <summary>The animation with which it calms down after it was alert. The next one is the same for after a fight.</summary>
    public const int CalmedAnimation = 2;

    /// <summary>The animation that raises its launcher.</summary>
    public const int RaiseLauncherAnimation = 4;

    /// <summary>The animation that lowers its launcher.</summary>
    public const int LowerLauncherAnimation = 5;

    /// <summary>The animation that opens its head for the shotgun, and played backward closes it.</summary>
    public const int OpenHeadAnimation = 6;

    // Numbered as in the game's state machine. That they follow each other as those of other abilities do is assumed. It has
    // the same states for a shot that works and one that does not.
    private static readonly AbilityStates s_shotgunStates = new(
        WindUp: new CapabilityStatePath([1, 4]),
        Ready: new CapabilityStatePath([1, 14]),
        Active: new CapabilityStatePath([1, 2]),
        Success: new CapabilityStatePath([1, 20]),
        Failure: new CapabilityStatePath([1, 6]),
        Ending: new CapabilityStatePath([1, 11]),
        EndingFailed: new CapabilityStatePath([1, 11]),
        WindDown: new CapabilityStatePath([1, 3]),
        WindDownFailed: new CapabilityStatePath([1, 3]),
        Idle: new CapabilityStatePath([1, 26]));

    // Both parts of every leg.
    private static readonly int[] s_legParts = [32, 33, 39, 40, 46, 47, 53, 54];

    /// <summary>The Bully. It has no debris list (-1): its parts are in the slot of its legs.</summary>
    public static ArcClass Class { get; } = new(
        "bully",
        new ArchetypeClass("/Game/Pioneer/Enemies/Tarragon/C_Tarragon_01.C_Tarragon_01_C", "/Game/Pioneer/Enemies/Tarragon/C_Tarragon_01.Default__C_Tarragon_01_C"),
        "DA_EnemyType_Tarragon_01",
        BombardierArc.Class.Blackboard with
        {
            InitialState =
            [
                .. BombardierArc.Class.Blackboard.InitialState.SkipLast(1),
                new PendulumVariable(BastionArc.AnimationsSlot, 36, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
            ],
        },
        ArcAttributeSets.TwoPartSets,
        30000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [BullyLauncher.StateMachineClass] = BullyLauncher.States })
    {
        GroundAgent = GroundAgents.Medium,
        PartPosesSlot = BombardierArc.PartPosesSlot,
        HeadPartId = HeadPartId,
        TurretAimKind = 2,
        SearchedPart = ("Head", HeadPartId),
        OtherSearchedParts = [FramePartId, .. s_legParts],
        OtherSearchedKinds = new Dictionary<int, string>(s_legParts.Select(part => KeyValuePair.Create(part, "Legs"))) { [FramePartId] = Arcs.FramePartKind },
        Shotgun = new ArcAbility(ShotgunCapabilityId, s_shotgunStates),
        Ram = CometAbilities.Ram with { CapabilityId = ChargeCapabilityId },
        ThrowOff = new ArcThrowOff(ThrowOffCapabilityId, FramePartId),
        Animations = new ArcAnimationSet(BastionArc.AnimationsSlot, AnimationCount,
        [
            new ArcAlertnessAnimation(AlertedAnimation, ArcAiState.Alert, Restarts: true),
            new ArcAlertnessAnimation(AlertedAnimation + 1, ArcAiState.Combat, Restarts: true),
            new ArcAlertnessAnimation(CalmedAnimation, ArcAiState.Idle, ArcAiState.Alert, Restarts: true),
            new ArcAlertnessAnimation(CalmedAnimation + 1, ArcAiState.Idle, ArcAiState.Combat, Restarts: true),
        ])
        {
            OnWeapon =
            [
                new ArcWeaponAnimation(RaiseLauncherAnimation, BullyLauncher.CapabilityId, ArcWeaponStage.WindingUp) { Restarts = true, Timed = true },
                new ArcWeaponAnimation(LowerLauncherAnimation, BullyLauncher.CapabilityId, ArcWeaponStage.CoolingDown) { Restarts = true, Timed = true },
                new ArcWeaponAnimation(OpenHeadAnimation, ShotgunCapabilityId, ArcWeaponStage.WindingUp) { BackOnceFired = true, Restarts = true, Timed = true },
            ],
        },

        // The weak point of each leg takes the lower half of the leg along.
        ChainedParts = new Dictionary<int, IReadOnlyList<int>> { [38] = [33], [45] = [40], [52] = [47], [59] = [54] },
    };
}

/// <summary>The Bully's grenade launcher, which lobs a shell that bursts into small grenades in the air.</summary>
public static class BullyLauncher
{
    /// <summary>The launcher's capability id. Its next one is the same launcher once more, for the Bully's main target.</summary>
    public const byte CapabilityId = 2;

    /// <summary>The part with the launcher, which the head carries.</summary>
    public const int PartId = 29;

    /// <summary>Class path of its state machine.</summary>
    public const string StateMachineClass = "/Game/Pioneer/Enemies/Tarragon/Capabilities/GrenadeLauncher/CSM_Tarragon_GrenadeLauncher.CSM_Tarragon_GrenadeLauncher_C";

    /// <summary>The states it fires with. Its state machine holds the same turret as the <see cref="SkulkerGun"/>'s, whose states follow each other like this.</summary>
    public static TurretStates States { get; } = new(
        Windup: new CapabilityStatePath([0, 16]),
        Ready: new CapabilityStatePath([0, 25]),
        Shot: new CapabilityStatePath([0, 17]),
        Wait: new CapabilityStatePath([0, 12]),
        PatternEnd: new CapabilityStatePath([0, 15]),
        Cooldown: new CapabilityStatePath([0, 29]),
        Idle: new CapabilityStatePath([0, 19]),
        Interrupted: new CapabilityStatePath([0, 29]));
}

/// <summary>
/// Extracted runtime constants for the Bully (<c>C_Tarragon_01</c>) enrage trigger, fire patches, proximity burn, and
/// self-destruct capability. Fields absent or undecoded from the cooked packages are intentionally omitted rather than guessed.
/// </summary>
public static class BullyEnrage
{
    /// <summary>Part id whose destruction enrages the Bully (<c>Part.Decorator.ID.Head</c>).</summary>
    public const int EnragePartId = BullyArc.HeadPartId;

    /// <summary><c>EAIEmotionalState::Enraged</c> value written by <c>EmotionalStateOnDamageEventDefinitions[0]</c>.</summary>
    public const int EnragedEmotionalState = 1;

    /// <summary>Capability id of <c>GA_Tarragon_FirePatches</c>.</summary>
    public const byte FirePatchesCapabilityId = 4;

    /// <summary>Class default archetype of <c>BP_WItem_Tarragon_IncendiarySpread</c>.</summary>
    public const string FirePatchArchetype =
        "/Game/Pioneer/Enemies/Tarragon/Capabilities/FirePatches/BP_WItem_Tarragon_IncendiarySpread.Default__BP_WItem_Tarragon_IncendiarySpread_C";

    /// <summary>Muzzle socket name on <c>GA_Tarragon_FirePatches</c>.</summary>
    public const string FirePatchMuzzleSocket = "FirePatchMuzzle";

    /// <summary>Spawn location outward offset from the muzzle socket, in centimetres.</summary>
    public const double FirePatchSpawnLocationOutOffset = 30;

    /// <summary>Maximum flames in a Bully fire patch (<c>MaxParticles</c>).</summary>
    public const int FirePatchMaxFlames = 8;

    /// <summary>Lifetime of a Bully fire patch, in seconds (<c>Lifetime</c>).</summary>
    public const double FirePatchSeconds = 6;

    /// <summary>Interval between burn applications, in seconds (<c>ApplyGameplayEffectTickRate</c>).</summary>
    public const double FirePatchBurnInterval = 0.5;

    /// <summary>Minimum spread spawn speed, in cm/s (<c>SpreadSpawnSpeed.Min</c>).</summary>
    public const double FirePatchMinThrowSpeed = 400;

    /// <summary>Maximum muzzle speed, in cm/s (<c>MaxMuzzleSpeed</c>).</summary>
    public const double FirePatchMaxThrowSpeed = 2000;

    /// <summary>Minimum dispersion angle, in degrees (<c>MinDispersionAngleDeg</c>).</summary>
    public const double FirePatchMinPitchDegrees = 75;

    /// <summary>Maximum dispersion angle, in degrees (<c>MaxDispersionAngleDeg</c>).</summary>
    public const double FirePatchMaxPitchDegrees = 85;

    /// <summary>State machine wind-down time for fire patches, in seconds.</summary>
    public const double FirePatchWindDownSeconds = 0.5;

    /// <summary>Proximity burn radius during stampede ram, in centimetres (<c>ProximityEffectsRadius</c>).</summary>
    public const double ProximityBurnRadius = 500;

    /// <summary>Damage per tick of <c>GE_Tarragon_Stampede_Burning</c> (<c>Type = 2</c>).</summary>
    public const double ProximityBurnDamage = 1.125;

    /// <summary>Capability id of <c>GA_Tarragon_SelfDestruct_C</c>.</summary>
    public const byte SelfDestructCapabilityId = 6;

    /// <summary>Class path of the self-destruct state machine.</summary>
    public const string SelfDestructStateMachineClass =
        "/Game/Pioneer/Enemies/Tarragon/Capabilities/SelfDestruct/CSM_Tarragon_SelfDestruct.CSM_Tarragon_SelfDestruct_C";

    /// <summary>Wind-up warning duration before self-destruct triggers, in seconds (<c>WindUpSeconds</c>).</summary>
    public const double SelfDestructWindUpSeconds = 3;

    /// <summary>Wind-down duration of the self-destruct state machine, in seconds (<c>WindDownSeconds</c>).</summary>
    public const double SelfDestructWindDownSeconds = 2;

    /// <summary>Number of activations in the self-destruct activation pattern.</summary>
    public const int SelfDestructActivationCount = 3;

    /// <summary>Time between self-destruct activations, in seconds.</summary>
    public const double SelfDestructTimeBetweenActivations = 1;

    /// <summary>Timer duration after activation before the explosion, in seconds (<c>TimerSeconds</c>).</summary>
    public const double SelfDestructTimerSeconds = 0;

    /// <summary>Ready delay before activation, in seconds (<c>ReadySeconds</c>).</summary>
    public const double SelfDestructReadySeconds = 0;

    /// <summary>Height above the Bully's origin where the explosion originates, in centimetres (<c>RaisedBy</c>).</summary>
    public const double SelfDestructRaisedBy = 150;

    /// <summary>Explosion radius, in centimetres (<c>Area.Radius</c>).</summary>
    public const double SelfDestructRadius = 2500;

    /// <summary>Explosion base damage (<c>GE_Shared_Shockwave_Damage_C.Amount</c>).</summary>
    public const double SelfDestructDamage = 85;

    /// <summary>Whether line-of-sight occlusion applies to the self-destruct blast (<c>Area.Occluded</c>).</summary>
    public const bool SelfDestructOccluded = true;

    /// <summary>Damage type id of <c>GE_Shared_Shockwave_Damage_C</c>.</summary>
    public const int SelfDestructDamageType = 0;

    /// <summary>Push strength step of the self-destruct blast (<c>Push.Steps[0].Strength</c>).</summary>
    public const int SelfDestructPushStrength = 4;

    /// <summary>Shockwave force magnitude (<c>GA_Tarragon_SelfDestruct.Parameters.ShockwaveForce</c>).</summary>
    public const double SelfDestructShockwaveForce = 990000;

    /// <summary>Character launch force (<c>GA_Tarragon_SelfDestruct.Parameters.LaunchCharactersForce</c>).</summary>
    public const double SelfDestructLaunchCharactersForce = 5;

    /// <summary>Uniform character launch direction multiplier (<c>GA_Tarragon_SelfDestruct.Parameters.DirectionMultiplier</c>).</summary>
    public const double SelfDestructDirectionMultiplier = 5;
}
