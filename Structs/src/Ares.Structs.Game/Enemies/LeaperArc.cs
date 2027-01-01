using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>What the Leaper is: a heavy body on four legs of two parts each, which walks and jumps at its target.</summary>
public static class LeaperArc
{
    /// <summary>The body, which holds the Leaper's life.</summary>
    public const int FramePartId = 0;

    /// <summary>The core, which is searched once the Leaper is dead.</summary>
    public const int CorePartId = 1;

    /// <summary>Kind of the core in the name of its search interaction (<see cref="Arcs.PartInteractionName"/>), the giants' too.</summary>
    public const string CorePartKind = "Scavengeable Part - CORE";

    /// <summary>Slot of its legs (<see cref="ArcPartPoses"/>).</summary>
    public const int PartPosesSlot = 2;

    /// <summary>Slot of its transform, whose descriptor (<see cref="TransformDescriptorId"/>) starts with the fields of <see cref="ArcTransform"/>.</summary>
    public const int TransformSlot = 6;

    /// <summary>Descriptor of its transform variable.</summary>
    public const int TransformDescriptorId = 21;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>), by the indexes below.</summary>
    public const int AnimationsSlot = 8;

    /// <summary>The animation of an alarmed Leaper: whenever it becomes alert or loses sight of its target.</summary>
    public const int AlertedAnimation = 0;

    /// <summary>The animation of a Leaper that calms down.</summary>
    public const int CalmedAnimation = 1;

    /// <summary>How many animations its class has.</summary>
    public const int AnimationCount = 2;

    /// <summary>The states of its shockwaves, which other ARCs' shockwaves have too.</summary>
    internal static AbilityStates ShockwaveStates { get; } = new(
        WindUp: new CapabilityStatePath([2, 21]),
        Ready: new CapabilityStatePath([2, 23]),
        Active: new CapabilityStatePath([2, 30]),
        Success: new CapabilityStatePath([2, 27]),
        Failure: new CapabilityStatePath([2, 22]),
        Ending: new CapabilityStatePath([2, 11]),
        EndingFailed: new CapabilityStatePath([2, 6]),
        WindDown: new CapabilityStatePath([2, 19]),
        WindDownFailed: new CapabilityStatePath([2, 1]),
        Idle: new CapabilityStatePath([2, 34]));

    // The lower halves of its legs, each searched on its own: front left, rear left, front right and rear right.
    private static readonly int[] s_lowerLegParts = [23, 34, 45, 56];

    // Both jumps share their state machine's graph.
    private static readonly AbilityStates s_jumpStates = new(
        WindUp: new CapabilityStatePath([36, 18]),
        Ready: new CapabilityStatePath([36, 25]),
        Active: new CapabilityStatePath([36, 19]),
        Success: new CapabilityStatePath([36, 33]),
        Failure: new CapabilityStatePath([36, 24]),
        Ending: new CapabilityStatePath([36, 21]),
        EndingFailed: new CapabilityStatePath([36, 2]),
        WindDown: new CapabilityStatePath([36, 12]),
        WindDownFailed: new CapabilityStatePath([36, 28]),
        Idle: new CapabilityStatePath([36, 27]));

    /// <summary>
    /// The Leaper. It has no debris list (-1): its parts are in <see cref="PartPosesSlot"/>. Nor has it a
    /// <see cref="ArcBlackboard.CombatRecordSlot"/> (-1): the variable other ARCs keep it in holds its two animations.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "leaper",
        new ArchetypeClass("/Game/Pioneer/Enemies/Bullcrab/C_BullCrab_01.C_BullCrab_01_C", "/Game/Pioneer/Enemies/Bullcrab/C_BullCrab_01.Default__C_BullCrab_01_C"),
        "DA_EnemyType_BullCrab",
        new ArcBlackboard(14, 20, TransformSlot, 4, -1, 0, -1, 1, 0,
        [
            new PendulumVariable(0, 0, 26, ArcDamageTable.VeryLargeDescriptorId, []),
            new PendulumVariable(1, 26, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(PartPosesSlot, 31, 11, ArcPartPoses.DescriptorId, []),
            new PendulumVariable(3, 42, 1, 32, []),
            new PendulumVariable(4, 43, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 44, 1, 25, []),
            new PendulumVariable(TransformSlot, 45, 1, TransformDescriptorId, []),
            new PendulumVariable(7, 46, 1, 33, []),
            new PendulumVariable(AnimationsSlot, 47, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
        ]),
        ArcAttributeSets.TwoPartSets,
        60000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        GroundAgent = GroundAgents.Medium,
        PartPosesSlot = PartPosesSlot,
        SearchedPart = (CorePartKind, CorePartId),
        OtherSearchedParts = s_lowerLegParts,
        OtherSearchedKinds = s_lowerLegParts.ToDictionary(part => part, _ => "Scavenge+Leg"),
        Jumps = [new ArcAbility(0, s_jumpStates), new ArcAbility(4, s_jumpStates)],
        Shockwaves = [new ArcAbility(1, ShockwaveStates), new ArcAbility(2, ShockwaveStates)],
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount,
        [
            new ArcAlertnessAnimation(AlertedAnimation, ArcAiState.Alert, Restarts: true),
            new ArcAlertnessAnimation(CalmedAnimation, ArcAiState.Idle, ArcAiState.Alert, Restarts: true),
        ]),
    };
}
