using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Queen is: a giant on six legs with armour around its core and a head that turns on its body. Unlike the smaller
/// walking ARCs it tells clients where its feet are (<see cref="ArcFeet"/>), and they work out its legs themselves.
/// </summary>
public static class QueenArc
{
    /// <summary>The body, which holds the Queen's life.</summary>
    public const int FramePartId = 0;

    /// <summary>The head, which sits on the body.</summary>
    public const int HeadPartId = 1;

    /// <summary>The core, which is searched once the Queen is dead.</summary>
    public const int CorePartId = 2;

    /// <summary>The capability id of its stomp.</summary>
    public const byte StompCapabilityId = 1;

    /// <summary>
    /// The capability id of the shockwave it lets out at who is close. It has the same one a second time, which belongs to
    /// certain places of the map.
    /// </summary>
    public const byte ShockwaveCapabilityId = 2;

    /// <summary>Slot of its head (<see cref="ArcPartPoses"/>).</summary>
    public const int PartPosesSlot = 2;

    /// <summary>Slot of its feet (<see cref="ArcFeet"/>).</summary>
    public const int FeetSlot = 6;

    /// <summary>Slot of its transform, whose descriptor (<see cref="TransformDescriptorId"/>) starts with the fields of <see cref="ArcTransform"/>.</summary>
    public const int TransformSlot = 7;

    /// <summary>Descriptor of its transform variable.</summary>
    public const int TransformDescriptorId = 110;

    /// <summary>Slot of its steps (<see cref="ArcStepCycle"/>).</summary>
    public const int StepCycleSlot = 8;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>).</summary>
    public const int AnimationsSlot = 9;

    /// <summary>How many animations it has: the cover of its core, looking about, raising and lowering its launcher, and staggering.</summary>
    public const int AnimationCount = 5;

    /// <summary>The animation that plays while it staggers.</summary>
    public const int StaggerAnimation = 4;

    // Of each leg the upper and the lower half and the armor on both.
    private static readonly int[] s_legParts = [21, 24, 29, 31, 32, 35, 40, 42, 43, 46, 51, 53, 54, 57, 62, 64, 65, 68, 73, 75, 76, 79, 84, 86];

    /// <summary>The kinds of a giant's searched leg parts by part id.</summary>
    /// <param name="parts">The parts, leg by leg: its two halves, then the armor on them.</param>
    /// <param name="leg">The kind of a half.</param>
    /// <returns>The kinds.</returns>
    internal static IReadOnlyDictionary<int, string> LegPartKinds(IReadOnlyList<int> parts, string leg) =>
        parts.Index().ToDictionary(part => part.Item, part => part.Index % 4 < 2 ? leg : leg + "_ARMOR");

    /// <summary>
    /// The blackboard of a giant walking ARC, which the Matriarch has too. It has no debris list and no
    /// <see cref="ArcBlackboard.CombatRecordSlot"/> (both -1): the variable other ARCs keep that in holds its animations.
    /// </summary>
    internal static ArcBlackboard Blackboard { get; } = new(14, 20, TransformSlot, 4, -1, 0, -1, 1, 0,
    [
        new PendulumVariable(0, 0, 26, ArcDamageTable.VeryLargeDescriptorId, []),
        new PendulumVariable(1, 26, 5, ArcTurretAim.DescriptorId, []),
        new PendulumVariable(PartPosesSlot, 31, 11, ArcPartPoses.DescriptorId, []),
        new PendulumVariable(3, 42, 2, 30, []),
        new PendulumVariable(4, 44, 1, ArcAiState.DescriptorId, []),
        new PendulumVariable(5, 45, 1, 25, []),
        new PendulumVariable(FeetSlot, 46, 2, ArcFeet.DescriptorId, []),
        new PendulumVariable(TransformSlot, 48, 1, TransformDescriptorId, []),
        new PendulumVariable(StepCycleSlot, 49, 1, ArcStepCycle.DescriptorId, []),
        new PendulumVariable(AnimationsSlot, 50, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
        new PendulumVariable(10, 51, 1, 33, []),
    ]);

    /// <summary>The Queen.</summary>
    public static ArcClass Class { get; } = new(
        "queen",
        new ArchetypeClass("/Game/Pioneer/Enemies/MintType/Peppermint/C_Peppermint.C_Peppermint_C", "/Game/Pioneer/Enemies/MintType/Peppermint/C_Peppermint.Default__C_Peppermint_C"),
        "DA_EnemyType_Peppermint",
        Blackboard,
        ArcAttributeSets.ThreePartSets,
        100000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [QueenGrenades.StateMachineClass] = QueenGrenades.States })
    {
        GroundAgent = GroundAgents.Giant,
        PartPosesSlot = PartPosesSlot,
        Feet = new ArcFeetSlots(FeetSlot, StepCycleSlot, [57, 24, 35, 68, 79, 46]),
        HeadPartId = HeadPartId,
        SearchedPart = (LeaperArc.CorePartKind, CorePartId),
        Shockwaves = [new ArcAbility(ShockwaveCapabilityId, LeaperArc.ShockwaveStates)],
        // Its state machine numbers its states like that of a shockwave.
        Stomp = new ArcAbility(StompCapabilityId, LeaperArc.ShockwaveStates),
        Lasers = QueenLasers.All,
        OneAttackAtATime = true,
        OtherSearchedParts = s_legParts,
        OtherSearchedKinds = LegPartKinds(s_legParts, "Scavengeable Part - LEG"),

        // The weak point of each leg takes the lower half of the leg along.
        ChainedParts = new Dictionary<int, IReadOnlyList<int>> { [30] = [24], [41] = [35], [52] = [46], [63] = [57], [74] = [68], [85] = [79] },

        // The cover of its core opens for a shockwave or a laser, but not for its grenades or its stomp.
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount, []) { CoreCover = new ArcCoreCover(0, AttackSeconds: 3), Stagger = StaggerAnimation },
    };
}

