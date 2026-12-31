using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>What the Comet is: an armored ball that charges at its target, goes after it and blows itself up beside it.</summary>
public static class CometArc
{
    /// <summary>The part the others hang from.</summary>
    public const int RootPartId = 0;

    /// <summary>The frame part, which holds its life.</summary>
    public const int FramePartId = 1;

    /// <summary>
    /// The axis the ball rolls around, whose <see cref="ArcPartFacing"/> tells where the Comet faces, and which its charge
    /// and its self-destruct belong to. Nothing breaks it.
    /// </summary>
    public const int CenterAxisPartId = 25;

    /// <summary>The core, which its self-destruct destroys and which is searched on its wreck too.</summary>
    public const int CorePartId = 28;

    /// <summary>The hull part, which is searched on its wreck.</summary>
    public const int HullPartId = 29;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>), by the indexes below.</summary>
    public const int AnimationsSlot = 6;

    /// <summary>Slot of its transform (<see cref="ArcHeadTransform"/>).</summary>
    public const int TransformSlot = 7;

    /// <summary>Slot of its explosions (<see cref="ArcExplosions"/>).</summary>
    public const int ExplosionsSlot = 8;

    /// <summary>The animation with which it goes into combat; it is played backward when it calms down.</summary>
    public const int CombatAnimation = 0;

    /// <summary>The animation of a Comet that has noticed something.</summary>
    public const int AlertedAnimation = 1;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = 2;

    /// <summary>The Comet. It has no <see cref="ArcBlackboard.CombatRecordSlot"/> (-1), like the Pop.</summary>
    public static ArcClass Class { get; } = new(
        "comet",
        new ArchetypeClass("/Game/Pioneer/Enemies/RollBot/Boom/C_Rollbot_Boom.C_Rollbot_Boom_C", "/Game/Pioneer/Enemies/RollBot/Boom/C_Rollbot_Boom.Default__C_Rollbot_Boom_C"),
        "DA_EnemyType_Rollbot_Boom",
        new ArcBlackboard(14, 20, TransformSlot, 4, -1, 0, 2, 1, 0,
        [
            new PendulumVariable(0, 0, 8, ArcDamageTable.DescriptorId, []),
            new PendulumVariable(1, 8, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 13, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 17, 1, 32, []),
            new PendulumVariable(4, 18, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 19, 1, 25, []),
            new PendulumVariable(AnimationsSlot, 20, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
            new PendulumVariable(TransformSlot, 21, 1, ArcHeadTransform.DescriptorId, []),
            new PendulumVariable(ExplosionsSlot, 22, 1, ArcExplosions.DescriptorId, []),
        ]),
        ArcAttributeSets.OnePartSet,
        20000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [CometAbilities.SelfDestructStateMachineClass] = CometAbilities.SelfDestruct })
    {
        TurretAimKind = 0,
        GroundAgent = GroundAgents.Small,
        SearchedPart = (PopArc.HullPartKind, HullPartId),
        OtherSearchedParts = [CorePartId],
        OtherSearchedKinds = new Dictionary<int, string> { [CorePartId] = "Core - Optional" },
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount,
        [
            new ArcAlertnessAnimation(CombatAnimation, ArcAiState.Combat, Reverts: true),
            new ArcAlertnessAnimation(AlertedAnimation, ArcAiState.Alert, ArcAiState.Idle),
        ]),
        ExplosionsSlot = ExplosionsSlot,
        FacingPartId = CenterAxisPartId,
        Ram = CometAbilities.Ram,
    };
}

/// <summary>The Comet's capabilities and their state machines.</summary>
public static class CometAbilities
{
    /// <summary>The self-destruct's capability id.</summary>
    public const byte SelfDestructCapabilityId = 0;

    /// <summary>Class path of the self-destruct's state machine.</summary>
    public const string SelfDestructStateMachineClass = "/Game/Pioneer/Enemies/RollBot/Boom/Capabilities/CSM_Boom_SelfDestruct.CSM_Boom_SelfDestruct_C";

    /// <summary>
    /// The states of the self-destruct. It runs the machine of an ability (<see cref="AbilityStates"/>) and not a turret's:
    /// the ability starts with <see cref="TurretStates.Shot"/>, works with <see cref="TurretStates.Wait"/> and runs to its
    /// end in <see cref="TurretStates.PatternEnd"/>.
    /// </summary>
    public static TurretStates SelfDestruct { get; } = new(
        Windup: new CapabilityStatePath([12, 11]),
        Ready: new CapabilityStatePath([12, 21]),
        Shot: new CapabilityStatePath([12, 31]),
        Wait: new CapabilityStatePath([12, 9]),
        PatternEnd: new CapabilityStatePath([12, 15]),
        Cooldown: new CapabilityStatePath([12, 3]),
        Idle: new CapabilityStatePath([12, 0]),
        Interrupted: new CapabilityStatePath([12, 7]));

    /// <summary>Its charge at its target.</summary>
    public static ArcAbility Ram { get; } = new(1, new AbilityStates(
        WindUp: new CapabilityStatePath([20, 13]),
        Ready: new CapabilityStatePath([20, 5]),
        Active: new CapabilityStatePath([20, 6]),
        Success: new CapabilityStatePath([20, 23]),
        Failure: new CapabilityStatePath([20, 28]),
        Ending: new CapabilityStatePath([20, 27]),
        EndingFailed: new CapabilityStatePath([20, 34]),
        WindDown: new CapabilityStatePath([20, 4]),
        WindDownFailed: new CapabilityStatePath([20, 21]),
        Idle: new CapabilityStatePath([20, 36])));
}
