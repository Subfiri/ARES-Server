using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Bombardier is: a heavy body on six legs of two parts each, like the <see cref="BastionArc"/>'s, whose head turns
/// on it and carries a mortar.
/// </summary>
public static class BombardierArc
{
    /// <summary>The body, which holds the Bombardier's life.</summary>
    public const int FramePartId = 0;

    /// <summary>What the head turns on: it stays level while the body tilts. Clients are told nothing about it.</summary>
    public const int HeadPivotPartId = 1;

    /// <summary>The head, which is searched once the Bombardier is dead.</summary>
    public const int HeadPartId = 2;

    /// <summary>Slot of its legs and head (<see cref="ArcPartPoses"/>).</summary>
    public const int PartPosesSlot = 2;

    /// <summary>Capability id with which it shakes players off its back.</summary>
    public const byte ThrowOffCapabilityId = 1;

    /// <summary>Capability id of the shockwave it pushes players away with.</summary>
    public const byte PushBackCapabilityId = 2;

    /// <summary>Capability id of the call that brings its Spotters.</summary>
    public const byte CallCapabilityId = 3;

    // The state machine it calls its Spotters with.
    private static readonly AbilityStates s_callStates = new(
        WindUp: new CapabilityStatePath([18, 30]),
        Ready: new CapabilityStatePath([18, 0]),
        Active: new CapabilityStatePath([18, 4]),
        Success: new CapabilityStatePath([18, 7]),
        Failure: new CapabilityStatePath([18, 3]),
        Ending: new CapabilityStatePath([18, 20]),
        EndingFailed: new CapabilityStatePath([18, 24]),
        WindDown: new CapabilityStatePath([18, 8]),
        WindDownFailed: new CapabilityStatePath([18, 27]),
        Idle: new CapabilityStatePath([18, 28]));

    /// <summary>The Bombardier. It has no debris list (-1): its parts are in the slot of its legs.</summary>
    public static ArcClass Class { get; } = new(
        "bombardier",
        new ArchetypeClass(
            "/Game/Pioneer/Enemies/ChonkMortar/ChonkPlatform/C_ChonkPlatform_Mortar.C_ChonkPlatform_Mortar_C",
            "/Game/Pioneer/Enemies/ChonkMortar/ChonkPlatform/C_ChonkPlatform_Mortar.Default__C_ChonkPlatform_Mortar_C"),
        "DA_EnemyType_ChonkPlatform_Mortar",
        new ArcBlackboard(14, 20, BastionArc.TransformSlot, 4, -1, 0, -1, 1, 0,
        [
            // The Bastion's, without its last variable. Its class has no animations.
            .. BastionArc.Class.Blackboard.InitialState.SkipLast(2),
            new PendulumVariable(BastionArc.AnimationsSlot, 36, 1, ArcAnimations.DescriptorId, []),
        ]),
        ArcAttributeSets.TwoPartSets,
        60000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [BombardierMortar.StateMachineClass] = BombardierMortar.States })
    {
        GroundAgent = GroundAgents.Large,
        PartPosesSlot = PartPosesSlot,
        HeadPartId = HeadPartId,
        TurretAimKind = 2,
        BodyHeight = 155,
        SearchedPart = ("Scavengeable Part", HeadPartId),
        OtherSearchedParts = [17, 18, 23, 24, 29, 30, 35, 36, 41, 42, 47, 48],
        Shockwaves = [new ArcAbility(PushBackCapabilityId, LeaperArc.ShockwaveStates)],
        Backup = ([("spotters", new ArcAbility(CallCapabilityId, s_callStates))], HeadPartId),
        ThrowOff = new ArcThrowOff(ThrowOffCapabilityId, HeadPivotPartId),

        // The weak point of its head takes what is behind it along, that of each leg the lower half of the leg.
        ChainedParts = new Dictionary<int, IReadOnlyList<int>> { [14] = [12, 13], [22] = [18], [28] = [24], [34] = [30], [40] = [36], [46] = [42], [52] = [48] },
    };
}

/// <summary>The Bombardier's mortar, which lobs one shell at a time.</summary>
public static class BombardierMortar
{
    /// <summary>The mortar's capability id.</summary>
    public const byte CapabilityId = 0;

    /// <summary>The part with the mortar, which the head carries.</summary>
    public const int PartId = 16;

    /// <summary>Class path of its state machine.</summary>
    public const string StateMachineClass = "/Game/Pioneer/Enemies/ChonkMortar/ChonkPlatform/Capabilities/CSM_ChonkMortar_FarAttack.CSM_ChonkMortar_FarAttack_C";

    /// <summary>
    /// The states it fires with, numbered as in the game's state machine. That they follow each other as the
    /// <see cref="BastionGun"/>'s do is assumed.
    /// </summary>
    public static TurretStates States { get; } = new(
        Windup: new CapabilityStatePath([8, 6]),
        Ready: new CapabilityStatePath([8, 1]),
        Shot: new CapabilityStatePath([8, 15]),
        Wait: new CapabilityStatePath([8, 39]),
        PatternEnd: new CapabilityStatePath([8, 26]),
        Cooldown: new CapabilityStatePath([8, 40]),
        Idle: new CapabilityStatePath([8, 32]),
        Interrupted: new CapabilityStatePath([8, 40]))
    {
        StopsWhenCut = true,
    };
}
