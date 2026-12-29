using System.Collections.Immutable;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>Where the two anchors of a zipline stand that a raider puts up. Each faces the other.</summary>
/// <param name="Start">The anchor next to the raider.</param>
/// <param name="End">The anchor at the far end.</param>
public readonly record struct ZiplineSpan(DeployPlacement Start, DeployPlacement End);

/// <summary>A place for a zipline.</summary>
/// <param name="Span">Where its anchors stand.</param>
/// <param name="On">What they stand on, as <see cref="CollisionWorld.TakeGone"/> tells of it once it moves or goes away.</param>
public sealed record ZiplinePlace(ZiplineSpan Span, ImmutableArray<int> On);

/// <summary>
/// Finds where a raider puts a zipline up, by the rules the client shows its preview with: the far anchor goes where they look, on
/// top of a wall when that is close, and the near one to the ground right in front of them. The cable between the two has to be
/// free, neither too short nor too long, and each anchor needs its room.
/// </summary>
/// <param name="collision">The raid's collision.</param>
/// <param name="zipline">What is put up.</param>
/// <param name="blocked">Whether no anchor stands on what was hit.</param>
/// <param name="arcs">Whether an ARC is between two places.</param>
internal sealed class ZiplineSite(CollisionWorld collision, DeployableZiplineDefinition zipline, Func<CollisionHit, bool> blocked, Func<Vector3D, Vector3D, bool> arcs)
{
    private static readonly Double3 s_up = new(0, 0, 1);

    /// <summary>The place a raider aims at.</summary>
    /// <param name="eyes">Where the raider looks from.</param>
    /// <param name="aim">Where the raider looks to.</param>
    /// <param name="feet">Where the raider stands.</param>
    /// <returns>The place, or null when no zipline can be put up there.</returns>
    public ZiplinePlace? Find(Vector3D eyes, Rotator aim, Vector3D feet)
    {
        Double3 from = Double3.From(eyes);
        Double3 ahead = Double3.From(aim.Rotate(new Vector3D(1, 0, 0)));
        Double3 before = from + ((ahead with { Z = 0 }) * DeployableZiplines.Ahead);
        if (Look(from, ahead * zipline.Reach, aim) is not { } far || arcs(eyes, far.Point)
            || Look(before, s_up * (-2 * Math.Abs(before.Z - feet.Z)), aim) is not { } near)
        {
            return null;
        }

        Double3 start = Double3.From(near.Point);
        Double3 end = Double3.From(far.Point);
        ZiplineSpan span = new(
            new DeployPlacement(near.Point, Facing(s_up, end - start)),
            new DeployPlacement(far.Point, Facing(UpOn(far), start - end)));
        return Hangs(span) && Fits(span.Start, zipline.Start.Height) && Fits(span.End, zipline.End.Height)
            ? new ZiplinePlace(span, [.. new[] { near, far }.Select(CollisionWorld.PlacementOf).OfType<int>().Distinct()])
            : null;
    }

    /// <summary>A place on an anchor.</summary>
    /// <param name="anchor">Where the anchor stands.</param>
    /// <param name="local">The place seen from the anchor.</param>
    /// <returns>The place in the world.</returns>
    internal static Vector3D On(DeployPlacement anchor, Vector3D local) => (Double3.From(anchor.Location) + Double3.From(anchor.Rotation.Rotate(local))).ToVector3D();

    // The surface on a way, where an anchor would stand. When nothing is on it, the way is bent down a few times.
    private CollisionHit? Look(Double3 from, Double3 way, Rotator aim)
    {
        if (Trace(from, from + way) is { } straight)
        {
            return Standing(straight);
        }

        Vector3D seen = aim.Unrotate(way.ToVector3D());
        Double3 end = from + way;
        for (int bend = 1; bend <= DeployableZiplines.Bends; bend++)
        {
            Double3 next = from + Double3.From((aim with { Pitch = aim.Pitch - (bend * DeployableZiplines.Bend) }).Rotate(seen));
            if (Trace(end, next) is { } under)
            {
                return Trace(from, Double3.From(under.Point) - (s_up * DeployableZiplines.BelowBend)) is { } found ? Standing(found) : null;
            }

            end = next;
        }

        return null;
    }

    // The surface itself, or the top of the wall it is when that is close above and the way over it is free.
    private CollisionHit? Standing(CollisionHit hit)
    {
        if (blocked(hit))
        {
            return null;
        }

        if ((double)hit.Normal.Z is < DeployableZiplines.Wall or > DeployableZiplines.Floor)
        {
            return hit;
        }

        double room = Math.Max(zipline.Start.Height, zipline.End.Height);
        Double3 above = s_up * (room + DeployableZiplines.AboveWall);
        Double3 normal = Double3.From(hit.Normal);
        Double3 inside = Double3.From(hit.Point) - (normal * DeployableZiplines.IntoWall);
        Double3 outside = Double3.From(hit.Point) + (normal * DeployableZiplines.BeforeWall);
        if (Trace(inside + above, inside) is not { } top || top.Distance <= room
            || Trace(outside, outside + above) is not null || Trace(outside + above, inside + above) is not null)
        {
            return hit;
        }

        return blocked(top) ? null : top;
    }

    // Which way is up for an anchor on a surface: it stands on floors, sticks out of walls and hangs from ceilings.
    private static Double3 UpOn(CollisionHit hit) => (double)hit.Normal.Z switch
    {
        > DeployableZiplines.Floor => s_up,
        >= DeployableZiplines.Ceiling => Double3.From(hit.Normal).Normalized(),
        _ => -s_up,
    };

    private static Rotator Facing(Double3 up, Double3 other) => ArcHoverMath.ToRotator(ArcHoverMath.FromZx(up, other));

    // Whether the cable has a length it can have and nothing is in its way.
    private bool Hangs(ZiplineSpan span)
    {
        Vector3D from = On(span.Start, zipline.Start.Cable);
        Vector3D to = On(span.End, zipline.End.Cable);
        double length = (Double3.From(to) - Double3.From(from)).Length();
        return length >= zipline.Shortest && length <= zipline.Longest
            && DeployPlacement.Trace(collision, Double3.From(from), Double3.From(to), CollisionComplexity.Complex) is null && !arcs(from, to);
    }

    // Whether nothing is in the room above an anchor's foot.
    private bool Fits(DeployPlacement anchor, double height)
    {
        Vector3D foot = On(anchor, new Vector3D(0, 0, Math.Min(DeployableZiplines.Foot, height / 2)));
        Vector3D top = On(anchor, new Vector3D(0, 0, height));
        return Trace(Double3.From(foot), Double3.From(top)) is null && !arcs(foot, top);
    }

    // A raider who looks right along the ground has nothing below them to look at.
    private CollisionHit? Trace(Double3 from, Double3 to) => (to - from).LengthSquared() > 0 ? DeployPlacement.Trace(collision, from, to, CollisionComplexity.Simple) : null;
}
