using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// How a weapon covers a piece of ground with shells (<see cref="ArcWeapon.Barrage"/>). It lays a grid over where most players
/// are, warns of each place in turn, waits, then fires one shell at each, row by row and away from itself, its muzzles in turn.
/// The aim is set before the warning: players who leave the grid are not followed. Distances are in centimetres, times in seconds.
/// </summary>
/// <param name="Area">Where the explosion of a shell reaches, and how the weapon's damage weakens there.</param>
/// <param name="HurtsOwner">Whether it hurts the ARC that fired it (<c>bServer_CanDamageInstigator</c>).</param>
/// <param name="Columns">Places in a row (<c>GridCells.X</c>).</param>
/// <param name="Rows">Rows (<c>GridCells.Y</c>).</param>
/// <param name="CellSize">From a place to the next, and from a row to the next (<c>GridCellSize</c>).</param>
/// <param name="Jitter">How far a place is off its spot at random, as a share of half a cell (<c>PositionRandomAlpha</c>).</param>
/// <param name="ClusterRadius">How near each other players are who count as together (<c>DensityClusterRadius</c>).</param>
/// <param name="CentreOffset">How far at most the middle of the grid is off the players, at random (<c>DensityCentreRandomOffset</c>).</param>
/// <param name="WarningInterval">From the warning of a place to the next (<c>TimeBetweenWindups</c>).</param>
/// <param name="WarningSeconds">From the last warning to the first shot (<c>TimeBetweenLastWindupAndFirstActivation</c>).</param>
/// <param name="ShotInterval">From a shot to the next in a row (<c>TimeBetweenShots</c>).</param>
/// <param name="RowInterval">From the last shot of a row to the next row (<c>TimeBetweenRows</c>).</param>
/// <param name="Players">Which players it fires at.</param>
public sealed record ArcBarrage(
    BlastArea Area,
    bool HurtsOwner,
    int Columns,
    int Rows,
    double CellSize,
    double Jitter,
    double ClusterRadius,
    double CentreOffset,
    double WarningInterval,
    double WarningSeconds,
    double ShotInterval,
    double RowInterval,
    ArcBarragePlayers Players);

/// <summary>
/// Which players a barrage is fired at (<c>UPlayerDensityTrackerService</c>): those up and about below its ARC, whom no cover
/// hides from ARCs, who are not indoors, and whom nothing near them or on the way hides from it. Distances are in centimetres,
/// angles in degrees, times in seconds.
/// </summary>
/// <param name="Radius">How far away they are at most (<c>TrackRadius</c>).</param>
/// <param name="MinDownDegrees">Least they are below it (<c>MinDownwardAngleDegrees</c>).</param>
/// <param name="MaxDownDegrees">Most they are (<c>MaxDownwardAngleDegrees</c>).</param>
/// <param name="Lift">How far above a player's place the lines to it start (<c>LineOfSightTargetLift</c>).</param>
/// <param name="CoverDistance">How far along such a line something hides the player (<c>CoverTraceDistance</c>).</param>
/// <param name="Interval">From a look at the players to the next (<c>EvaluationInterval</c>).</param>
/// <param name="AgainSeconds">How long a player must have been in the open (<c>RevalidationDelay</c>).</param>
public sealed record ArcBarragePlayers(
    double Radius,
    double MinDownDegrees,
    double MaxDownDegrees,
    double Lift,
    double CoverDistance,
    double Interval,
    double AgainSeconds);

/// <summary>The defaults of the scripts of a barrage, which an ARC's takes where its cooked objects set none.</summary>
public static class ArcBarrageDefaults
{
    /// <summary><c>GridCells</c>, along each side.</summary>
    public const int Cells = 5;

    /// <summary><c>GridCellSize</c>, in centimetres.</summary>
    public const double CellSize = 500;

    /// <summary><c>PositionRandomAlpha</c>.</summary>
    public const double Jitter = 0.5;

    /// <summary><c>DensityClusterRadius</c>, in centimetres.</summary>
    public const double ClusterRadius = 1500;

    /// <summary><c>DensityCentreRandomOffset</c>, in centimetres.</summary>
    public const double CentreOffset = 0;

    /// <summary><c>TimeBetweenWindups</c>, in seconds.</summary>
    public const double WarningInterval = 0.8;

    /// <summary><c>TimeBetweenLastWindupAndFirstActivation</c>, in seconds.</summary>
    public const double WarningSeconds = 1.5;

    /// <summary><c>TimeBetweenShots</c>, in seconds.</summary>
    public const double ShotInterval = 0.25;

    /// <summary><c>TimeBetweenRows</c>, in seconds: as between two shots.</summary>
    public const double RowInterval = 0;

    /// <summary>What a barrage takes from the service that finds its players.</summary>
    public static ArcBarragePlayers Players { get; } = new(20000, 0, 90, 100, 2000, 0.5, 0.5);
}
