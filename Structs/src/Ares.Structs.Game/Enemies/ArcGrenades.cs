using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// The shells of ARCs that burst into grenades, and those grenades. Each is a world item whose body clients simulate: they
/// move it by the physics of its replicated movement, not by a component of its own as they do a plain shell
/// (<see cref="ArcShells"/>). The call that names why it is destroyed makes them show its burst or its explosion.
/// </summary>
public static class ArcGrenades
{
    /// <summary>Class whose replication layout a shell that bursts uses.</summary>
    public const string ShellClass = ClassPaths.WorldItem;

    /// <summary>Class whose replication layout a grenade uses.</summary>
    public const string GrenadeClass = ClassPaths.TarragonBouncingGrenadeWorldItem;

    /// <summary>The call that a grenade hopped.</summary>
    public const string Hop = FunctionNames.MulticastOnImpulse;

    /// <summary>The call that one is destroyed, and why.</summary>
    public const string Destroy = FunctionNames.MulticastDestroyReason;

    /// <summary>Why a grenade that went off on impact is destroyed (<c>EWorldItemTriggerTypes</c>): <c>Impact</c>.</summary>
    public const ulong Impact = 1;

    /// <summary>Why a grenade that exploded is destroyed (<c>EWorldItemTriggerTypes</c>): <c>Manual</c>, its own trigger.</summary>
    public const ulong Exploded = 2;

    /// <summary>Why a shell that burst is destroyed: <c>NUM_TYPES</c>, for no trigger.</summary>
    public const ulong Burst = 5;

    /// <summary>Collision they replicate (<c>MyRepCollisionEnabled</c>): query and physics.</summary>
    public const ulong CollisionEnabled = 3;

    /// <summary>The collision profile they replicate (<c>MyRepCollisionProfile</c>).</summary>
    public const string CollisionProfile = "PhysicsProjectile";
}
