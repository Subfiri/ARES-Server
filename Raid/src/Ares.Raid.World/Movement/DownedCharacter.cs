using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>The character's vital status as the movement reads it.</summary>
public enum VitalStatus : byte
{
    /// <summary>Alive and not downed.</summary>
    Alive = 0,

    /// <summary>Downed (down but not out, <c>GameplayEffect.DBNOStatus</c>).</summary>
    Downed = 1,

    /// <summary>Dead: the character stays where its death or downed node left it and can no longer move or turn.</summary>
    Dead = 2,
}

/// <summary>
/// What the character's vitals tell its movement on a tick: whether it is downed or dead and, when it goes down, the hit
/// that picks its death animation.
/// </summary>
/// <param name="Status">The vital status.</param>
/// <param name="LatestDamage">The latest hit the character took, or null when none is known.</param>
/// <param name="KilledByFall">Whether a fall downed or killed the character.</param>
/// <param name="Immobilized">Whether a knockout, revive or defibrillator holds the downed character in place.</param>
public readonly record struct VitalInput(VitalStatus Status, DamageTaken? LatestDamage = null, bool KilledByFall = false, bool Immobilized = false)
{
    /// <summary>An alive character.</summary>
    public static VitalInput Alive { get; } = new(VitalStatus.Alive);
}

/// <summary>Which of the two nodes holds a downed character.</summary>
public enum DownedStage : byte
{
    /// <summary>The death node plays its animation.</summary>
    Dying = 0,

    /// <summary>The downed node: going down, crawling, standing up.</summary>
    Downed = 1,
}

/// <summary>The death and downed nodes' state, from the tick the character goes down to the tick it has stood up.</summary>
public sealed record DownedCharacter
{
    /// <summary>The node holding the character.</summary>
    public DownedStage Stage { get; init; }

    /// <summary>The tick the character went down.</summary>
    public uint DownedAt { get; init; }

    /// <summary>The first tick of the current node.</summary>
    public uint StageStart { get; init; }

    /// <summary>The death node's animation.</summary>
    public DeathClipState Clip { get; init; }

    /// <summary>Whether the death node's animation has finished.</summary>
    public bool ClipFinished { get; init; }

    /// <summary>The downed node's own state.</summary>
    public DownedState Node { get; init; }

    /// <summary>The crawl's own horizontal velocity, which its next step continues from.</summary>
    public Vector3D NodeVelocity { get; init; }

    /// <summary>The facing the transition into the current node blends from, in radians.</summary>
    public double BlendFrom { get; init; }

    /// <summary>Ticks the transition into the current node blends the facing over.</summary>
    public int BlendTicks { get; init; }

    /// <summary>The facing after the tick, in radians.</summary>
    public double Facing { get; init; }

    /// <summary>The control heading a dead character keeps, or null while it can still turn.</summary>
    public double? FrozenYaw { get; init; }

    /// <summary>The graph tags (<see cref="GraphStateFlags.DownedFrozen"/>) as they were when the character went down.</summary>
    public ulong FrozenFlags { get; init; }

    /// <summary>The graph tags the node holds after the tick.</summary>
    public ulong Tags { get; init; }

    /// <summary>Whether the node treats the character as off the ground (rough movement mode air).</summary>
    public bool InAir { get; init; }

    /// <summary>Whether the character lies on the crouched capsule.</summary>
    public bool Crouched { get; init; }

    /// <summary>Whether the movement state shows the death node's animation flag (<see cref="PawnBlackboard.UnknownDeathClipMovementFlag"/>).</summary>
    public bool ClipFlag { get; init; }

    /// <summary>The downed node's slope input scalar, one on level ground.</summary>
    public double SlopeScalar { get; init; } = 1;

    /// <summary>The downed node's current maximum crawl speed.</summary>
    public double MaxSpeed { get; init; } = DownedMovementParameters.CrawlSpeed;

    /// <summary>The eight-way direction the crawl moves in.</summary>
    public InputDirection Direction { get; init; }

    /// <summary>The eight-way direction of the player's movement input, which the action layer shows.</summary>
    public InputDirection InputDirection { get; init; }

    /// <summary>The strength of the player's movement input, from 0 to 1, which the action layer shows.</summary>
    public double InputStrength { get; init; }

    /// <summary>Whether the character has been on the ground in the downed node: only a fall from there on is measured.</summary>
    public bool Lies { get; init; }

    /// <summary>
    /// The heavy landing of the latest fall the character took in the downed node, until it leaves the ground again; null
    /// without one. A fall that began before, such as one the character was downed in, is not measured. The landing's own
    /// animation is not simulated.
    /// </summary>
    public HeavyLandingState? Fell { get; init; }

    /// <summary>Whether the character went down again while it stood up: the death node takes over on the next tick.</summary>
    public bool DiedAgain { get; init; }

    /// <summary>Whether the character has stood up: ground movement takes over on the next tick.</summary>
    public bool Exited { get; init; }
}
