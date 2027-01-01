using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>What the body of a giant touches with the balls it feels around itself with.</summary>
/// <param name="feelers">The balls.</param>
/// <param name="collision">The map's collision, or null for level ground.</param>
internal sealed class ArcGaitFeel(IReadOnlyList<ArcGaitFeeler> feelers, CollisionWorld? collision)
{
    // How much more the way from what it touches to its middle counts than the way that faces.
    private const double MiddleShare = 2;

    /// <summary>The highest place it touches, or null while it touches nothing.</summary>
    public double? Highest { get; private set; }

    /// <summary>The way off what it touches (unit), or default.</summary>
    public Double3 Away { get; private set; }

    /// <summary>Feels around for the next step.</summary>
    /// <param name="body">Its middle.</param>
    /// <param name="turn">How it is turned.</param>
    /// <param name="bottom">The height of level ground without a map.</param>
    public void Look(Double3 body, Quaternion turn, double bottom)
    {
        (double? highest, Double3 away) = (null, default);
        foreach (ArcGaitFeeler feeler in feelers)
        {
            Double3 from = body + ArcHoverMath.Rotate(turn, Double3.From(feeler.From));
            Double3 to = body + ArcHoverMath.Rotate(turn, Double3.From(feeler.To));
            if (Touch(from, to, feeler.Radius, bottom) is not { } touch)
            {
                continue;
            }

            highest = Math.Max(highest ?? double.NegativeInfinity, touch.Place.Z);
            away += touch.Normal + (ArcHoverMath.SafeNormal(body - touch.Place) * MiddleShare);
        }

        (Highest, Away) = (highest, ArcHoverMath.SafeNormal(away));
    }

    private (Double3 Place, Double3 Normal)? Touch(Double3 from, Double3 to, double radius, double bottom)
    {
        if (collision is not null)
        {
            return collision.SweepSphere(from.ToVector3D(), to.ToVector3D(), radius, GameCollisionChannels.Minion, CollisionComplexity.Simple) is { } hit
                ? (Double3.From(hit.Point), Double3.From(hit.Normal))
                : null;
        }

        Double3 lowest = from.Z < to.Z ? from : to;
        return lowest.Z - radius < bottom ? (lowest with { Z = bottom }, ArcHoverMath.Up) : null;
    }
}
