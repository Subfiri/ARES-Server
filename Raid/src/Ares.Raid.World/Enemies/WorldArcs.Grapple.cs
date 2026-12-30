using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies;

public sealed partial class WorldArcs
{
    /// <summary>Moving grapple targets backed by live walking ARCs in this raid.</summary>
    public GrappleTargets GrappleTargets => new(TraceGrapple, SampleGrapple);

    /// <summary>Traces a grappling hook segment against live walking ARCs, returning the closest hit.</summary>
    /// <param name="from">Start of the trace, in world centimetres.</param>
    /// <param name="to">End of the trace, in world centimetres.</param>
    /// <returns>The closest ARC part hit with its local binding, or <see langword="null"/>.</returns>
    private GrappleHit? TraceGrapple(Vector3D from, Vector3D to)
    {
        ArcHullEntry? closest = null;
        int closestArc = -1;
        ArcHull? closestHull = null;
        for (int i = 0; i < _arcs.Count; i++)
        {
            WorldArc arc = _arcs[i];
            if (arc.Destroyed || IsWreck(arc) || _motions[i].Hull is not { } hull)
            {
                continue;
            }

            if (hull.Meet(from, to, 0) is not { } entry || (closest is not null && entry.Share >= closest.Value.Share))
            {
                continue;
            }

            closest = entry;
            closestArc = arc.Index;
            closestHull = hull;
        }

        if (closest is not { } hit || closestHull is null)
        {
            return null;
        }

        Vector3D worldPoint = new(hit.Point.X, hit.Point.Y, hit.Point.Z);
        Vector3D worldNormal = new(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
        GrappleAnchorBinding? binding = closestHull.TryLocalOf(hit.PartId, worldPoint, worldNormal, out Vector3D localOffset, out Vector3D localNormal)
            ? new GrappleAnchorBinding(closestArc, hit.PartId, localOffset, localNormal)
            : null;
        return new GrappleHit(worldPoint, worldNormal, Anchor: binding);
    }

    /// <summary>Samples the current world pose of a grappling hook bound to an ARC part.</summary>
    /// <param name="binding">The anchor binding.</param>
    /// <returns>The current world pose, or <see langword="null"/> if the ARC is destroyed, a wreck, or the part broke off.</returns>
    private GrappleAnchorPose? SampleGrapple(GrappleAnchorBinding binding)
    {
        if (binding.ArcIndex < 0 || binding.ArcIndex >= _arcs.Count)
        {
            return null;
        }

        WorldArc arc = _arcs[binding.ArcIndex];
        if (arc.Destroyed || IsWreck(arc) || _motions[binding.ArcIndex].Hull is not { } hull)
        {
            return null;
        }

        return hull.TryWorldOf(binding.PartId, binding.LocalOffset, binding.LocalNormal, out Vector3D point, out Vector3D normal)
            ? new GrappleAnchorPose(point, normal)
            : null;
    }
}
