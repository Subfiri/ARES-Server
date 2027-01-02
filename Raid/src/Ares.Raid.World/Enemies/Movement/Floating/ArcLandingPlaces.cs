using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>
/// The places an ARC that floats goes to and lands on. It draws them around where it is: somewhere above the ground, or an
/// open piece of ground that is flat enough to stand on.
/// </summary>
/// <param name="profile">How it moves.</param>
/// <param name="collision">The map's collision, or null for none.</param>
/// <param name="random">What draws them.</param>
internal sealed class ArcLandingPlaces(ArcFloatingProfile profile, CollisionWorld? collision, Random random)
{
    // How far above a place its ground is looked for from, and how far down, in centimetres.
    private const double Above = 4000;
    private const double Depth = 24000;

    // How far apart the points are at which the ground around a landing place is measured, in centimetres.
    private const double Spacing = 250;

    private static readonly PlacementFlags s_solid = CollisionChannelMask.Of(GameCollisionChannels.Minion);

    /// <summary>A circle it goes nowhere within, as seen from above: below a ship, whose hull would be its ground. Null for none.</summary>
    public (Double3 Middle, double Radius)? Away { get; set; }

    /// <summary>A place to float to.</summary>
    /// <param name="from">Where the ARC is.</param>
    /// <param name="around">The middle of where it is drawn.</param>
    /// <param name="radius">How far from there it is at most, as seen from above, in centimetres.</param>
    /// <param name="toward">The way it is from there, in radians; null for any.</param>
    /// <param name="halfAngle">How far beside that, in radians.</param>
    /// <returns>The place, which it can fly to in a straight line; null when the one it drew is none.</returns>
    public Double3? Draw(Double3 from, Double3 around, double radius, double? toward = null, double halfAngle = 0)
    {
        double angle = toward is { } way ? way + (((2 * random.NextDouble()) - 1) * halfAngle) : random.NextDouble() * Math.Tau;
        double distance = radius * Math.Sqrt(random.NextDouble());
        double height = ArcHoverMath.Lerp(profile.Roam.MinHeight, profile.Roam.MaxHeight, random.NextDouble());
        Double3 place = around + new Double3(Math.Cos(angle) * distance, Math.Sin(angle) * distance, 0);
        return !Within(place.X, place.Y) && GroundAt(place.X, place.Y, from.Z) is { } ground && place with { Z = ground + height } is var goal && Free(from, goal) ? goal : null;
    }

    /// <summary>A place to land on: its ground is flat all around and under the open sky, and the ARC can fly above it in a straight line.</summary>
    /// <param name="from">Where the ARC is.</param>
    /// <param name="radius">How far from there it is at most, in centimetres.</param>
    /// <returns>The ground there and where the ARC comes down from; null when the one it drew is none.</returns>
    public (Double3 Ground, Double3 Above)? DrawLanding(Double3 from, double radius)
    {
        double angle = random.NextDouble() * Math.Tau;
        double distance = radius * Math.Sqrt(random.NextDouble());
        (double x, double y) = (from.X + (Math.Cos(angle) * distance), from.Y + (Math.Sin(angle) * distance));
        if (Within(x, y) || GroundAt(x, y, from.Z) is not { } ground || !IsFlat(x, y, ground, from.Z))
        {
            return null;
        }

        Double3 place = new(x, y, ground);
        Double3 above = place with { Z = ground + profile.Roam.MinHeight };
        return Free(from, above) && Free(above, place with { Z = ground + profile.StandHeight + (profile.BodyRadius / 2) }) ? (place, above) : null;
    }

    private bool Within(double x, double y) => Away is { } away && double.Hypot(x - away.Middle.X, y - away.Middle.Y) < away.Radius;

    // The height of the highest ground or roof at a place, for an ARC at a height; null where the map has no ground.
    private double? GroundAt(double x, double y, double height) => collision is null ? height - profile.Roam.MinHeight : collision.GroundHeight(x, y, height + Above, Depth, s_solid);

    private bool IsFlat(double x, double y, double ground, double height)
    {
        double open = profile.Landing.OpenRadius;
        for (double across = -open; across <= open; across += Spacing)
        {
            for (double along = -open; along <= open; along += Spacing)
            {
                bool inside = (across * across) + (along * along) <= open * open;
                if (inside && !(Math.Abs((GroundAt(x + across, y + along, height) ?? double.NegativeInfinity) - ground) <= profile.Landing.MaxStep))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Whether the ARC can fly from one place to another in a straight line.</summary>
    /// <param name="from">The first place.</param>
    /// <param name="to">The other.</param>
    /// <returns>Whether nothing is in its way.</returns>
    public bool Free(Double3 from, Double3 to)
    {
        Double3 middle = ArcHoverMath.Up * profile.MiddleHeight;
        return collision?.SweepSphere((from + middle).ToVector3D(), (to + middle).ToVector3D(), profile.BodyRadius, s_solid) is null;
    }
}
