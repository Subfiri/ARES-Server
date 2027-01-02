using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>Where something that flies meets a part of an ARC.</summary>
/// <param name="PartId">The part.</param>
/// <param name="Point">The middle of what flies as it touches the part, in world centimetres.</param>
/// <param name="Normal">The way off the part there (unit).</param>
/// <param name="Share">How far along its way that is, 0 to 1.</param>
internal readonly record struct ArcHullEntry(int PartId, Double3 Point, Double3 Normal, double Share);

/// <summary>A part of an ARC near a place.</summary>
/// <param name="PartId">The part.</param>
/// <param name="Point">The point of it nearest to the place, in world centimetres.</param>
/// <param name="Distance">How far that is, in centimetres; 0 inside the part.</param>
internal readonly record struct ArcHullPart(int PartId, Double3 Point, double Distance);

/// <summary>
/// The shapes of a walking ARC's parts (<see cref="ArcWalker.Shapes"/>) where they are right now: those of a leg as the leg
/// is bent, those of the head as it is turned, any other on the body. A part that broke, or that sits on one that did, is
/// gone.
/// </summary>
internal sealed class ArcHull
{
    private readonly ArcWalking _walking;
    private readonly Func<int, bool> _attached;
    private readonly Func<Double3> _lifted;
    private readonly PosedPart[] _parts;
    private readonly Dictionary<int, (PosedPart Body, Double3[] Points)> _surfaces;

    /// <summary>The shapes of an ARC.</summary>
    /// <param name="walker">Its bodies and their shapes.</param>
    /// <param name="head">The bone of the head that turns on its body, or null.</param>
    /// <param name="walking">What moves it.</param>
    /// <param name="attached">Whether a part is still on it.</param>
    /// <param name="lifted">How far an operator's lift carries it off where it stands, in centimetres.</param>
    public ArcHull(ArcWalker walker, string? head, ArcWalking walking, Func<int, bool> attached, Func<Double3> lifted)
    {
        (_walking, _attached, _lifted) = (walking, attached, lifted);

        // Bodies come after their parents.
        Dictionary<int, (Double3 Place, Quaternion Turn, double Reach, bool Carried)> rest = [];
        foreach (ArcWalkerBody body in walker.Bodies)
        {
            if (body.Joint is not { } joint)
            {
                rest[body.PartId] = (default, Quaternion.Identity, 0, false);
                continue;
            }

            (Double3 place, Quaternion turn, double reach, bool carried) = rest[joint.ParentPartId];
            Double3 onParent = Double3.From(joint.Parent.Location);
            rest[body.PartId] = (place + ArcHoverMath.Rotate(turn, onParent), ArcHoverMath.Multiply(turn, body.Rotation), reach + onParent.Length(), carried || body.Bone == head);
        }

        _parts =
        [
            .. from part in ArcBodyPart.Of(walker.Shapes)
               let at = rest[part.BodyPartId]
               select new PosedPart(part, at.Place, at.Turn, at.Carried),
        ];
        Reach = _parts.Max(part => rest[part.Body.BodyPartId].Reach + part.Body.Middle.Length() + part.Body.Reach);
        _surfaces = (from surface in walker.SurfacePoints
                     join part in _parts on surface.BodyPartId equals part.Body.BodyPartId
                     select (surface.PartId, part, surface.Points)).ToDictionary(surface => surface.PartId, surface => (surface.part, surface.Points.Select(Double3.From).ToArray()));
    }

    /// <summary>How far any part is from the middle of the ARC at most, whatever it does, in centimetres.</summary>
    public double Reach { get; }

    /// <summary>The parts that are still on it, by id.</summary>
    public IReadOnlyList<int> Parts => [.. _parts.Where(posed => _attached(posed.Body.BodyPartId)).SelectMany(posed => posed.Body.Shapes).Select(shape => shape.PartId).Distinct().Where(_attached)];

