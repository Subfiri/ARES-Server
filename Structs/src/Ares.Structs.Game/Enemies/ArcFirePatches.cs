using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The burning ground a dead Fireball leaves: one actor that throws its fire around as small balls. A ball that touches
/// something far enough from the flames there are becomes a flame itself, and one that lands nearer rolls on. The server
/// tells clients of each flame as it settles (<see cref="AddFlame"/>); the client draws them for as long as the actor lives.
/// </summary>
public static class ArcFirePatches
{
    /// <summary>Class whose replication layout a patch uses.</summary>
    public const string ActorClass = ClassPaths.PhysicsSpreadEffectWorldItem;

    /// <summary>Class default a patch spawns from.</summary>
    public const string Archetype =
        "/Game/Pioneer/Enemies/Shared/Capabilities/IncendiarySpread/BP_WItem_Shared_Fireball_IncendiarySpread.Default__BP_WItem_Shared_Fireball_IncendiarySpread_C";

    /// <summary>The call that tells clients of a flame.</summary>
    public const string AddFlame = FunctionNames.MulticastAddFire;

    /// <summary>Distance within which a patch is relevant to a player, in centimetres (<c>AWorldItem</c>).</summary>
    public const double NetCullDistance = 20000;

    /// <summary>Most flames of a patch.</summary>
    public const int MaxFlames = 12;

    /// <summary>How long a patch burns, in seconds.</summary>
    public const double Seconds = 5;

    /// <summary>Least distance between two flames of a patch, in centimetres.</summary>
    public const double Spacing = 130;

    /// <summary>Radius within which a flame burns, in centimetres.</summary>
    public const double FlameRadius = 100;

    /// <summary>How far above a flame the middle of what it burns is, in centimetres.</summary>
    public const double FlameHeight = FlameRadius * 0.5;

    /// <summary>Time between two moments a patch sets whoever is in it on fire, in seconds.</summary>
    public const double BurnInterval = 0.5;

    /// <summary>Slowest a ball is thrown, in centimetres per second.</summary>
    public const double MinThrowSpeed = 100;

    /// <summary>Fastest a ball is thrown, in centimetres per second.</summary>
    public const double MaxThrowSpeed = 600;

    /// <summary>Slowest a ball rolls on once it touched the ground, in centimetres per second.</summary>
    public const double MinRollSpeed = 300;

    /// <summary>Collision a patch replicates (<c>MyRepCollisionEnabled</c>): query and physics.</summary>
    public const ulong CollisionEnabled = 3;

    /// <summary>Why a patch that burned out is destroyed (<c>EWorldItemTriggerTypes</c>): <c>NUM_TYPES</c>, for no trigger.</summary>
    public const ulong BurnedOut = 5;

    /// <summary>The parameters of <see cref="AddFlame"/>.</summary>
    /// <param name="location">Where the flame is, in world centimetres.</param>
    /// <returns>The parameters by name.</returns>
    public static IReadOnlyDictionary<string, object?> FlameAt(Vector3D location) => new Dictionary<string, object?> { [PropertyNames.Location] = location };
}
