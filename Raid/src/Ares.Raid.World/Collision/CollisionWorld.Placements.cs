using Ares.Common.Maps;
using Ares.Structs.Core.Geometry;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.World.Collision;

/// <content>What is asked of some placed bodies alone, whatever else is in the way.</content>
public sealed partial class CollisionWorld
{
    /// <summary>
    /// Sweeps a sphere against some placements alone, whether or not those are there right now; see
    /// <see cref="SweepSphere(Vector3D, Vector3D, double, PlacementFlags,CollisionComplexity)"/>.
    /// </summary>
    /// <param name="placements">The placements.</param>
    /// <param name="start">World centre of the sphere at the start, in centimetres.</param>
    /// <param name="end">World centre of the sphere at the end.</param>
    /// <param name="radius">Sphere radius.</param>
    /// <returns>The first surface of theirs it touches, or null.</returns>
    public CollisionHit? SweepSphere(IReadOnlyList<int> placements, Vector3D start, Vector3D end, double radius)
    {
        ArgumentNullException.ThrowIfNull(placements);
        Double3 from = FinitePosition(start, nameof(start));
        Double3 motion = FinitePosition(end, nameof(end)) - from;
        SweepTest test = new(from, CapsuleAxis(Quaternion.Identity, radius, radius), radius, motion, false);
        foreach (int index in placements)
        {
            ref readonly BodyPlacement placement = ref PlacementAt(index);
            test.Enter(CollisionHitKind.Placement, index, Double3.From(placement.Translation), placement.Rotation);
            _ = TestPlacement(index, CollisionComplexity.Simple, ref test);
        }

        return test.Found ? Hit(test, motion) : null;
    }

    /// <summary>The middle of the upright box around some placements.</summary>
    /// <param name="placements">The placements; at least one.</param>
    /// <returns>The place, in world centimetres.</returns>
    public Vector3D Middle(IReadOnlyList<int> placements)
    {
        ArgumentNullException.ThrowIfNull(placements);
        return placements.Select(BoundsAt).Aggregate(WorldBox.Union).Center.ToVector3D();
    }
}