    /// <summary>The first part a ball meets on a straight way.</summary>
    /// <param name="from">Where its middle starts, in world centimetres.</param>
    /// <param name="to">Where its middle gets to.</param>
    /// <param name="radius">Its radius, in centimetres.</param>
    /// <returns>The part and where, or null when it meets none.</returns>
    public ArcHullEntry? Meet(Vector3D from, Vector3D to, double radius)
    {
        Double3 lifted = _lifted();
        Double3 start = Double3.From(from) - lifted;
        Double3 way = Double3.From(to) - lifted - start;
        if (!Passes(start, way, _walking.Stride.Location, Reach + radius))
        {
            return null;
        }

        ArcHullEntry? first = null;
        ArcPose head = _walking.GunPose;
        foreach (PosedPart posed in _parts)
        {
            ArcBodyPart part = posed.Body;
            (Double3 place, Quaternion turn) = PoseOf(posed, head);
            if (!Passes(start, way, place + ArcHoverMath.Rotate(turn, part.Middle), part.Reach + radius))
            {
                continue;
            }

            // In the part's own space, where its corners are.
            CapsuleQuery ball = new(ArcHoverMath.RotateInverse(turn, start - place), default, radius, ArcHoverMath.RotateInverse(turn, way));
            foreach ((int id, CornersShape shape) in part.Shapes)
            {
                if (!ConvexQueries.Sweep(shape, 0, ball, first?.Share ?? 1, out ShapeContact contact) || !_attached(id) || !_attached(part.BodyPartId))
                {
                    continue;
                }

                // Right inside a part it goes back the way it came.
                Double3 normal = contact.StartPenetrating ? ArcHoverMath.SafeNormal(-way) : ArcHoverMath.Rotate(turn, contact.Normal);
                first = new ArcHullEntry(id, lifted + start + (way * contact.Time), normal, contact.Time);
            }
        }

        return first;
    }

    /// <summary>The parts near a place.</summary>
    /// <param name="place">The place, in world centimetres.</param>
    /// <param name="radius">How near they are at least, in centimetres.</param>
    /// <returns>Each part of which a point is that near, once.</returns>
    public IReadOnlyList<ArcHullPart> Within(Double3 place, double radius)
    {
        Double3 lifted = _lifted();
        Double3 from = place - lifted;
        if ((_walking.Stride.Location - from).Length() > Reach + radius)
        {
            return [];
        }

        Dictionary<int, ArcHullPart> near = [];
        ArcPose head = _walking.GunPose;
        foreach (PosedPart posed in _parts)
        {
            ArcBodyPart part = posed.Body;
            (Double3 at, Quaternion turn) = PoseOf(posed, head);
            Double3 there = ArcHoverMath.RotateInverse(turn, from - at);
            if ((there - part.Middle).Length() > part.Reach + radius || !_attached(part.BodyPartId))
            {
                continue;
            }

            foreach ((int id, CornersShape shape) in part.Shapes)
            {
                double distance = Gjk.Distance(there, default, shape, there - part.Middle, out _, out Double3 nearest);
                if (distance <= radius && _attached(id) && !(near.TryGetValue(id, out ArcHullPart known) && known.Distance <= distance))
                {
                    near[id] = new ArcHullPart(id, distance > 0 ? lifted + at + ArcHoverMath.Rotate(turn, nearest) : place, distance);
                }
            }
        }

        return [.. near.Values];
    }

    /// <summary>Converts a world-space hit point and normal on a part into that part's local space.</summary>
    /// <param name="partId">The part id.</param>
    /// <param name="point">World position of the hit point.</param>
    /// <param name="normal">World unit surface normal.</param>
    /// <param name="localOffset">Hit point in the part's local space.</param>
    /// <param name="localNormal">Unit surface normal in the part's local space.</param>
    /// <returns>Whether the part is present and attached.</returns>
    public bool TryLocalOf(int partId, Vector3D point, Vector3D normal, out Vector3D localOffset, out Vector3D localNormal)
    {
        if (!TryPoseOf(partId, out Double3 at, out Quaternion turn))
        {
            localOffset = default;
            localNormal = default;
            return false;
        }

        Double3 offset = ArcHoverMath.RotateInverse(turn, Double3.From(point) - at);
        Double3 local = ArcHoverMath.RotateInverse(turn, Double3.From(normal));
        localOffset = new Vector3D(offset.X, offset.Y, offset.Z);
        localNormal = new Vector3D(local.X, local.Y, local.Z);
        return true;
    }

