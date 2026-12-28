using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Inventory;

/// <summary>
/// A mine raiders put down (<c>BP_WItem_DeployableJumpMine_Base</c>), as clients know it: a world item with an interaction
/// that disarms it. A client counts the time until it is armed itself, and shows by itself what the calls and the reason of
/// its end are for.
/// </summary>
public static class JumpMines
{
    /// <summary>Class whose replication layout a mine uses: the parent of every mine.</summary>
    public const string ActorClass = ClassPaths.BpWItemDeployableJumpMineBaseC;

    /// <summary>The call that a mine was set off: its light changes.</summary>
    public const string TargetFound = FunctionNames.ReplicateToClient;

    /// <summary>The call that a mine is destroyed, and why.</summary>
    public const string Destroy = FunctionNames.MulticastDestroyReason;

    /// <summary>Why a mine that burst is destroyed (<c>EWorldItemTriggerTypes</c>): <c>Manual</c>, its own trigger.</summary>
    public const ulong Burst = 2;

    /// <summary>Why a mine the server took away is destroyed: <c>NUM_TYPES</c>, for no trigger.</summary>
    public const ulong TakenAway = 5;

    /// <summary>Name of the interaction that disarms a mine.</summary>
    public const string DisarmInteraction = "StandardInteractionComponent";

    /// <summary>Class of the interaction.</summary>
    public const string InteractionClass = ClassPaths.StandardInteractionComponent;

    /// <summary>How far above a mine, along its up axis, its interaction is, in centimetres.</summary>
    public const double InteractionHeight = 15;

    /// <summary>Name of the mesh the interaction is attached to.</summary>
    public const string Mesh = "Mesh";

    /// <summary>Class of the mesh.</summary>
    public const string MeshClass = ClassPaths.StaticMeshComponent;

    /// <summary>Collision a mine replicates (<c>MyRepCollisionEnabled</c>): query and physics.</summary>
    public const ulong CollisionEnabled = 3;

    /// <summary>The collision profile of a mine that jumped (<c>MyRepCollisionProfile</c>).</summary>
    public const string FlyingCollisionProfile = "PhysicsProjectile";

    /// <summary>Seconds between two movements of a mine that jumped.</summary>
    public const double MovementInterval = 0.1;
}
