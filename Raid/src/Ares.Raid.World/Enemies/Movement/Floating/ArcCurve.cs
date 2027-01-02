using Ares.Common.Game.Enemies;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>A smooth curve through points with a slope each, as an ARC's height follows while it lands and takes off.</summary>
internal static class ArcCurve
{
    /// <summary>The curve at a time; before its first point and after its last it stays where they are.</summary>
    /// <param name="points">Its points, in the order of their times.</param>
    /// <param name="seconds">The time, in seconds.</param>
    /// <returns>The value.</returns>
    public static double At(IReadOnlyList<ArcCurvePoint> points, double seconds)
    {
        if (seconds <= points[0].Seconds)
        {
            return points[0].Value;
        }

        for (int index = 1; index < points.Count; index++)
        {
            (ArcCurvePoint from, ArcCurvePoint to) = (points[index - 1], points[index]);
            if (seconds >= to.Seconds)
            {
                continue;
            }

            double length = to.Seconds - from.Seconds;
            double share = (seconds - from.Seconds) / length;
            double squared = share * share;
            double cubed = squared * share;
            return (((2 * cubed) - (3 * squared) + 1) * from.Value) + ((cubed - (2 * squared) + share) * length * from.Tangent)
                + (((3 * squared) - (2 * cubed)) * to.Value) + ((cubed - squared) * length * to.Tangent);
        }

        return points[^1].Value;
    }
}