    /// <summary>Transforms a part-local attachment point and normal into the part's current world pose.</summary>
    /// <param name="partId">The part id.</param>
    /// <param name="localOffset">Attachment point in the part's local space.</param>
    /// <param name="localNormal">Unit surface normal in the part's local space.</param>
    /// <param name="point">Current world position of the attachment point.</param>
    /// <param name="normal">Current world unit surface normal.</param>
    /// <returns>Whether the part is still present and attached.</returns>
    public bool TryWorldOf(int partId, Vector3D localOffset, Vector3D localNormal, out Vector3D point, out Vector3D normal)
    {
        if (!TryPoseOf(partId, out Double3 at, out Quaternion turn))
        {
            point = default;
            normal = default;
            return false;
        }

        Double3 world = at + ArcHoverMath.Rotate(turn, Double3.From(localOffset));
        Double3 worldNormal = ArcHoverMath.SafeNormal(ArcHoverMath.Rotate(turn, Double3.From(localNormal)));
        point = new Vector3D(world.X, world.Y, world.Z);
        normal = new Vector3D(worldNormal.X, worldNormal.Y, worldNormal.Z);
        return true;
    }

    // Current world pose of the body owning a shape part, or false when the part or its body is no longer attached.
    private bool TryPoseOf(int partId, out Double3 place, out Quaternion turn)
    {
        if (!_attached(partId))
        {
            place = default;
            turn = Quaternion.Identity;
            return false;
        }

        ArcPose head = _walking.GunPose;
        Double3 lifted = _lifted();
        foreach (PosedPart posed in _parts)
        {
            ArcBodyPart part = posed.Body;
            if (!_attached(part.BodyPartId))
            {
                continue;
            }

            foreach ((int id, _) in part.Shapes)
            {
                if (id != partId)
                {
                    continue;
                }

                (Double3 bodyPlace, Quaternion bodyTurn) = PoseOf(posed, head);
                place = lifted + bodyPlace;
                turn = bodyTurn;
                return true;
            }
        }

        place = default;
        turn = Quaternion.Identity;
        return false;
    }

    /// <summary>The points on a part that an explosion looks at.</summary>
    /// <param name="partId">The part.</param>
    /// <returns>The points, in world centimetres; its middle alone for a part without any, and none for one that is gone.</returns>
    public IReadOnlyList<Double3> Surface(int partId)
    {
        if (!_surfaces.TryGetValue(partId, out (PosedPart Body, Double3[] Points) surface))
        {
            return Middle(partId) is { } middle ? [middle] : [];
        }

        Double3 lifted = _lifted();
        (Double3 place, Quaternion turn) = PoseOf(surface.Body, _walking.GunPose);
        return [.. surface.Points.Select(point => lifted + place + ArcHoverMath.Rotate(turn, point))];
    }

    /// <summary>Where a part is.</summary>
    /// <param name="partId">The part.</param>
    /// <returns>The middle of its shapes, in world centimetres; null for one without any, or that is gone.</returns>
    public Double3? Middle(int partId)
    {
        foreach (PosedPart posed in _parts)
        {
            if (!posed.Body.PartMiddles.TryGetValue(partId, out Double3 middle))
            {
                continue;
            }

            if (!_attached(partId) || !_attached(posed.Body.BodyPartId))
            {
                return null;
            }

            (Double3 place, Quaternion turn) = PoseOf(posed, _walking.GunPose);
            return _lifted() + place + ArcHoverMath.Rotate(turn, middle);
        }

        return null;
    }

    // Where a body is and how it is turned.
    private (Double3 Place, Quaternion Turn) PoseOf(PosedPart part, ArcPose head)
    {
        if (_walking.Stride.LegPart(part.Body.BodyPartId) is { } leg)
        {
            return leg;
        }

        (Double3 body, Quaternion turn) = part.OnHead
            ? (Double3.From(head.Location), ArcHoverMath.FromRotator(new Rotator(double.RadiansToDegrees(head.Pitch), double.RadiansToDegrees(head.Yaw), double.RadiansToDegrees(head.Roll))))
            : (_walking.Stride.Location, _walking.Stride.Turn);
        return (body + ArcHoverMath.Rotate(turn, part.Place), ArcHoverMath.Multiply(turn, part.Turn));
    }

    // Whether a straight way comes this near to a place.
    private static bool Passes(Double3 start, Double3 way, Double3 place, double radius)
    {
        double squared = way.LengthSquared();
        double along = squared > 0 ? Math.Clamp(Double3.Dot(place - start, way) / squared, 0, 1) : 0;
        return (start + (way * along) - place).LengthSquared() <= radius * radius;
    }

    // A moving body, where it is on the first one at rest, and whether the head carries it along.
    private sealed record PosedPart(ArcBodyPart Body, Double3 Place, Quaternion Turn, bool OnHead);
}
