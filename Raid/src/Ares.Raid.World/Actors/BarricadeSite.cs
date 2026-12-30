using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>
/// Finds where a raider puts a barricade up: like any item that is put down (<see cref="DeployPlacement"/>), but one next to
/// another lines up with it, and it goes neither on another nor into an ARC nor where there is no ground on both sides of it.
/// </summary>
/// <param name="collision">The raid's collision.</param>
/// <param name="barricade">What is put up.</param>
/// <param name="standing">The barricades that stand.</param>
/// <param name="characters">Middles of the characters that stand up near the place.</param>
/// <param name="arcs">Whether an ARC is in a box on what stands at a place.</param>
internal sealed class BarricadeSite(CollisionWorld collision, BarricadeDefinition barricade, IReadOnlyList<RaidBarricade> standing, IEnumerable<Vector3D> characters,
    Func<DeployPlacement, LocalBox, bool> arcs)
{
    private BarricadeFit Fit => barricade.Fit;

    /// <summary>The place a raider aims at.</summary>
    /// <param name="eyes">Where the raider looks from.</param>
    /// <param name="aim">Where the raider looks to.</param>
    /// <returns>The place, or null when no barricade can be put up there.</returns>
    public DeployPlacement? Find(Vector3D eyes, Rotator aim)
    {
        double range = barricade.Placement.Range;
        if (DeployPlacement.Aimed(collision, eyes, aim, barricade.Placement) is not { } aimed)
        {
            return null;
        }

        DeployPlacement? inLine = LinedUp(aimed.Place) is { } snapped && Fits(snapped, eyes, range) ? snapped : null;
        DeployPlacement place = inLine ?? aimed.Place;
        return (inLine is not null || (!BlockedSurface(aimed.Surface) && Fits(place, eyes, range))) && !arcs(place, Fit.Room)
            && (aimed.Ahead || place.Seen(collision, eyes, Fit.Height))
            ? place
            : null;
    }

    /// <summary>Whether the barricade can still go where the raider began to put it up; they may have moved a little farther away.</summary>
    /// <param name="place">The place found when they began.</param>
    /// <param name="eyes">Where the raider looks from now.</param>
    /// <returns>Whether it can.</returns>
    public bool StillAllowed(DeployPlacement place, Vector3D eyes) =>
        SurfaceAllowed(place) && Fits(place, eyes, barricade.Placement.Range + DeployPlacementRules.WhileDeployingLeeway) && !arcs(place, Fit.Room);

    // Rejects surfaces belonging to player-placed objects, raid arrivals (capsules/extractors), and lifts.
    private bool BlockedSurface(CollisionHit hit) => collision.IsRaised(hit) || collision.IsArrival(hit) || collision.IsLift(hit);

    // Re-verifies the ground directly beneath a pending placement so arrivals or lifts moving underneath cancel cleanly.
    private bool SurfaceAllowed(DeployPlacement place)
    {
        Double3 origin = Double3.From(place.Location);
        Double3 up = Double3.From(place.Rotation.Rotate(new Vector3D(0, 0, 1)));
        CollisionHit? ground = DeployPlacement.Trace(collision, origin + (up * 10), origin - (up * 10), CollisionComplexity.Simple);
        return ground is null || (!BlockedSurface(ground.Value) && DeployPlacement.SlopeAllowed(barricade.Placement, ground.Value.Normal.Z));
    }

    // In reach, with room above it, no character on it and ground on both sides.
    private bool Fits(DeployPlacement place, Vector3D eyes, double range)
    {
        return place.Free(collision, eyes, range, Fit.Height, characters) && Ground(Fit.LedgeDistance) && Ground(-Fit.LedgeDistance);

        bool Ground(double ahead)
        {
            Double3 above = At(place, Fit.Room.Middle with { X = Fit.Room.Middle.X + ahead });
            return DeployPlacement.Trace(collision, above, above - new Double3(0, 0, Fit.Room.HalfSize.Z + Barricades.LedgeDepth), CollisionComplexity.Simple) is not null;
        }
    }

    // The place next to the nearest barricade it touches: the socket of that one nearest to it and its own nearest to that meet.
    // Null when it touches none, or when there is no floor there to stand on.
    private DeployPlacement? LinedUp(DeployPlacement place)
    {
        Double3 aimed = Double3.From(place.Location);
        if (Fit.Sockets.IsEmpty || standing.Where(other => Touches(place, Fit.Room, new DeployPlacement(other.Location, other.Rotation), other.Barricade.Fit.Reach))
            .MinBy(other => (Double3.From(other.Location) - aimed).Length()) is not { } nearest)
        {
            return null;
        }

        Double3 theirs = Nearest(new DeployPlacement(nearest.Location, nearest.Rotation), nearest.Barricade.Fit, aimed);
        Double3 beside = aimed + (theirs - Nearest(place, Fit, theirs));
        CollisionHit? floor = DeployPlacement.Trace(collision, beside + new Double3(0, 0, Barricades.FloorAbove), beside - new Double3(0, 0, Barricades.FloorBelow), CollisionComplexity.Complex);
        return floor is { } found && !BlockedSurface(found) && DeployPlacement.SlopeAllowed(barricade.Placement, found.Normal.Z)
            ? place with { Location = found.Point }
            : null;
    }

    private static Double3 Nearest(DeployPlacement place, BarricadeFit fit, Double3 to) => fit.Sockets.Select(socket => At(place, socket)).MinBy(socket => (socket - to).Length());

    private static Double3 At(DeployPlacement place, Vector3D local) => Double3.From(place.Location) + Double3.From(place.Rotation.Rotate(local));

    // Whether two boxes touch. What is put up only turns about the up axis, so they are rectangles with a height.
    private static bool Touches(DeployPlacement place, LocalBox box, DeployPlacement otherPlace, LocalBox other)
    {
        Double3 between = At(otherPlace, other.Middle) - At(place, box.Middle);
        Double3[] sides = [Ahead(place), Aside(place), Ahead(otherPlace), Aside(otherPlace)];
        return Math.Abs(between.Z) <= box.HalfSize.Z + other.HalfSize.Z
            && sides.All(axis => Math.Abs(Double3.Dot(between, axis)) <= Half(place, box, axis) + Half(otherPlace, other, axis));
    }

    // Half the length of a box along an axis.
    private static double Half(DeployPlacement place, LocalBox box, Double3 axis) =>
        (box.HalfSize.X * Math.Abs(Double3.Dot(Ahead(place), axis))) + (box.HalfSize.Y * Math.Abs(Double3.Dot(Aside(place), axis)));

    private static Double3 Ahead(DeployPlacement place) => Double3.From(place.Rotation.Rotate(new Vector3D(1, 0, 0)));

    private static Double3 Aside(DeployPlacement place) => Double3.From(place.Rotation.Rotate(new Vector3D(0, 1, 0)));
}
