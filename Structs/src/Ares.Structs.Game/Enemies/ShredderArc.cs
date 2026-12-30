using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Shredder is: an armored column that hovers just above the ground on four thrusters, comes close to its target
/// and throws shrapnel all around itself.
/// </summary>
public static class ShredderArc
{
    /// <summary>The root of its parts, which its wreck names and is searched on.</summary>
    public const int RootPartId = 0;

    /// <summary>The frame part, which holds the Shredder's life.</summary>
    public const int FramePartId = 1;

    /// <summary>The part its shrapnel comes from.</summary>
    public const int WeaponPartId = 21;

    /// <summary>Slot of its transform, whose descriptor (<see cref="TransformDescriptorId"/>) has the fields of <see cref="ArcTransform"/>.</summary>
    public const int TransformSlot = 6;

    /// <summary>Descriptor of its transform variable.</summary>
    public const int TransformDescriptorId = 109;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>), by the indexes below.</summary>
    public const int AnimationsSlot = 7;

    /// <summary>The animation of a Shredder that fights; played backward once it no longer does.</summary>
    public const int CombatAnimation = 0;

    /// <summary>The animation of a Shredder that has noticed something. It stays played when the Shredder calms down.</summary>
    public const int AlertedAnimation = 1;

    /// <summary>The animation it plays from the moment it spawned.</summary>
    public const int IdleAnimation = 2;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = 3;

    /// <summary>
    /// The Shredder. Its health component names the root on its wreck, not the frame. It has no
    /// <see cref="ArcBlackboard.CombatRecordSlot"/> (-1), like the Pop.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "shredder",
        new ArchetypeClass("/Game/Pioneer/Enemies/Runner/C_Runner.C_Runner_C", "/Game/Pioneer/Enemies/Runner/C_Runner.Default__C_Runner_C"),
        "DA_EnemyType_Runner",
        new ArcBlackboard(14, 20, TransformSlot, 4, -1, 0, 2, 1, 4,
        [
            new PendulumVariable(0, 0, 8, ArcDamageTable.DescriptorId, []),
            new PendulumVariable(1, 8, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 13, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 17, 1, 29, []),
            new PendulumVariable(4, 18, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 19, 1, 25, []),
            new PendulumVariable(TransformSlot, 20, 1, TransformDescriptorId, []),
            new PendulumVariable(AnimationsSlot, 21, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
        ]),
        ArcAttributeSets.OnePartSet,
        20000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        TurretAimKind = 0,
        GroundAgent = GroundAgents.Humanoid,
        WreckPartId = RootPartId,
        SearchedPart = ("DummyRoot", RootPartId),
        WreckBody = new ArcPieceBody(default, Quaternion.Identity, new Vector3D(0, 0, 40.7), 25),
        Pieces =
        [
            // Its armor stays on the wreck unless it was broken off before; its three hatches fall open.
            new ArcPiece(2, null) { WithWreck = false },
            new ArcPiece(3, null) { WithWreck = false },
            new ArcPiece(4, null) { WithWreck = false },
            Hatch(5, new Vector3D(-16.9, 0, 9), new Quaternion(0.0258, 0, -0.9997, 0)),
            Hatch(7, new Vector3D(8.4, -14.6, 9), new Quaternion(0.0129, 0.0223, -0.4998, 0.8657)),
            Hatch(9, new Vector3D(8.4, 14.6, 9), new Quaternion(-0.0129, 0.0223, 0.4998, 0.8657)),
        ],
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount,
        [
            new ArcAlertnessAnimation(CombatAnimation, ArcAiState.Combat, Reverts: true),
            new ArcAlertnessAnimation(AlertedAnimation, ArcAiState.Alert),
        ])
        {
            FromSpawn = [IdleAnimation],
        },
        Shrapnel = new ArcAbility(0, new AbilityStates(
            WindUp: new CapabilityStatePath([25, 4]),
            Ready: new CapabilityStatePath([25, 36]),
            Active: new CapabilityStatePath([25, 18]),
            Success: new CapabilityStatePath([25, 9]),
            Failure: new CapabilityStatePath([25, 15]),
            Ending: new CapabilityStatePath([25, 20]),
            EndingFailed: new CapabilityStatePath([25, 11]),
            WindDown: new CapabilityStatePath([25, 8]),
            WindDownFailed: new CapabilityStatePath([25, 6]),
            Idle: new CapabilityStatePath([25, 28]))),
    };

    // A hatch, all three alike but for where they sit; its hydraulics sit on it.
    private static ArcPiece Hatch(int partId, Vector3D offset, Quaternion rotation) =>
        new(partId, new ArcPieceBody(offset, rotation, new Vector3D(4.4, 0, 0.6), 15)) { Held = new ArcPieceHold(1, 0.5, 0.2, 3.3) };
}
