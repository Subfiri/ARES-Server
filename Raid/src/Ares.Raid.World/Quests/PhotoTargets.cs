using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Numerics;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Quests;

/// <summary>What a photo shows a part of the world from.</summary>
/// <param name="From">Where the camera was.</param>
/// <param name="Aim">Where it looked to.</param>
/// <param name="FieldOfView">Angle from the photo's left edge to its right one, in degrees.</param>
public readonly record struct PhotoView(Vector3D From, Rotator Aim, double FieldOfView);

/// <summary>Whether a photo shows something well enough to count, or the first reason why it does not.</summary>
public enum PhotoVerdict
{
    /// <summary>It does.</summary>
    Shown,

    /// <summary>It was taken from too far away.</summary>
    TooFar,

    /// <summary>It was taken from inside of it.</summary>
    Inside,

    /// <summary>It fills too little of the photo.</summary>
    TooSmall,

    /// <summary>It is beside the photo.</summary>
    OutOfFrame,

    /// <summary>Something is in front of most of it.</summary>
    Hidden,
}

/// <summary>What photos for quests have to show on a map, found by the ids goals name it by. Several places may be the same target.</summary>
/// <param name="targets">The places, each with the id of a target it is.</param>
public sealed class PhotoTargets(IEnumerable<(long Id, QuestPhotoTarget Target)> targets)
{
    // Farthest a photo may be taken from, in centimetres to the target's centre.
    private const double MostDistance = 20000;

    // How much of the photo a target has to fill: the geometric mean of its shares of the width and the height.
    private const double LeastShare = 0.25;

    // How many of the points on a target nothing may be in front of.
    private const double LeastSeen = 0.6;

    // The photo begins this far ahead of the camera, in centimetres, and is as high as this share of its width.
    private const double NearPlane = 1;
    private const double HeightShare = 9.0 / 16;

    // How far off a target's box a hit still counts as on its surface, in centimetres.
    private const double BoxSlack = 1;

    private readonly FrozenDictionary<long, ImmutableArray<QuestPhotoTarget>> _targets =
        targets.GroupBy(entry => entry.Id, entry => entry.Target).ToFrozenDictionary(target => target.Key, target => target.ToImmutableArray());

