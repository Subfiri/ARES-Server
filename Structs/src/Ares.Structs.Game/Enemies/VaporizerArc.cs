using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Vaporizer is: a heavy, armored flying laser drone sharing the <c>C_HeavyDrone_SharedBase</c> layout of the
/// Rocketeer. Its lasers (<c>GA_HeavyDroneLaser_Tracking</c>, <c>GA_HeavyDrone_LaserFocusedBeam</c>, and
/// <c>GA_HeavyDrone_DeadEye</c>) are extracted from the game data by <c>ArcLaserReader</c>; their state-machine node paths
/// are wired in once extracted from the cooked <c>CSM_HeavyDrone*</c> assets.
/// </summary>
public static class VaporizerArc
{
    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>).</summary>
    public const int AnimationsSlot = RocketeerArc.AnimationsSlot;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = RocketeerArc.AnimationCount;

    /// <summary>The Vaporizer.</summary>
    public static ArcClass Class { get; } = new(
        "vaporizer",
        new ArchetypeClass(
            "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/C_HeavyDrone_Laser.C_HeavyDrone_Laser_C",
            "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/C_HeavyDrone_Laser.Default__C_HeavyDrone_Laser_C"),
        "DA_EnemyType_HeavyDrone_Laser",
        RocketeerArc.Blackboard,
        ArcAttributeSets.TwoPartSets,
        60000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal));
}
