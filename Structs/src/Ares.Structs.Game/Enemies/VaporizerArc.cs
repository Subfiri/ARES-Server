using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>What the Vaporizer is: a heavy, armored flying drone with four double thrusters, a laser under its nose and a shield.</summary>
public static class VaporizerArc
{
    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>).</summary>
    public const int AnimationsSlot = 8;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = 4;

    /// <summary>The kind of its frame as a searched part: its game data gives that no name, so the query that finds it is one.</summary>
    public const string FrameKind = " ALL( Part.Decorator.ID.Frame )";

    /// <summary>The kind of its armor as searched parts.</summary>
    public const string ArmorKind = "Scavenge && (Flap || ArmorHeavy)";

    // Its armor that is searched, each part by itself where it fell: the plate and the flap on each side.
    private static readonly int[] s_armorParts = [1, 2, 17, 18];

    /// <summary>
    /// The Vaporizer. It is built like the <see cref="RocketeerArc"/>: a large damage table, two part sets and no
    /// <see cref="ArcBlackboard.CombatRecordSlot"/> (-1).
    /// </summary>
    public static ArcClass Class { get; } = new(
        "vaporizer",
        new ArchetypeClass(
            "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/C_HeavyDrone_Laser.C_HeavyDrone_Laser_C",
            "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/C_HeavyDrone_Laser.Default__C_HeavyDrone_Laser_C"),
        "DA_EnemyType_HeavyDrone_Laser",
        new ArcBlackboard(14, 20, 6, 4, -1, 0, 2, 1, 4,
        [
            new PendulumVariable(0, 0, 16, ArcDamageTable.LargeDescriptorId, []),
            new PendulumVariable(1, 16, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 21, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 25, 1, 31, []),
            new PendulumVariable(4, 26, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 27, 1, 25, []),
            new PendulumVariable(6, 28, 1, ArcTransform.DescriptorId, []),
            new PendulumVariable(7, 29, 1, ArcExplosions.DescriptorId, []),
            new PendulumVariable(AnimationsSlot, 30, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
            new PendulumVariable(9, 31, 1, 33, []),
        ]),
        ArcAttributeSets.TwoPartSets,
        60000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        // Parts that carry others: each thruster with its two halves, and the laser. The armor is searched where it fell.
        Pieces =
        [
            new ArcPiece(1, Plate(-1)),
            new ArcPiece(2, Plate(1)),
            new ArcPiece(17, Flap(-1)),
            new ArcPiece(18, Flap(1)),
            .. Thruster(24, new Vector3D(129.2, -144.3, 26.7), new Quaternion(0.1866, 0.1103, 0.482, -0.8489)),
            .. Thruster(29, new Vector3D(-80.8, -135, 16.5), new Quaternion(0.1437, 0.0203, 0.7298, -0.6681)),
            .. Thruster(34, new Vector3D(129.2, 144.3, 26.7), new Quaternion(-0.1866, 0.1103, -0.482, -0.8489)),
            .. Thruster(39, new Vector3D(-80.8, 135, 16.5), new Quaternion(-0.1437, 0.0203, -0.7298, -0.6681)),
            new ArcPiece(44, null),
        ],
        SearchedPart = (FrameKind, 0),
        OtherSearchedParts = s_armorParts,
        OtherSearchedKinds = s_armorParts.ToDictionary(part => part, _ => ArmorKind),
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount,
        [
            new ArcAlertnessAnimation(0, ArcAiState.Alert, ArcAiState.Idle, Restarts: true),
            new ArcAlertnessAnimation(1, ArcAiState.Combat, Reverts: true),
            new ArcAlertnessAnimation(2, ArcAiState.Combat, ArcAiState.Idle, Reverts: true),
            new ArcAlertnessAnimation(3, ArcAiState.Idle, ArcAiState.Alert, Restarts: true),
        ]),
        Lasers = VaporizerLasers.All,
        DeadEye = VaporizerLasers.DeadEye,
        ShieldsByItself = true,

        // All its lasers leave the same barrel.
        OneAttackAtATime = true,
    };

    // A thruster and its two halves, which the clients let fall by themselves; the plate on each half comes along with it.
    private static ArcPiece[] Thruster(int root, Vector3D offset, Quaternion rotation) =>
        [new(root, new ArcPieceBody(offset, rotation, new Vector3D(22.6, 0, 11.5), 32)), new(root + 1, null), new(root + 3, null)];

    // The heavy plate on its left (-1) or right (1) side.
    private static ArcPieceBody Plate(int side) =>
        new(new Vector3D(-5.2, side * 179.4, -18.5), side < 0 ? new Quaternion(0, -1, 0, 0) : Quaternion.Identity, new Vector3D(side * 0.4, side * -0.4, side * 0.8), 33);

    // The flap on its left (-1) or right (1) side.
    private static ArcPieceBody Flap(int side) => new(new Vector3D(42.9, side * 93.4, -32.3), new Quaternion(0, 0.0436, 0, -0.999), default, 17);
}

/// <summary>
/// The lasers the Vaporizer fires from the barrel under its nose: their capabilities and how their state machines number the
/// states. Each machine stays in <see cref="AbilityStates.Success"/> until its beam is out, as those of the <see cref="QueenLasers"/>.
/// </summary>
public static class VaporizerLasers
{
    /// <summary>The capability id of the beam that follows its target.</summary>
    public const byte TrackingCapabilityId = 0;

    /// <summary>The capability id of the short beams around its target.</summary>
    public const byte FocusedCapabilityId = 1;

    /// <summary>The capability id of the beams that go one at each of several targets.</summary>
    public const byte DeadEyeCapabilityId = 2;

    /// <summary>The lasers for one target.</summary>
    public static IReadOnlyList<ArcAbility> All { get; } =
    [
        new(TrackingCapabilityId, AbilityStates.Of(11, windUp: 24, ready: 18, active: 12, success: 22, failure: 27, ending: 6, windDown: 19, end: 5)),
        new(FocusedCapabilityId, AbilityStates.Of(92, windUp: 0, ready: 76, active: 29, success: 37, failure: 75, ending: 71, windDown: 52, end: 4)),
    ];

    /// <summary>The laser for several targets.</summary>
    public static ArcAbility DeadEye { get; } = new(DeadEyeCapabilityId,
        AbilityStates.Of(18, windUp: 33, ready: 32, active: 5, success: 24, failure: 34, ending: 31, windDown: 23, end: 21) with
        {
            EndingFailed = new CapabilityStatePath([18, 15]),
            WindDownFailed = new CapabilityStatePath([18, 20]),
        });
}