/// <summary>The rain of grenades the Queen lobs from the launcher on its head: its capability and its state machine.</summary>
public static class QueenGrenades
{
    /// <summary>The launcher's capability id.</summary>
    public const byte CapabilityId = 6;

    /// <summary>Class path of its state machine.</summary>
    public const string StateMachineClass = "/Game/Pioneer/Enemies/Shared/Capabilities/Grenade_Rain/CSM_SharedBoss_Grenade_Rain.CSM_SharedBoss_Grenade_Rain_C";

    /// <summary>
    /// The states of its state machine, which has the same turret twice: for few targets, and for many. The turret can wind up
    /// in three states, two of them for a gun that sweeps; it takes the third, which comes last, when neither is for it.
    /// </summary>
    public static TurretStates States { get; } = Turret(33, windup: 72, ready: 37, shot: 53, wait: 29, patternEnd: 41, cooldown: 42, idle: 22) with
    {
        Crowded = Turret(45, windup: 52, ready: 50, shot: 69, wait: 1, patternEnd: 60, cooldown: 46, idle: 51),
    };

    // A rain cut short winds down like a whole one.
    private static TurretStates Turret(byte turret, byte windup, byte ready, byte shot, byte wait, byte patternEnd, byte cooldown, byte idle) => new(
        Windup: new CapabilityStatePath([turret, windup]),
        Ready: new CapabilityStatePath([turret, ready]),
        Shot: new CapabilityStatePath([turret, shot]),
        Wait: new CapabilityStatePath([turret, wait]),
        PatternEnd: new CapabilityStatePath([turret, patternEnd]),
        Cooldown: new CapabilityStatePath([turret, cooldown]),
        Idle: new CapabilityStatePath([turret, idle]),
        Interrupted: new CapabilityStatePath([turret, cooldown]));
}
