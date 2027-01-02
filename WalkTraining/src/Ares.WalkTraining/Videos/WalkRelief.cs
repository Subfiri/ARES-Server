using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;

namespace Ares.WalkTraining.Videos;

/// <summary>The ground of a map around a way, as heights evenly apart, so that it can be drawn.</summary>
/// <param name="Corner">The corner with the least X and Y.</param>
/// <param name="Apart">How far apart two heights are, in centimetres.</param>
/// <param name="Across">How many heights there are along Y for each X.</param>
/// <param name="Heights">The heights, X after X; null where there is no ground or it is too far from the way.</param>
internal sealed record WalkRelief(Vector3D Corner, double Apart, int Across, IReadOnlyList<double?> Heights)
{
    private const double Grid = 25;

    // So far beside the way it is drawn, and it is looked for from this far above the way and so far down, in centimetres.
    private const double Beside = 1500;
    private const double LookFrom = 300;
    private const double LookDown = 2500;

    // Farther from the way than its feet get, what is higher over it than this is left out: it would only hide the ARC. In centimetres too.
    private const double Near = 400;
    private const double Highest = 120;

    /// <summary>Looks at the ground around a way.</summary>
    /// <param name="world">The map.</param>
    /// <param name="way">The corners of the way.</param>
    /// <returns>Its heights.</returns>
    public static WalkRelief Around(CollisionWorld world, IReadOnlyList<Vector3D> way)
    {
        ArcSurroundings ground = new(world, 0);
        (double left, double low) = (way.Min(static corner => corner.X) - Beside, way.Min(static corner => corner.Y) - Beside);
        int along = (int)((way.Max(static corner => corner.X) + Beside - left) / Grid) + 1;
        int across = (int)((way.Max(static corner => corner.Y) + Beside - low) / Grid) + 1;
        double?[] heights = new double?[along * across];
        for (int index = 0; index < heights.Length; index++)
        {
            (int row, int column) = Math.DivRem(index, across);
            Double3 place = new(left + (row * Grid), low + (column * Grid), 0);
            (double apart, double height) = Nearest(way, place);
            if (apart < Beside && ground.Look(place with { Z = height + LookFrom }, new Double3(0, 0, -1), LookDown, out ArcSighting below) && (apart < Near || LookFrom - below.Distance < Highest))
            {
                heights[index] = height + LookFrom - below.Distance;
            }
        }

        return new WalkRelief(new Vector3D(left, low, 0), Grid, across, heights);
    }

    // How far a place is from the way, and how high the way is there.
    private static (double Apart, double Height) Nearest(IReadOnlyList<Vector3D> way, Double3 place)
    {
        (double Apart, double Height) nearest = (double.PositiveInfinity, 0);
        for (int corner = 1; corner < way.Count; corner++)
        {
            (Double3 from, Double3 to) = (Double3.From(way[corner - 1]), Double3.From(way[corner]));
            Double3 leg = (to - from) with { Z = 0 };
            double share = Math.Clamp(Double3.Dot((place - from) with { Z = 0 }, leg) / Math.Max(Double3.Dot(leg, leg), 1e-6), 0, 1);
            Double3 at = from + ((to - from) * share);
            double apart = ((place - at) with { Z = 0 }).Length();
            nearest = apart < nearest.Apart ? (apart, at.Z) : nearest;
        }

        return nearest;
    }
}
