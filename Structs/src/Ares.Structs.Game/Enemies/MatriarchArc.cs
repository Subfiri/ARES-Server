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
