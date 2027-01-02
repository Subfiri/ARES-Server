using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;

namespace Ares.WalkTraining.Places;

/// <summary>What is measured of ground that an ARC of the Leaper's size walks over.</summary>
public enum GroundMeasure
{
    /// <summary>How steep it is along the way, over the length of its body, in degrees.</summary>
    Along,

    /// <summary>How steep it is across the way, from foot to foot, in degrees.</summary>
    Across,

    /// <summary>The highest edge that a foot meets within a step, up or down, in centimetres: what rises more than the ground around it does.</summary>
    Edge,

    /// <summary>How far apart in height the four places are where its feet would stand, in centimetres.</summary>
    Feet,

    /// <summary>The deepest gap within a step, no longer than what it can step over, in centimetres.</summary>
    Depth,

    /// <summary>How long that gap is along the way, in centimetres; 0 where there is none.</summary>
    Gap,

    /// <summary>How much room there is between walls, in centimetres. Less is harder.</summary>
    Room,
}

/// <summary>A place on a way, and how hard it is to walk over.</summary>
/// <param name="At">How far along the way, in centimetres.</param>
/// <param name="Values">What was measured, by <see cref="GroundMeasure"/>.</param>
public sealed record GroundSpotHardness(double At, IReadOnlyList<double> Values);

/// <summary>Measures how hard ground is to walk over.</summary>
internal static class GroundSurvey
{
    // The distance between two measured places along the way, in centimetres.
    private const double Grid = 25;

    // How far the feet stand from the middle of the way, and from the middle of the body along it: about as the Leaper stands.
    private const int FeetAlong = 12;
    private const double FeetAside = 300;

    // What is this far above or below the middle of the way is no place for a foot, in centimetres: a leg reaches not even twice as far down.
    private const double Reachable = 250;

    // A place is measured every metre; what counts is what a step of four metres around it holds.
    private const int Every = 4;
    private const int HalfStep = 8;

    // A gap is at most so long that its feet can stand on both sides of it, and at least this deep, in centimetres.
    private const int LongestGap = 12;
    private const double LeastGap = 15;

    // The ground is looked for from this far above the way, and so far down. Walls are looked for this high over the ground, and so far to both sides.
    private const double LookFrom = 200;
    private const double LookDown = 1000;
    private const double WallHeight = 120;
    private const double WallReach = 1500;

    private static readonly double[] s_lanes = [-FeetAside, -FeetAside / 2, 0, FeetAside / 2, FeetAside];

    /// <summary>Measures a way.</summary>
    /// <param name="ground">What it leads over.</param>
    /// <param name="way">Its corners.</param>
    /// <returns>The places along it.</returns>
    public static IReadOnlyList<GroundSpotHardness> Measure(ArcSurroundings ground, IReadOnlyList<Vector3D> way)
    {
        List<double[]> heights = [];
        List<double> rooms = [];
        for (int corner = 1; corner < way.Count; corner++)
        {
            (Double3 from, Double3 to) = (Double3.From(way[corner - 1]), Double3.From(way[corner]));
            Double3 ahead = ArcHoverMath.SafeNormal2D(to - from);
            Double3 right = Double3.Cross(ArcHoverMath.Up, ahead);
            double length = (to - from).Length();
            for (double at = 0; at < length; at += Grid)
            {
                Double3 place = from + ((to - from) * (at / length));
                double middle = HeightAt(ground, place) ?? place.Z;
                heights.Add([.. s_lanes.Select(lane => Foothold(ground, place, right * lane, middle))]);
                rooms.Add(heights.Count % Every == 1 ? Room(ground, place with { Z = middle + WallHeight }, right) : 0);
            }
        }

        List<GroundSpotHardness> spots = [];
        for (int index = 0; index + (2 * HalfStep) + LongestGap < heights.Count; index += Every)
        {
            spots.Add(new GroundSpotHardness((index + HalfStep) * Grid, At(heights, rooms, index + HalfStep, index)));
        }

        return spots;
    }

    private static double[] At(List<double[]> heights, List<double> rooms, int middle, int from)
    {
        double[] values = new double[Enum.GetValues<GroundMeasure>().Length];
        int back = Math.Max(0, middle - (FeetAlong / 2));
        int front = Math.Min(heights.Count - 1, middle + (FeetAlong / 2));
        values[(int)GroundMeasure.Along] = Degrees(Math.Abs(Inner(front) - Inner(back)) / ((front - back) * Grid));
        values[(int)GroundMeasure.Across] = Degrees(Math.Abs(heights[middle][^1] - heights[middle][0]) / (2 * FeetAside));
        (int hind, int fore) = (Math.Max(0, middle - FeetAlong), Math.Min(heights.Count - 1, middle + FeetAlong));
        double[] feet = [heights[hind][0], heights[hind][^1], heights[fore][0], heights[fore][^1]];
        values[(int)GroundMeasure.Feet] = feet.Max() - feet.Min();
        for (int index = Math.Max(from, 1); index < from + (2 * HalfStep); index++)
        {
            for (int lane = 0; lane < s_lanes.Length; lane++)
            {
                // Beyond what the ground does right before and after it.
                double step = Rise(index, lane);
                double around = (Rise(index - 1, lane) + Rise(Math.Min(index + 1, heights.Count - 2), lane)) / 2;
                values[(int)GroundMeasure.Edge] = Math.Max(values[(int)GroundMeasure.Edge], Math.Min(Math.Abs(step - around), Math.Abs(step)));

                // How far down it is between two places a step apart.
                for (int length = 2; length <= LongestGap; length++)
                {
                    double rim = Math.Min(heights[index - 1][lane], heights[index - 1 + length][lane]);
                    double floor = Enumerable.Range(index, length - 1).Max(inside => heights[inside][lane]);
                    if (rim - floor > Math.Max(values[(int)GroundMeasure.Depth], LeastGap))
                    {
                        (values[(int)GroundMeasure.Depth], values[(int)GroundMeasure.Gap]) = (rim - floor, (length - 1) * Grid);
                    }
                }
            }
        }

        values[(int)GroundMeasure.Room] = rooms[from];
        return values;

        double Inner(int index) => (heights[index][1] + heights[index][2] + heights[index][3]) / 3;

        double Rise(int index, int lane) => heights[index + 1][lane] - heights[index][lane];
    }

    private static double Degrees(double slope) => Math.Atan(slope) * 180 / Math.PI;

    // The height where a foot beside the way stands. A wall or a drop beside the way is nothing to stand on: the foot stays nearer to the middle.
    private static double Foothold(ArcSurroundings ground, Double3 place, Double3 aside, double middle)
    {
        for (double share = 1; share > 0; share -= 0.25)
        {
            if (HeightAt(ground, place + (aside * share)) is { } height && Math.Abs(height - middle) <= Reachable)
            {
                return height;
            }
        }

        return middle;
    }

    private static double? HeightAt(ArcSurroundings ground, Double3 place) =>
        ground.Look(place with { Z = place.Z + LookFrom }, new Double3(0, 0, -1), LookDown, out ArcSighting below) ? place.Z + LookFrom - below.Distance : null;

    private static double Room(ArcSurroundings ground, Double3 place, Double3 right)
    {
        return Side(right) + Side(-right);

        double Side(Double3 way) => ground.Look(place, way, WallReach, out ArcSighting wall) ? wall.Distance : WallReach;
    }
}
