using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>What the Pop is: a small ball that rolls after its target and blows itself up beside it.</summary>
public static class PopArc
{
    /// <summary>
    /// The part the others hang from. It is destroyed with the frame, and it is the one its wreck's piece names
    /// (<see cref="ArcDebrisEntry.OfPart"/>).
    /// </summary>
    public const int RootPartId = 0;

    /// <summary>The frame part, which holds the Pop's life and explodes.</summary>
    public const int FramePartId = 1;

    /// <summary>The axis the ball rolls around, whose <see cref="ArcPartFacing"/> tells where the Pop faces.</summary>
    public const int CenterAxisPartId = 2;

    /// <summary>The hull part, which is searched on its wreck.</summary>
    public const int HullPartId = 3;

    /// <summary>Kind of the hull part in the name of its search interaction (<see cref="Arcs.PartInteractionName"/>).</summary>
    public const string HullPartKind = "Scavenge Part";

    /// <summary>Slot of its explosions (<see cref="ArcExplosions"/>).</summary>
    public const int ExplosionsSlot = 6;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>), by the indexes below.</summary>
    public const int AnimationsSlot = 8;

    /// <summary>The animation that opens the ball.</summary>
    public const int UnfoldAnimation = 0;

    /// <summary>The animation that closes the ball; played backward, it opens it again.</summary>
    public const int FoldAnimation = 1;

    /// <summary>The animation of a Pop that has noticed something. It stays played when the Pop calms down.</summary>
    public const int AlertedAnimation = 2;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = 3;

    /// <summary>
    /// The Pop. It has no <see cref="ArcBlackboard.CombatRecordSlot"/> (-1): the variable other ARCs keep it in holds the
    /// Pop's three animations.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "pop",
        new ArchetypeClass(
            "/Game/Pioneer/Enemies/Pop/Pop/C_RollBot_Pop.C_RollBot_Pop_C",
            "/Game/Pioneer/Enemies/Pop/Pop/C_RollBot_Pop.Default__C_RollBot_Pop_C"),
        "DA_EnemyType_RollBot_Pop",
        new ArcBlackboard(14, 20, 7, 4, -1, 0, 2, 1, 0,
        [
            new PendulumVariable(0, 0, 8, ArcDamageTable.DescriptorId, []),
            new PendulumVariable(1, 8, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 13, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 17, 1, 29, []),
            new PendulumVariable(4, 18, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 19, 1, 25, []),
            new PendulumVariable(ExplosionsSlot, 20, 1, ArcExplosions.DescriptorId, []),
            new PendulumVariable(7, 21, 1, ArcGroundTransform.DescriptorId, []),
            new PendulumVariable(AnimationsSlot, 22, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
        ]),
        ArcAttributeSets.OnePartSet,
        10000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [PopSelfDestruct.StateMachineClass] = PopSelfDestruct.States })
    {
        TurretAimKind = 0,
        GroundAgent = GroundAgents.ExtraSmall,
        WreckPartId = RootPartId,
        SearchedPart = (HullPartKind, HullPartId),
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount, [new ArcAlertnessAnimation(AlertedAnimation, ArcAiState.Alert, ArcAiState.Idle)]) { Fold = FoldAnimation },
        ExplosionsSlot = ExplosionsSlot,
        FacingPartId = CenterAxisPartId,
    };
}

/// <summary>The Pop's self-destruct: its capability and its state machine.</summary>
public static class PopSelfDestruct
{
    /// <summary>The self-destruct's capability id.</summary>
    public const byte CapabilityId = 0;

    /// <summary>Class path of its state machine.</summary>
    public const string StateMachineClass = "/Game/Pioneer/Enemies/Pop/Pop/Capabilities/CSM_Pop_SelfDestruct.CSM_Pop_SelfDestruct_C";

    /// <summary>
    /// The states of its state machine, the one the Wasp's rifle runs too. It never locks its aim, so its
    /// <see cref="TurretStates.Ready"/> is the state that leaves the turret free. The explosion comes with
    /// <see cref="TurretStates.PatternEnd"/>: a Pop reaches the states after it only if it survives.
    /// </summary>
    public static TurretStates States { get; } = new(
        Windup: new CapabilityStatePath([24, 14]),
        Ready: new CapabilityStatePath([24, 1]),
        Shot: new CapabilityStatePath([24, 12]),
        Wait: new CapabilityStatePath([24, 47]),
        PatternEnd: new CapabilityStatePath([24, 21]),
        Cooldown: new CapabilityStatePath([24, 42]),
        Idle: new CapabilityStatePath([24, 4]),
        Interrupted: new CapabilityStatePath([24, 13]));
}
