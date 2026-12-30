using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// Finds where a raider puts an item down, by the rules the client shows its preview with: along the aim up to the item's
/// reach, or on the floor below the end of it.
/// </summary>
/// <param name="Location">Where the object stands.</param>
/// <param name="Rotation">Its rotation.</param>
public readonly record struct DeployPlacement(Vector3D Location, Rotator Rotation)
{
    private const double Tolerance = 1e-4;

    // A steeper aim reaches as far up or down as a level one reaches ahead.
    private static readonly double s_steepAim = Math.Sqrt(0.5);

    /// <summary>The place a raider aims at.</summary>
    /// <param name="collision">The raid's collision.</param>
    /// <param name="eyes">Where the raider looks from.</param>
    /// <param name="aim">Where the raider looks to.</param>
    /// <param name="rules">The item's rules.</param>
    /// <param name="height">Height of the object, which needs that much room above its place.</param>
    /// <param name="characters">Middles of the characters that stand up near the place.</param>
    /// <returns>The place, or null when the item cannot be put down there.</returns>
    public static DeployPlacement? Find(CollisionWorld collision, Vector3D eyes, Rotator aim, DeployPlacementRules rules, double height, IEnumerable<Vector3D> characters)
    {
        ArgumentNullException.ThrowIfNull(collision);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(characters);
        return Aimed(collision, eyes, aim, rules) is { } aimed && aimed.Place.Free(collision, eyes, rules.Range, height, characters)
            && (aimed.Ahead || aimed.Place.Seen(collision, eyes, height))
            ? aimed.Place
            : null;
    }

    /// <summary>The place a raider aims at, whether or not there is room for the item.</summary>
    /// <param name="collision">The raid's collision.</param>
    /// <param name="eyes">Where the raider looks from.</param>
    /// <param name="aim">Where the raider looks to.</param>
    /// <param name="rules">The item's rules.</param>
    /// <returns>The place, the surface there, and whether they look right at it instead of above it; null when nothing is there to stand on.</returns>
    internal static (DeployPlacement Place, CollisionHit Surface, bool Ahead)? Aimed(CollisionWorld collision, Vector3D eyes, Rotator aim, DeployPlacementRules rules)
    {
        Double3 from = Double3.From(eyes);
        Double3 end = from + Reach(Double3.From(aim.Rotate(new Vector3D(1, 0, 0))), rules.Range);
        CollisionHit? ahead = Trace(collision, from, end, CollisionComplexity.Simple);
        CollisionHit? found = ahead ?? (rules.GroundTrace > 0
            ? Trace(collision, end, end - new Double3(0, 0, rules.GroundTrace), CollisionComplexity.Simple)
            : null);
        if (found is not { } surface || !SlopeAllowed(rules, surface.Normal.Z))
        {
            return null;
        }

        Double3 normal = Double3.From(surface.Normal).Normalized();
        Double3 place = Double3.From(surface.Point) + (normal * rules.SurfaceOffset);
        return (new DeployPlacement(place.ToVector3D(), Facing(rules, normal, aim)), surface, ahead is not null);
    }

    internal static bool SlopeAllowed(DeployPlacementRules rules, double normalZ) =>
        !rules.LevelOnly || normalZ >= Math.Cos(rules.MostSlope * Math.PI / 180) - Tolerance;

    /// <summary>
    /// Whether the item can still go where the raider began to put it down: they may have moved a little farther away, and
    /// nothing may have come in its way.
    /// </summary>
    /// <param name="collision">The raid's collision.</param>
    /// <param name="eyes">Where the raider looks from now; where to does not matter.</param>
    /// <param name="rules">The item's rules.</param>
    /// <param name="height">Height of the object.</param>
    /// <param name="characters">Middles of the characters that stand up near the place.</param>
    /// <returns>Whether the item goes there.</returns>
    public bool StillAllowed(CollisionWorld collision, Vector3D eyes, DeployPlacementRules rules, double height, IEnumerable<Vector3D> characters)
    {
        ArgumentNullException.ThrowIfNull(collision);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(characters);
        return Free(collision, eyes, rules.Range + DeployPlacementRules.WhileDeployingLeeway, height, characters);
    }

    // Which way is up for what stands there.
    private Double3 Up => Double3.From(Rotation.Rotate(new Vector3D(0, 0, 1)));

    // In reach, with room above it and no character on it.
    internal bool Free(CollisionWorld collision, Vector3D eyes, double range, double height, IEnumerable<Vector3D> characters)
    {
        Double3 place = Double3.From(Location);
        Double3 up = Up;
        return Distance(Double3.From(eyes), place) <= range + Tolerance
            && Trace(collision, place + up, place + (up * Math.Max(2, height)), CollisionComplexity.Simple) is null
            && !characters.Any(middle => InCharacter(place, Double3.From(middle)));
    }

    /// <summary>How far a place is from the eyes: the larger of the level distance and the difference in height.</summary>
    private static double Distance(Double3 eyes, Double3 place) => Math.Max(new Double3(place.X - eyes.X, place.Y - eyes.Y, 0).Length(), Math.Abs(place.Z - eyes.Z));

    private static Double3 Reach(Double3 direction, double range)
    {
        double along = Math.Abs(direction.Z) > s_steepAim ? Math.Abs(direction.Z) : (direction with { Z = 0 }).Length();
        return direction * (range / along);
    }

    private static Rotator Facing(DeployPlacementRules rules, Double3 normal, Rotator aim)
    {
        if (!rules.AlignToSurface)
        {
            return new Rotator(0, rules.AlignWithAim ? aim.Yaw : 0, 0);
        }

        Double3 ahead = rules.AlignWithAim ? Double3.From(aim.Rotate(new Vector3D(1, 0, 0))) : new Double3(1, 0, 0);
        return ArcHoverMath.ToRotator(ArcHoverMath.FromZx(normal, ahead));
    }

    // A floor below the end of the reach has to be in sight: the foot of the object or its middle.
    internal bool Seen(CollisionWorld collision, Vector3D eyes, double height)
    {
        Double3 from = Double3.From(eyes);
        Double3 place = Double3.From(Location);
        return Trace(collision, from, place + (Up * Tolerance), CollisionComplexity.Complex) is null
            || Trace(collision, from, place + (Up * (height / 2)), CollisionComplexity.Complex) is null;
    }

    private static bool InCharacter(Double3 place, Double3 middle)
    {
        PlayerStartCapsule body = PlayerStartCapsule.Group;
        double along = Math.Clamp(place.Z - middle.Z, body.Radius - body.HalfHeight, body.HalfHeight - body.Radius);
        return (place - (middle + new Double3(0, 0, along))).Length() < body.Radius + DeployPlacementRules.CharacterClearance;
    }

    // The first thing in sight on a straight way.
    internal static CollisionHit? Trace(CollisionWorld collision, Double3 from, Double3 to, CollisionComplexity complexity)
    {
        Vector3 way = (to - from).ToVector3();
        return collision.Raycast(from.ToVector3D(), way, (to - from).Length(), CollisionChannel.Visibility, complexity);
    }
}
