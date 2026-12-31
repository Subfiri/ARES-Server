using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Skulker is: a low body that glides over the ground on four legs with thrusters, and carries a gatling gun on an
/// arm on its back. It fires a burst, then slips out of sight before the next.
/// </summary>
public static class SkulkerArc
{
    /// <summary>The frame part, which holds the Skulker's life and is searched on its wreck.</summary>
    public const int FramePartId = 0;

    /// <summary>The lowest part of the arm on its back, which carries the others and the gun and is searched too.</summary>
    public const int ArmPartId = 1;

    /// <summary>The part with the gatling gun.</summary>
    public const int GunPartId = 4;

    /// <summary>Capability id with which it throws players off its back.</summary>
    public const byte ThrowOffCapabilityId = 4;

    /// <summary>Slot of its transform, whose descriptor (<see cref="ShredderArc.TransformDescriptorId"/>) has the fields of <see cref="ArcTransform"/>.</summary>
    public const int TransformSlot = 6;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>), by the indexes below.</summary>
    public const int AnimationsSlot = 8;

    /// <summary>Slot of the angles of its legs (<see cref="ArcLegAngles"/>).</summary>
    public const int LegAnglesSlot = 10;

    /// <summary>The animation that raises its gun for a burst; played backward afterwards.</summary>
    public const int RaiseWeaponAnimation = 0;

    /// <summary>The animation with which it turns itself upright again.</summary>
    public const int FlipOverAnimation = 1;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = 2;

    // Its hatch, body armor, lower legs, leg armor and thrusters.
    private static readonly int[] s_loose = [5, 6, 7, 10, 11, 12, 13, 14, 16, 17, 18, 19, 20];

    /// <summary>
    /// The Skulker. It has no <see cref="ArcBlackboard.CombatRecordSlot"/> (-1). Slot 7 holds how it lands and slot 9 its gun's
    /// dispersion, both left at their defaults.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "skulker",
        new ArchetypeClass("/Game/Pioneer/Enemies/Meerkat/Meerkat/C_Meerkat.C_Meerkat_C", "/Game/Pioneer/Enemies/Meerkat/Meerkat/C_Meerkat.Default__C_Meerkat_C"),
        "DA_EnemyType_Meerkat",
        new ArcBlackboard(14, 20, TransformSlot, 4, -1, 0, 2, 1, 4,
        [
            new PendulumVariable(0, 0, 8, ArcDamageTable.DescriptorId, []),
            new PendulumVariable(1, 8, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 13, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 17, 1, 32, []),
            new PendulumVariable(4, 18, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 19, 1, 25, []),
            new PendulumVariable(TransformSlot, 20, 1, ShredderArc.TransformDescriptorId, []),
            new PendulumVariable(7, 21, 1, 20, []),
            new PendulumVariable(AnimationsSlot, 22, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
            new PendulumVariable(9, 23, 1, 33, []),
            new PendulumVariable(LegAnglesSlot, 24, 1, ArcLegAngles.DescriptorId, []),
        ]),
        ArcAttributeSets.OnePartSet,
        30000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [SkulkerGun.StateMachineClass] = SkulkerGun.States })
    {
        GroundAgent = GroundAgents.Small,
        LegAnglesSlot = LegAnglesSlot,
        ThrowOff = new ArcThrowOff(ThrowOffCapabilityId, FramePartId),
        ChainedParts = new Dictionary<int, IReadOnlyList<int>> { [ArmPartId] = [2, 3], [2] = [3] },
        SearchedPart = (Arcs.FramePartKind, FramePartId),
        OtherSearchedParts = [ArmPartId],
        OtherSearchedKinds = new Dictionary<int, string> { [ArmPartId] = "ArmBase" },
        WreckBody = new ArcPieceBody(default, Quaternion.Identity, new Vector3D(0, 0, 25), 22),
        Pieces =
        [
            // Its arm falls beside it with the gun; its armor, lower legs and thrusters come off where they are.
            new ArcPiece(ArmPartId, new ArcPieceBody(new Vector3D(-17.5, 0, 36.1), Quaternion.Identity, new Vector3D(5, 0, 2), 12)),
            .. s_loose.Select(part => new ArcPiece(part, null)),
        ],
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount, []) { Shooting = RaiseWeaponAnimation },
    };
}

/// <summary>The Skulker's gatling gun: its capability and its state machine.</summary>
public static class SkulkerGun
{
    /// <summary>The gun's capability id.</summary>
    public const byte CapabilityId = 0;

    /// <summary>Class path of its state machine.</summary>
    public const string StateMachineClass = "/Game/Pioneer/Enemies/Meerkat/Meerkat/Capabilities/CSM_Meerkat_Continuous.CSM_Meerkat_Continuous_C";

    /// <summary>The states of its state machine, which has the same turret three times: for a far target, and nearer for one close by and one between.</summary>
    public static TurretStates States { get; } = Turret(65, windup: 42, ready: 8, shot: 1, wait: 57, patternEnd: 75, cooldown: 58, idle: 3) with
    {
        Nearer =
        [
            Turret(39, windup: 61, ready: 82, shot: 89, wait: 7, patternEnd: 64, cooldown: 92, idle: 93),
            Turret(53, windup: 13, ready: 17, shot: 14, wait: 16, patternEnd: 47, cooldown: 38, idle: 49),
        ],
    };

    // A burst cut short winds down like a whole one.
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
