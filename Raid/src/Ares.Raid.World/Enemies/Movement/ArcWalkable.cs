using Ares.Raid.World.Collision;
using Ares.Raid.World.Navigation;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// The ground a walking ARC of a size can walk on, and where on it one is: it slides along its edge and around standing
/// arrivals (such as landed extractors). One that came from elsewhere, such as from a jump, walks freely until it is back there.
/// </summary>
/// <param name="collision">The map's collision, or null.</param>
/// <param name="paths">The ground its size can walk on, or null when it may walk anywhere.</param>
/// <param name="radius">How wide its body is to each side, in centimetres.</param>
internal sealed class ArcWalkable(CollisionWorld? collision, IGroundPaths? paths, double radius)
{
    // How far its middle may be off the ground its size can walk on, and how far that is looked for, in centimetres.
    private const double EdgeRoom = 30;
    private const double EdgeReach = 300;

    // Where it is on that ground, which it does not walk off; null while it is somewhere else.
    private GroundSpot? _spot;

    /// <summary>Whether it may walk anywhere, because it knows no ways.</summary>
    public bool Everywhere => paths is null;

    /// <summary>The place nearest its middle on the ground its size can walk on, or null elsewhere.</summary>
    public Double3? Spot => _spot is { } spot ? Double3.From(spot.Place) : null;

    /// <summary>Whether a place is off the ground its size can walk on, such as after a jump, or on a piece of it too small to walk around on.</summary>
    /// <param name="ground">The ground below its middle.</param>
    /// <returns>True when it is; always false where it knows no ways.</returns>
    public bool Astray(Double3 ground) => paths is not null && !(Own(ground) is { } spot && paths.IsRoomy(spot.Piece));

    /// <summary>The place nearest to one on the ground its size can walk on, for an ARC that does not keep to it.</summary>
    /// <param name="ground">The place.</param>
    /// <returns>The nearest, or null when there is none near or it knows no ways.</returns>
    public Double3? Nearest(Double3 ground) => paths?.Spot(ground.ToVector3D(), EdgeReach, null) is { } spot ? Double3.From(spot.Place) : null;

    /// <summary>Forgets where it is on that ground, as when it is put somewhere or jumps.</summary>
    public void Leave() => _spot = null;

    /// <summary>Where it can stand near a place: on the piece of ground it is on or another it can walk around on, or else on any.</summary>
    /// <param name="ground">The ground below its middle.</param>
    /// <param name="place">The place, in world centimetres.</param>
    /// <param name="reach">How far from it, seen from above, in centimetres.</param>
    /// <returns>The place itself when it is on that ground, the nearest on it, or null when there is none.</returns>
    public Double3? Standable(Double3 ground, Double3 place, double reach)
    {
        if (paths is null)
        {
            return place;
        }

        GroundSpot? near = paths.Spot(place.ToVector3D(), reach, null);
        if (near is { } any && !paths.IsRoomy(any.Piece) && Own(ground) is { } own)
        {
            // Rather not onto a small piece, though it can jump free from there.
            near = paths.Spot(place.ToVector3D(), reach, own.Piece) ?? near;
        }

        if (near is not { } spot)
        {
            return null;
        }

        Double3 stand = Double3.From(spot.Place);
        return ((stand - place) with { Z = 0 }).Length() > EdgeRoom ? stand : place;
    }

    /// <summary>Whether there is ground to walk around on at a place.</summary>
    /// <param name="place">The place, in world centimetres.</param>
    /// <returns>Whether there is.</returns>
    public bool HasRoom(Double3 place) => paths?.Spot(place.ToVector3D(), EdgeRoom, null) is { } spot && paths.IsRoomy(spot.Piece);

    /// <summary>Where it gets on its way to a place.</summary>
    /// <param name="from">Where its middle is, in world centimetres.</param>
    /// <param name="to">Where its middle would be.</param>
    /// <param name="floor">The height of the ground below it.</param>
    /// <returns>The place, at the height of <paramref name="to"/>.</returns>
    public Double3 Keep(Double3 from, Double3 to, double floor)
    {
        if (paths is null)
        {
            return KeepOutOfArrivals(from, to);
        }

        Double3 kept = to;
        // Looked for at the height of that ground, which the map's collision lies a little off.
        if (paths.Spot((to with { Z = _spot?.Place.Z ?? floor }).ToVector3D(), EdgeReach, _spot?.Piece) is not { } near)
        {
            _spot = null;
        }
        else
        {
            Double3 outward = (to - Double3.From(near.Place)) with { Z = 0 };
            double off = outward.Length();
            if (off <= EdgeRoom)
            {
                _spot = near;
            }
            else if (_spot is not null)
            {
                _spot = near;
                kept = to - (outward * (1 - (EdgeRoom / off)));
            }
        }

        return KeepOutOfArrivals(from, kept);
    }

    // The ground its size can walk on where it is, if any.
    private GroundSpot? Own(Double3 ground) => _spot ?? paths?.Spot(ground.ToVector3D(), EdgeRoom, null);

    // Stops and slides it along any standing arrival (such as a landed extractor) in its way.
    private Double3 KeepOutOfArrivals(Double3 from, Double3 to)
    {
        Double3 move = (to - from) with { Z = 0 };
        double length = move.Length();
        if (collision is null || length <= 0 || collision.SweepArrivals(from.ToVector3D(), (from + move).ToVector3D(), radius, GameCollisionChannels.Minion) is not { } hit)
        {
            return to;
        }

        Double3 normal = ArcHoverMath.SafeNormal2D(Double3.From(hit.Normal));

        // Already inside, it may move away from it but not deeper; otherwise it goes up to it and slides along with the rest.
        double share = hit.StartPenetrating ? 0 : Math.Clamp(hit.Distance / length, 0, 1);
        Double3 rest = move * (1 - share);
        double into = Double3.Dot(rest, normal);
        return (from + (move * share) + (into < 0 ? rest - (normal * into) : rest)) with { Z = to.Z };
    }
}
