using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract.Animations;

/// <summary>
/// Splits the segments of a curve that have weighted tangents into short ones without weights, which have the same values
/// and slopes where they meet. A curve read every step then costs no search for the place on a weighted segment.
/// </summary>
internal static class WeightedCurveSplitter
{
    // How many short segments make up a weighted one.
    private const int Pieces = 12;

    /// <summary>The keys of a curve without weighted tangents.</summary>
    /// <param name="keys">Its keys, in increasing time.</param>
    /// <param name="interpolations">How it runs from each key to the next.</param>
    /// <param name="weights">Which tangents of each key have a weight.</param>
    /// <returns>The keys.</returns>
    public static IReadOnlyList<FloatCurveKey> Split(IReadOnlyList<CurveKey> keys, IReadOnlyList<CurveInterpolation> interpolations, IReadOnlyList<byte> weights)
    {
        List<FloatCurveKey> split = [];
        for (int key = 0; key < keys.Count; key++)
        {
            CurveKey from = keys[key];
            split.Add(new FloatCurveKey(from.Time, from.Value, interpolations[key], from.ArriveTangent, from.LeaveTangent));
            if (key == keys.Count - 1 || interpolations[key] != CurveInterpolation.Cubic)
            {
                continue;
            }

            bool leaves = (weights[key] & AnimationFormats.WeightedLeaveTangent) != 0;
            bool arrives = (weights[key + 1] & AnimationFormats.WeightedArriveTangent) != 0;
            if (leaves || arrives)
            {
                split.AddRange(Between(from, keys[key + 1], leaves, arrives));
            }
        }

        return split;
    }

    private static IEnumerable<FloatCurveKey> Between(CurveKey from, CurveKey to, bool leaves, bool arrives)
    {
        double third = ((double)to.Time - from.Time) / 3;
        (double leaveTime, double leaveValue) = Handle(from.LeaveTangent, leaves ? from.LeaveWeight : null, third);
        (double arriveTime, double arriveValue) = Handle(to.ArriveTangent, arrives ? to.ArriveWeight : null, third);
        double[] times = [from.Time, from.Time + leaveTime, to.Time - arriveTime, to.Time];
        double[] values = [from.Value, from.Value + leaveValue, to.Value - arriveValue, to.Value];
        for (int piece = 1; piece < Pieces; piece++)
        {
            double share = (double)piece / Pieces;
            float slope = (float)(Rise(values, share) / Rise(times, share));
            yield return new FloatCurveKey((float)At(times, share), (float)At(values, share), CurveInterpolation.Cubic, slope, slope);
        }
    }

    // How far the point that bends a segment is from its key: as long as the weight, or a third of the segment without one.
    private static (double Time, double Value) Handle(double slope, double? weight, double third)
    {
        double time = weight is { } length ? length / Math.Sqrt(1 + (slope * slope)) : third;
        return (time, time * slope);
    }

    private static double At(double[] points, double share)
    {
        double rest = 1 - share;
        return (rest * rest * rest * points[0]) + (3 * rest * rest * share * points[1]) + (3 * rest * share * share * points[2]) + (share * share * share * points[3]);
    }

    private static double Rise(double[] points, double share)
    {
        double rest = 1 - share;
        return 3 * ((rest * rest * (points[1] - points[0])) + (2 * rest * share * (points[2] - points[1])) + (share * share * (points[3] - points[2])));
    }
}
