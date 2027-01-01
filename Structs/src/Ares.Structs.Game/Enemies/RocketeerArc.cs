using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>What the Rocketeer is: a heavy, armored flying drone with four thrusters and a launcher that fires one missile at a time.</summary>
public static class RocketeerArc
{
    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>).</summary>
    public const int AnimationsSlot = 8;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = 3;

    // Its thrusters, each searched by itself where it fell.
    private static readonly int[] s_thrusterParts = [17, 22, 27, 32];

    /// <summary>
    /// The blackboard of a heavy flying drone, which the Vaporizer shares too. It has more parts than the damage table of a
    /// small ARC holds, so its table is the larger one (<see cref="ArcDamageTable.LargeDescriptorId"/>) and its parts fill a
    /// second part set. It has no <see cref="ArcBlackboard.CombatRecordSlot"/> (-1): the variable other ARCs keep it in holds
    /// its three animations.
    /// </summary>
    internal static ArcBlackboard Blackboard { get; } = new(14, 20, 6, 4, -1, 0, 2, 1, 4,
    [
        new PendulumVariable(0, 0, 16, ArcDamageTable.LargeDescriptorId, []),
        new PendulumVariable(1, 16, 5, ArcTurretAim.DescriptorId, []),
        new PendulumVariable(2, 21, 4, ArcDebrisList.DescriptorId, []),
        new PendulumVariable(3, 25, 1, 32, []),
        new PendulumVariable(4, 26, 1, ArcAiState.DescriptorId, []),
        new PendulumVariable(5, 27, 1, 25, []),
        new PendulumVariable(6, 28, 1, ArcTransform.DescriptorId, []),
        new PendulumVariable(7, 29, 1, ArcExplosions.DescriptorId, []),
        new PendulumVariable(AnimationsSlot, 30, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
        new PendulumVariable(9, 31, 1, 33, []),
    ]);

    /// <summary>The Rocketeer.</summary>
    public static ArcClass Class { get; } = new(
        "rocketeer",
        new ArchetypeClass(
            "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneMissile/C_HeavyDrone_Missile.C_HeavyDrone_Missile_C",
            "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneMissile/C_HeavyDrone_Missile.Default__C_HeavyDrone_Missile_C"),
        "DA_EnemyType_HeavyDroneMissile",
        Blackboard,
        ArcAttributeSets.TwoPartSets,
        60000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [RocketeerLauncher.StateMachineClass] = RocketeerLauncher.States })
    {
        Pieces =
        [
            new ArcPiece(3, null) { WithWreck = false },
            new ArcPiece(6, Armor(-1)),
            new ArcPiece(8, Armor(1)),
            new ArcPiece(11, null),
            new ArcPiece(12, null),
            new ArcPiece(13, null),
            new ArcPiece(15, null),
            new ArcPiece(17, Thruster(new Vector3D(145.6, -160.3, 17.1), new Quaternion(0.207472, 0.073154, 0.473372, -0.85295))),
            new ArcPiece(22, Thruster(new Vector3D(-87.9, -148.3, 26.1), new Quaternion(0.1754, -0.0088, 0.7229, -0.6683))),
            new ArcPiece(27, Thruster(new Vector3D(145.6, 160.3, 17.1), new Quaternion(-0.207472, 0.073154, -0.473372, -0.85295))),
            new ArcPiece(32, Thruster(new Vector3D(-87.9, 150.0, 26.1), new Quaternion(-0.1754, -0.0088, -0.7229, -0.6683))),
        ],
        SearchedPart = (Arcs.FramePartKind, 0),
        OtherSearchedParts = s_thrusterParts,
        OtherSearchedKinds = s_thrusterParts.ToDictionary(part => part, _ => "Thruster"),

        // The arm its launcher hangs on.
        StunnedPartId = 11,
    };

    // A thruster, all four alike but for where they sit.
    private static ArcPieceBody Thruster(Vector3D offset, Quaternion rotation) => new(offset, rotation, new Vector3D(62.8, 0.9, 4.1), 34);

    // The heavy armor on its left (-1) or right (1) side.
    private static ArcPieceBody Armor(int side) =>
        new(new Vector3D(8.5, side * 108.8, -20.2), new Quaternion(0, 0, side * -0.0074, -1), new Vector3D(48.6, side * 9.1, 13.4), 47);
}

/// <summary>The Rocketeer's missile launcher: its capability and its state machine.</summary>
public static class RocketeerLauncher
{
    /// <summary>The launcher's capability id.</summary>
    public const byte CapabilityId = 0;

    /// <summary>Class path of its state machine.</summary>
    public const string StateMachineClass =
        "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneMissile/Capabilities/CSM_HeavyDroneMissile_Prefire.CSM_HeavyDroneMissile_Prefire_C";

    /// <summary>
    /// The states of its state machine. Its own interrupted state is not known: a shot cut short enters the cool-down, which
    /// ends the wind-up on the client all the same.
    /// </summary>
    public static TurretStates States { get; } = new(
        Windup: new CapabilityStatePath([40, 144]),
        Ready: new CapabilityStatePath([40, 150]),
        Shot: new CapabilityStatePath([40, 196]),
        Wait: new CapabilityStatePath([40, 59]),
        PatternEnd: new CapabilityStatePath([40, 210]),
        Cooldown: new CapabilityStatePath([40, 75]),
        Idle: new CapabilityStatePath([40, 214]),
        Interrupted: new CapabilityStatePath([40, 75]));
}
