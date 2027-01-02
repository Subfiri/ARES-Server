using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The ground a laser of the Queen or the Vaporizer scorches: one actor for each beam
/// (<c>AReplicatedMultiSphereDamageActor</c>), with a place that burns wherever the beam went far enough. The server tells
/// clients of each place as it is added (<see cref="AddPlace"/>); the client draws each for as long as it burns.
/// </summary>
public static class ArcScorches
{
    /// <summary>Class whose replication layout the actor uses.</summary>
    public const string ActorClass = ClassPaths.ReplicatedMultiSphereDamageActor;

    /// <summary>Class default the actor spawns from, for the Queen's.</summary>
    public const string Archetype = "/Game/Pioneer/Enemies/MintType/Peppermint/Capabilities/BP_Peppermint_ScorchDamageSpheres.Default__BP_Peppermint_ScorchDamageSpheres_C";

    /// <summary>Class default the actor spawns from, for the Vaporizer's.</summary>
    public const string VaporizerArchetype =
        "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/BP_HeavyDrone_LaserScorchDamageSpheres.Default__BP_HeavyDrone_LaserScorchDamageSpheres_C";

    /// <summary>The call that tells clients of a place.</summary>
    public const string AddPlace = FunctionNames.MulticastAddLocation;

    /// <summary>Time between two moments the ground sets whoever is on it on fire, in seconds: the actor's own tick.</summary>
    public const double BurnInterval = 0.2;

    /// <summary>How long a new place does not burn anyone yet, in seconds (<c>DamageGracePeriod</c>).</summary>
    public const double GraceSeconds = 0.5;

    /// <summary>The parameters of <see cref="AddPlace"/>.</summary>
    /// <param name="location">Where the ground burns, in world centimetres.</param>
    /// <param name="rotation">Which way is up there: the rotation whose forward points out of the ground.</param>
    /// <returns>The parameters by name.</returns>
    public static IReadOnlyDictionary<string, object?> PlaceAt(Vector3D location, Rotator rotation) =>
        new Dictionary<string, object?> { [PropertyNames.Location] = location, [PropertyNames.Rotation] = rotation };
}
