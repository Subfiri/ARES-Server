using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>The horizontal speed a body continues with where the client's reports take it over.</summary>
public static class ReportedSpeed
{
    // How much a speed can change from one report to the next: this share of the faster one, and what rounding the three
    // positions adds. A report that comes twice, or one that makes up for it, changes it more.
    private const double SteadyShare = 0.35;

    // The most a tick changes the speed by, in world units per second: about what a hard landing takes from a character. The
    // rest of a greater difference follows on the next ticks, so other players see no jump in it.
    private const double MostChange = 150;

    /// <summary>
    /// The velocity closest to a body's own that fits the reported positions, give or take half a step of their grid, which is
    /// about what rounding them does to a speed. A body keeps its own velocity where that fits, where a report is missing and
    /// where the last three do not follow evenly on each other. A great difference is made up for over several ticks.
    /// </summary>
    /// <param name="own">The body's velocity; its vertical part stays.</param>
    /// <param name="earlier">The position reported two ticks before the last one.</param>
    /// <param name="before">The position reported a tick before the last one.</param>
    /// <param name="last">The last reported position.</param>
    /// <param name="step">One step of the positions' grid.</param>
    /// <param name="reach">The highest speed the character's movement reaches; the result is no faster, unless the body already was.</param>
    /// <returns>The velocity.</returns>
    public static Vector3D Follow(Vector3D own, Vector3D? earlier, Vector3D? before, Vector3D last, double step, double reach)
    {
        if (!double.IsFinite(step) || step < 0 || !double.IsFinite(reach) || reach < 0
            || earlier is not { } first || before is not { } second
            || !double.IsFinite(first.X) || !double.IsFinite(first.Y)
            || !double.IsFinite(second.X) || !double.IsFinite(second.Y)
            || !double.IsFinite(last.X) || !double.IsFinite(last.Y))
        {
            return own;
        }

        (double x, double y) = (last.X - second.X, last.Y - second.Y);
        (double previousX, double previousY) = (second.X - first.X, second.Y - first.Y);
        double change = Length(x - previousX, y - previousY);
        if (change > (SteadyShare * Math.Max(Length(x, y), Length(previousX, previousY))) + (2 * step))
        {
            return own;
        }

        const double Seconds = PawnBlackboard.TickSeconds;
        double rounding = step / 2;
        Vector3D followed = own with
        {
            X = Math.Clamp(own.X, (x - rounding) / Seconds, (x + rounding) / Seconds),
            Y = Math.Clamp(own.Y, (y - rounding) / Seconds, (y + rounding) / Seconds),
        };
        double speed = Length(followed.X, followed.Y);
        double most = Math.Max(reach, Length(own.X, own.Y));
        followed = speed <= most ? followed : followed with { X = followed.X * most / speed, Y = followed.Y * most / speed };
        double share = MostChange / Math.Max(MostChange, Length(followed.X - own.X, followed.Y - own.Y));
        return own with { X = own.X + ((followed.X - own.X) * share), Y = own.Y + ((followed.Y - own.Y) * share) };
    }

    private static double Length(double x, double y) => Math.Sqrt((x * x) + (y * y));
}
