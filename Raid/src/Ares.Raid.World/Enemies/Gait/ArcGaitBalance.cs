using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>A foot on the ground, or where one comes down.</summary>
/// <param name="Place">The place, in world centimetres.</param>
/// <param name="Normal">The way up from the ground there (unit).</param>
/// <param name="Capacity">What its leg does for the body.</param>
internal readonly record struct ArcGaitContact(Double3 Place, Double3 Normal, ArcGaitCapacity Capacity);

/// <summary>What the heights of a giant are multiplied with by the legs it stands on.</summary>
/// <param name="Reach">The most its legs reach.</param>
/// <param name="Most">The most comfortable height.</param>
/// <param name="Least">The least comfortable height.</param>
/// <param name="Panic">The height it is close to the ground at.</param>
internal readonly record struct ArcGaitReaches(double Reach, double Most, double Least, double Panic);

/// <summary>How well the feet of a giant carry its body.</summary>
/// <param name="Reaches">What its heights are multiplied with.</param>
/// <param name="Support">The share of its weight they carry.</param>
/// <param name="Drive">The share of the force to walk with they give.</param>
/// <param name="Tilt">The way up of its body where they do not stand around its middle (unit).</param>
internal readonly record struct ArcGaitBalance(ArcGaitReaches Reaches, double Support, double Drive, Double3 Tilt)
{
    // How much a body leaning over the edge of three feet is held by its own size.
    private const double EdgeHold = 0.2;

    // Two places this near to each other, squared, are the same.
    private const double Same = 1e-4;

    private const int MostFeet = 16;

    /// <summary>Works out the balance of a body.</summary>
    /// <param name="body">Its middle, in world centimetres.</param>
    /// <param name="feet">Its standing feet.</param>
    /// <param name="legs">How it is built.</param>
    /// <param name="margin">How far outside its feet its middle may be for it to stand upright.</param>
    /// <returns>The balance.</returns>
    public static ArcGaitBalance Of(Double3 body, ReadOnlySpan<ArcGaitContact> feet, ArcGaitLimbs legs, double margin)
    {
        if (feet.IsEmpty)
        {
            return new ArcGaitBalance(new ArcGaitReaches(1, 1, 1, 1), 0, 0, ArcHoverMath.Up);
        }

        (double support, double drive, ArcGaitReaches sum) = (0, 0, default);
        Span<Double3> places = stackalloc Double3[Math.Min(feet.Length, MostFeet)];
        for (int foot = 0; foot < places.Length; foot++)
        {
            ArcGaitCapacity capacity = feet[foot].Capacity;
            support += capacity.Strength;
            drive += capacity.Speed * capacity.Strength;
            sum = new ArcGaitReaches(sum.Reach + capacity.Reach, sum.Most + capacity.Most, sum.Least + capacity.Least, sum.Panic + capacity.Panic);
            places[foot] = (feet[foot].Place - body) with { Z = capacity.Most * legs.PlatformHeight };
        }

        int count = places.Length;
        double hold = support / count;
        ArcGaitReaches reaches = new(sum.Reach / count, sum.Most / count, sum.Least / count, sum.Panic / count);
        (support, drive) = (Math.Min(1, support), Math.Min(1, drive));
        Side side = new(reaches.Most * legs.PlatformHeight, legs.PlatformRadius, legs.PlatformHeight);
        Double3 tilt = count switch
        {
            1 => OnOne(places[0], side, hold, margin, ref support),
            2 => OnTwo(places, side, hold, margin, ref support),
            3 => OnThree(places, side, margin, ref support),
            _ => OnMore(places, side, hold, margin, ref support),
        };
        return new ArcGaitBalance(reaches, support, drive, tilt.Z < 0 ? -tilt : tilt);
    }

    private static Double3 OnOne(Double3 foot, Side side, double hold, double margin, ref double support)
    {
        Double3 other = side.Across(foot, hold, ref support);
        return LevelSquared(foot) < margin * margin ? ArcHoverMath.Up : Leaning(foot - other);
    }

    private static Double3 OnTwo(ReadOnlySpan<Double3> feet, Side side, double hold, double margin, ref double support)
    {
        Double3 nearest = Nearest(feet[0] with { Z = 0 }, feet[1] with { Z = 0 });
        Double3 other = side.Across(nearest, hold, ref support);
        return LevelSquared(nearest) < margin * margin ? ArcHoverMath.Up : ArcHoverMath.SafeNormal(Double3.Cross(feet[0] - other, feet[1] - other));
    }

    private static Double3 OnThree(ReadOnlySpan<Double3> feet, Side side, double margin, ref double support)
    {
        (Double3 first, Double3 second, Double3 third) = (feet[0] with { Z = 0 }, feet[1] with { Z = 0 }, feet[2] with { Z = 0 });
        if (Within(first, second, third, margin))
        {
            return ArcHoverMath.Up;
        }

        (Double3 a, Double3 b, Double3 c) = (Nearest(first, second), Nearest(second, third), Nearest(third, first));
        Double3 nearest = (a - b).LengthSquared() <= Same ? second
            : (b - c).LengthSquared() <= Same ? third
            : (c - a).LengthSquared() <= Same ? first
            : Shortest(a, b, c);
        Double3 other = side.Across(nearest, EdgeHold, ref support);
        (Double3 tilt, double highest) = (default, double.NegativeInfinity);
        for (int foot = 0; foot < 3; foot++)
        {
            Double3 from = feet[foot];
            Double3 normal = ArcHoverMath.SafeNormal(Double3.Cross(feet[(foot + 1) % 3] - from, other - from));
            double height = Double3.Dot(normal, from) / normal.Z;
            if (height > highest * side.Standard)
            {
                (tilt, highest) = (normal, height);
            }
        }

        return tilt;
    }

    private static Double3 OnMore(Span<Double3> feet, Side side, double hold, double margin, ref double support)
    {
        // Around its middle, in the order of their direction.
        feet.Sort(static (left, right) => Math.Atan2(left.X, left.Y).CompareTo(Math.Atan2(right.X, right.Y)));
        int count = feet.Length;
        int second = count <= 4 ? 1 : 2;
        int third = count <= 5 ? second + 1 : second + 2;
        for (int foot = 0; foot < (count <= 5 ? count : count - 4); foot++)
        {
            if (Within(feet[foot] with { Z = 0 }, feet[(foot + second) % count] with { Z = 0 }, feet[(foot + third) % count] with { Z = 0 }, margin))
            {
                return ArcHoverMath.Up;
            }
        }

        Double3 middle = default;
        foreach (Double3 foot in feet)
        {
            middle += foot * (1.0 / count);
        }

        return Leaning(middle - side.Across(middle with { Z = 0 }, hold, ref support));
    }

    // The way up of a body that hangs along a line.
    private static Double3 Leaning(Double3 line) => ArcHoverMath.SafeNormal(Double3.Cross(Double3.Cross(line, ArcHoverMath.Up), line));

    private static double LevelSquared(Double3 way) => (way.X * way.X) + (way.Y * way.Y);

    private static Double3 Shortest(Double3 a, Double3 b, Double3 c)
    {
        Double3 shorter = b.LengthSquared() < a.LengthSquared() ? b : a;
        return c.LengthSquared() < shorter.LengthSquared() ? c : shorter;
    }

    // The place on a line nearest to its middle.
    private static Double3 Nearest(Double3 from, Double3 to)
    {
        Double3 way = to - from;
        double squared = way.LengthSquared();
        return squared <= 0 ? from : from + (way * Math.Clamp(-Double3.Dot(from, way) / squared, 0, 1));
    }

    // Whether its middle is between three places, or this near to that.
    private static bool Within(Double3 a, Double3 b, Double3 c, double margin)
    {
        (double first, double second, double third) = (Turned(a, b), Turned(b, c), Turned(c, a));
        bool outside = (first < 0 || second < 0 || third < 0) && (first > 0 || second > 0 || third > 0);
        return !outside || Shortest(Nearest(a, b), Nearest(b, c), Nearest(c, a)).LengthSquared() < margin * margin;
    }

    private static double Turned(Double3 from, Double3 to) => (from.X * to.Y) - (from.Y * to.X);

    /// <summary>The body itself, which holds it up opposite of its feet as if it stood on something there.</summary>
    /// <param name="Height">How high it stands.</param>
    /// <param name="Radius">How far it reaches out.</param>
    /// <param name="Standard">How high it stands on whole legs.</param>
    private readonly record struct Side(double Height, double Radius, double Standard)
    {
        public Double3 Across(Double3 nearest, double hold, ref double support)
        {
            Double3 way = LevelSquared(nearest) > 1e-8 ? ArcHoverMath.SafeNormal2D(nearest) : new Double3(1, 0, 0);
            double off = nearest.Length() / Radius;
            if (off < 1)
            {
                support = Math.Min(1, support + ((1 - off) * hold));
            }

            return new Double3(-way.X * Radius, -way.Y * Radius, off < 1 ? (1 - off) * Height : 0);
        }
    }
}