    /// <summary>The photo targets of a map.</summary>
    /// <param name="names">What the numbers in goals stand for, photo targets among it.</param>
    /// <param name="map">The map.</param>
    /// <returns>The targets.</returns>
    public static PhotoTargets Of(QuestTargets names, MapData map)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(map);
        ILookup<string, long> ids = names.ById.Values.ToLookup(target => target.Name, target => target.AssetId, StringComparer.Ordinal);
        return new PhotoTargets(map.QuestPhotoTargets.SelectMany(target => target.Quests.SelectMany(name => ids[name]), (target, id) => (id, target)));
    }

    /// <summary>The places that are a target.</summary>
    /// <param name="id">The target's id.</param>
    /// <returns>The places; none when the map has no such target.</returns>
    public ImmutableArray<QuestPhotoTarget> Find(long id) => _targets.GetValueOrDefault(id, []);

    /// <summary>Whether a photo shows a target: near, large and free enough.</summary>
    /// <param name="target">The target.</param>
    /// <param name="view">What the photo was taken from.</param>
    /// <param name="collision">The raid's collision; null when it has none, and nothing hides a target.</param>
    /// <returns>The verdict.</returns>
    public static PhotoVerdict Judge(QuestPhotoTarget target, PhotoView view, CollisionWorld? collision)
    {
        ArgumentNullException.ThrowIfNull(target);
        (Vector3D centre, Vector3D half) = (target.Center, target.HalfExtent);
        Vector3D ahead = Less(centre, view.From);
        double distance = Math.Sqrt(Dot(ahead, ahead));
        if (distance > MostDistance)
        {
            return PhotoVerdict.TooFar;
        }

        if (Math.Abs(ahead.X) <= half.X && Math.Abs(ahead.Y) <= half.Y && Math.Abs(ahead.Z) <= half.Z)
        {
            return PhotoVerdict.Inside;
        }

        Vector3D forward = view.Aim.Rotate(new Vector3D(1, 0, 0));
        Vector3D right = view.Aim.Rotate(new Vector3D(0, 1, 0));
        Vector3D up = view.Aim.Rotate(new Vector3D(0, 0, 1));
        double halfWidth = double.DegreesToRadians(view.FieldOfView) / 2;
        double halfHeight = Math.Atan(Math.Tan(halfWidth) * HeightShare);
        double wide = Reach(half, right);
        double high = Reach(half, up);
        double share = Math.Sqrt(Math.Min(Math.Atan(wide / distance) / halfWidth, 1) * Math.Min(Math.Atan(high / distance) / halfHeight, 1));
        if (share < LeastShare)
        {
            return PhotoVerdict.TooSmall;
        }

        double depth = Dot(ahead, forward);
        bool framed = depth + Reach(half, forward) >= NearPlane && depth - Reach(half, forward) <= MostDistance
            && Beside(right, halfWidth) && Beside(Scaled(right, -1), halfWidth) && Beside(up, halfHeight) && Beside(Scaled(up, -1), halfHeight);
        if (!framed)
        {
            return PhotoVerdict.OutOfFrame;
        }

        Vector3D front = Less(centre, Scaled(forward, high));
        Vector3D[] points =
        [
            front, Less(front, Scaled(right, wide / 2)), Less(front, Scaled(right, -wide / 2)), Less(front, Scaled(up, high / 2)), Less(front, Scaled(up, -high / 2)),
        ];
        return points.Count(point => Free(target, view.From, OnBox(target, point), collision)) >= LeastSeen * points.Length ? PhotoVerdict.Shown : PhotoVerdict.Hidden;

        // Whether some of the target is on the photo's side of one of its edges.
        bool Beside(Vector3D side, double angle)
        {
            Vector3D outwards = Less(Scaled(side, Math.Cos(angle)), Scaled(forward, Math.Sin(angle)));
            return Dot(ahead, outwards) <= Reach(half, outwards);
        }
    }

    // Whether nothing is between the camera and a point on a target. What lies within the target's box is the target itself:
    // the collision does not say which object it belongs to.
    private static bool Free(QuestPhotoTarget target, Vector3D from, Vector3D to, CollisionWorld? collision)
    {
        Vector3D way = Less(to, from);
        double length = Math.Sqrt(Dot(way, way));
        return length < 1 || collision?.Raycast(from, new Vector3((float)way.X, (float)way.Y, (float)way.Z), length, CollisionChannel.Visibility, CollisionComplexity.Simple) is not { } hit
            || Contains(target, hit.Point);
    }

    private static bool Contains(QuestPhotoTarget target, Vector3D point)
    {
        Vector3D off = Less(point, target.Center);
        return Math.Abs(off.X) <= target.HalfExtent.X + BoxSlack && Math.Abs(off.Y) <= target.HalfExtent.Y + BoxSlack && Math.Abs(off.Z) <= target.HalfExtent.Z + BoxSlack;
    }

    // The point of a target's box nearest to a point.
    private static Vector3D OnBox(QuestPhotoTarget target, Vector3D point)
    {
        return new Vector3D(Axis(point.X, target.Center.X, target.HalfExtent.X), Axis(point.Y, target.Center.Y, target.HalfExtent.Y),
            Axis(point.Z, target.Center.Z, target.HalfExtent.Z));

        static double Axis(double value, double centre, double half) => Math.Clamp(value, centre - half, centre + half);
    }

    // How far a box reaches from its centre along an axis.
    private static double Reach(Vector3D half, Vector3D axis) => (half.X * Math.Abs(axis.X)) + (half.Y * Math.Abs(axis.Y)) + (half.Z * Math.Abs(axis.Z));

    private static double Dot(Vector3D a, Vector3D b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

    private static Vector3D Less(Vector3D a, Vector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static Vector3D Scaled(Vector3D a, double by) => new(a.X * by, a.Y * by, a.Z * by);
}
