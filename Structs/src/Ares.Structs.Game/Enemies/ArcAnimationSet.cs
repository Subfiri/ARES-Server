using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.Enemies;

/// <summary>An animation that plays when its ARC becomes idle, alert or fights.</summary>
/// <param name="Index">Its place among the ARC's animations.</param>
/// <param name="Alertness">It plays when the ARC reaches this alertness (<see cref="ArcAiState.Alertness"/>).</param>
/// <param name="From">It plays only when the ARC comes from this alertness; null for any.</param>
/// <param name="Reverts">Whether it plays backward once the ARC leaves the alertness; otherwise it stays played.</param>
/// <param name="Restarts">Whether it plays again each time, from its start; otherwise one that is played already stays so.</param>
public sealed record ArcAlertnessAnimation(int Index, int Alertness, int? From = null, bool Reverts = false, bool Restarts = false);

/// <summary>Where an ARC's weapon is in its attack.</summary>
public enum ArcWeaponStage
{
    /// <summary>It waits, or was told to start and has not yet.</summary>
    Idle,

    /// <summary>It winds up.</summary>
    WindingUp,

    /// <summary>It is ready or fires.</summary>
    Firing,

    /// <summary>It cools down.</summary>
    CoolingDown,
}

/// <summary>An animation that plays when a weapon of its ARC winds up or cools down.</summary>
/// <param name="Index">Its place among the ARC's animations.</param>
/// <param name="CapabilityId">The weapon's capability.</param>
/// <param name="Stage">It plays when the weapon reaches this stage.</param>
public sealed record ArcWeaponAnimation(int Index, int CapabilityId, ArcWeaponStage Stage)
{
    /// <summary>
    /// It plays backward this many seconds into its stage, or when the weapon leaves that earlier; null for one that does
    /// not for either.
    /// </summary>
    public double? BackAfterSeconds { get; init; }

    /// <summary>Whether it plays backward once the weapon has fired: when it cools down, or stops before that.</summary>
    public bool BackOnceFired { get; init; }

    /// <summary>Whether it plays again each time, from its start; otherwise one that is played already stays so.</summary>
    public bool Restarts { get; init; }

    /// <summary>Whether clients are told when it started, so that it keeps time with the server.</summary>
    public bool Timed { get; init; }
}

/// <summary>
/// The animations of an ARC's class that the server tells clients to play (<see cref="ArcAnimations"/>), and what plays
/// each one. An animation that nothing here plays stays unplayed.
/// </summary>
/// <param name="Slot">Slot of its animations variable.</param>
/// <param name="Count">How many animations its class has.</param>
/// <param name="OnAlertness">The animations its alertness plays.</param>
public sealed record ArcAnimationSet(int Slot, int Count, IReadOnlyList<ArcAlertnessAnimation> OnAlertness)
{
    /// <summary>The animation that closes a rolling ARC's ball, and played backward opens it again; null for an ARC that has none.</summary>
    public int? Fold { get; init; }

    /// <summary>How long an alerted ball stays folded, in seconds, from the moment it is alerted; null for as long as it is alert.</summary>
    public double? FoldedSeconds { get; init; }

    /// <summary>The animations that open its ball for an attack; null for an ARC that does not open.</summary>
    public ArcOpening? Opening { get; init; }

    /// <summary>The sides of a rolling ARC's ball that open while it rests, none for one that stays closed; it comes to rest on one of them.</summary>
    public IReadOnlyList<ArcSide> Sides { get; init; } = [];

    /// <summary>The animations that play from the moment it spawned.</summary>
    public IReadOnlyList<int> FromSpawn { get; init; } = [];

    /// <summary>The animation that raises its gun while it shoots, and played backward lowers it again; null for an ARC that has none.</summary>
    public int? Shooting { get; init; }

    /// <summary>The animations its weapons play.</summary>
    public IReadOnlyList<ArcWeaponAnimation> OnWeapon { get; init; } = [];

    /// <summary>The animation each muzzle of a barrage plays when it fires, from its start each time, in the order of the muzzles.</summary>
    public IReadOnlyList<int> OnMuzzle { get; init; } = [];

    /// <summary>The animation that plays while it staggers, and played backward ends that; null for an ARC that has none.</summary>
    public int? Stagger { get; init; }

    /// <summary>The cover over its core that opens now and then; null for an ARC that has none.</summary>
    public ArcCoreCover? CoreCover { get; init; }

    /// <summary>The animation that plays once it has landed, and played backward when it takes off; null for an ARC that does not land.</summary>
    public int? Landed { get; init; }

    /// <summary>The animation that opens its core from the mines it lays until it takes off, and played backward closes it; null for an ARC without.</summary>
    public int? OpenCore { get; init; }

    /// <summary>The animation that opens its hatch while it is breached or leaves in a hurry, and played backward closes it; null for an ARC without.</summary>
    public int? Breached { get; init; }
}

/// <summary>The armour over a giant's core, which opens and closes again.</summary>
/// <param name="Animation">The animation that opens it, and played backward closes it.</param>
/// <param name="AttackSeconds">How long at most it is open for a shockwave or a laser of its ARC, from the moment that one starts; zero for not at all.</param>
/// <param name="WhileStunned">Whether it is open while its ARC is stunned.</param>
/// <param name="WhileShielded">Whether it is open while the shield of its ARC is up.</param>
public sealed record ArcCoreCover(int Animation, double AttackSeconds = 0, bool WhileStunned = false, bool WhileShielded = false);

/// <summary>A side of a rolling ARC's ball that opens while the ball lies on it.</summary>
/// <param name="Up">What points up then, in the ball's own axes (a unit vector across its axle).</param>
/// <param name="Animation">The animation that opens it, and played backward closes it.</param>
public sealed record ArcSide(Vector3D Up, int Animation);

/// <summary>
/// The animations that open a rolling ARC's ball: the half of its armor that faces its target opens, by whether the ball
/// lies upright or upside down. Each plays forward to open the ball and backward to close it.
/// </summary>
/// <param name="UprightAhead">Upright, with its target on the side of its body's X axis.</param>
/// <param name="UprightBehind">Upright, with its target on the other side.</param>
/// <param name="InvertedAhead">Upside down, with its target on the side away from its body's X axis.</param>
/// <param name="InvertedBehind">Upside down, with its target on the side of its body's X axis.</param>
/// <param name="Weapons">Brings out its weapon, along with any of the others.</param>
public sealed record ArcOpening(int UprightAhead, int UprightBehind, int InvertedAhead, int InvertedBehind, int Weapons)
{
    /// <summary>The animation that opens the half facing a target.</summary>
    /// <param name="upright">Whether the ball's Z axis points up.</param>
    /// <param name="alongX">Whether the target is on the side of the ball's X axis.</param>
    /// <returns>The animation's index.</returns>
    public int Facing(bool upright, bool alongX) => upright ? (alongX ? UprightAhead : UprightBehind) : alongX ? InvertedBehind : InvertedAhead;
}
