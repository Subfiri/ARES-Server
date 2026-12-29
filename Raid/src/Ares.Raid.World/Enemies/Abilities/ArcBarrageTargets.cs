using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// Whom an ARC's barrage is fired at (<see cref="ArcBarragePlayers"/>): the most players who are together, of those below it
/// in the open. It looks at them every so often, and one it could not fire at counts again only after a while.
/// </summary>
/// <param name="barrage">The barrage (game data).</param>
/// <param name="body">The size of a player.</param>
internal sealed class ArcBarrageTargets(ArcBarrage barrage, ArcTargetBody body)
{
    // A place counts as indoors when nearly all the spots this far around it have something above them, in centimetres.
    private const double RoofReach = 200;
    private const double RoofShare = 0.9;
    private static readonly double[] s_spots = [-RoofReach, 0, RoofReach];

    // An update this little before a look is due counts.
    private const double TimeTolerance = 0.005;

    // The line to the ARC ends this far from it, so that what holds it is not in the way, in centimetres.
    private const double EndGap = 500;

    private readonly Dictionary<ulong, double> _rejectedAt = [];
    private double _nextLook = double.NegativeInfinity;

    /// <summary>The middle of the players it would fire at now, at the height of their bodies; null for none.</summary>
    public Vector3D? Middle { get; private set; }

    /// <summary>Looks at the players when that is due.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="from">Where the ARC is, in world centimetres.</param>
    /// <param name="players">The raid's players.</param>
    /// <param name="collision">The map's collision, or null.</param>
    public void Update(double now, Vector3D from, IReadOnlyList<ArcSensedPlayer> players, CollisionWorld? collision)
    {
        if (now < _nextLook - TimeTolerance)
        {
            return;
        }

        _nextLook = now + barrage.Players.Interval;
        List<Double3> open = [];
        foreach (ArcSensedPlayer player in players)
        {
            Double3 middle = Double3.From(player.Location) + (ArcHoverMath.Up * body.MiddleHeight);
            if (!IsOpen(player, middle, Double3.From(from), collision))
            {
                _rejectedAt[player.Target] = now;
            }
            else if (now - _rejectedAt.GetValueOrDefault(player.Target, double.NegativeInfinity) >= barrage.Players.AgainSeconds - TimeTolerance)
            {
                open.Add(middle);
            }
        }

        Middle = Densest(open, Double3.From(from));
    }

    // Whether it can fire at a player where they are.
    private bool IsOpen(ArcSensedPlayer player, Double3 middle, Double3 from, CollisionWorld? collision)
    {
        Double3 way = middle - from;
        double down = Math.Atan2(-way.Z, double.Hypot(way.X, way.Y)) * 180 / Math.PI;
        return player is { Perceivable: true, Cloaked: false } && way.Length() <= barrage.Players.Radius && down >= barrage.Players.MinDownDegrees && down <= barrage.Players.MaxDownDegrees
            && (collision is null || (!IsIndoors(middle, from.Z - middle.Z, collision) && IsClear(middle + (ArcHoverMath.Up * barrage.Players.Lift), from, collision)));
    }

    // Whether nothing is on the line from a player to the ARC.
    private static bool IsClear(Double3 player, Double3 from, CollisionWorld collision)
    {
        Double3 way = from - player;
        double length = way.Length() - EndGap;
        return length <= 0 || collision.Raycast(player.ToVector3D(), way.ToVector3(), length, GameCollisionChannels.AiVisibility, CollisionComplexity.Simple) is null;
    }

    // Whether something is above a place and nearly all around it, up to the height the ARC is at.
    private static bool IsIndoors(Double3 place, double height, CollisionWorld collision)
    {
        int covered = s_spots.Sum(x => s_spots.Count(y => collision.Raycast((place + new Double3(x, y, 0)).ToVector3D(), Vector3.UnitZ, height, GameCollisionChannels.AiVisibility,
            CollisionComplexity.Simple) is not null));
        return covered >= RoofShare * s_spots.Length * s_spots.Length;
    }

    // The middle of the players around the one with the most others near them; of several, of the one nearest to the ARC.
    private Vector3D? Densest(List<Double3> players, Double3 from)
    {
        (int Count, double Distance, Double3 Middle) best = default;
        foreach (Double3 player in players)
        {
            Double3[] together = [.. players.Where(other => (other - player).Length() <= barrage.ClusterRadius)];
            double distance = (player - from).Length();
            if (together.Length > best.Count || (together.Length == best.Count && distance < best.Distance))
            {
                best = (together.Length, distance, together.Aggregate(default(Double3), static (sum, other) => sum + other) * (1.0 / together.Length));
            }
        }

        return best.Count == 0 ? null : best.Middle.ToVector3D();
    }
}
