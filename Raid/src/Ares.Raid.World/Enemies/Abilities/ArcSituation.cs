using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>What an ability of an ARC knows of the ARC and its target when it is moved on.</summary>
/// <param name="Dead">Whether the ARC is a wreck.</param>
/// <param name="Health">The health of its parts now, by part id.</param>
/// <param name="InCombat">Whether its alertness is <see cref="ArcAiState.Combat"/>.</param>
/// <param name="Location">Where the ARC is, in world centimetres.</param>
public readonly record struct ArcSituation(bool Dead, IReadOnlyList<double> Health, bool InCombat, Vector3D Location)
{
    /// <summary>Whether something else the ARC does is in the ability's way, for an ability that waits for others.</summary>
    public bool Held { get; init; }

    /// <summary>What an ARC that chooses its attacks among its moves has its abilities do; null for one whose attacks start when it suits them.</summary>
    public ArcAttackChoice? Choice { get; init; }

    /// <summary>Whether an electric shock stuns it or it staggers: it is held then, has no target, and all its parts count as broken.</summary>
    public bool Stunned { get; init; }

    /// <summary>Whether its own shield is up and keeps its lasers from firing (<see cref="IArcShield.Silences"/>).</summary>
    public bool Silenced { get; init; }

    /// <summary>Whether an operator has it carried up and back, away from where its own body stands meanwhile.</summary>
    public bool Lifted { get; init; }

    /// <summary>Its target's <see cref="ArcAiState.TargetComponentName"/> component; 0 for none, and always outside combat.</summary>
    public ulong Target { get; init; }

    /// <summary>Where it takes its target to be, on the ground, in world centimetres; null without a target.</summary>
    public Vector3D? TargetLocation { get; init; }

    /// <summary>Whether its target is a lure, whose location is where to aim, and not the feet of a character.</summary>
    public bool TargetIsPoint { get; init; }

    /// <summary>Whether it sees its target. This and what follows also tell of one it does not fight, unlike <see cref="Target"/>.</summary>
    public bool TargetVisible { get; init; }

    /// <summary>How its target moved when it last saw it, in centimetres per second.</summary>
    public Vector3D TargetVelocity { get; init; }

    /// <summary>Raid clock at which it last sensed its target where it takes it to be, in seconds.</summary>
    public double SensedAt { get; init; }

    /// <summary>How far its target is, in centimetres; infinite without a target.</summary>
    public double Distance => TargetLocation is { } place ? ArcRoutes.Distance(Location, place) : double.PositiveInfinity;

    /// <summary>How far its target is as seen from above, in centimetres; infinite without a target.</summary>
    public double LevelDistance => TargetLocation is { } place ? double.Hypot(place.X - Location.X, place.Y - Location.Y) : double.PositiveInfinity;
}
