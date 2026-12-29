using Ares.Common.Maps;
using Ares.Structs.Core.Geometry;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.World.Collision;

/// <summary>The surfaces around a shape, for bodies that rest on and push against several at once.</summary>
public sealed partial class CollisionWorld
{
    // A place this close to the plane of a nearer surface belongs to it: the edge between two triangles of one floor.
    private const double SeamDistance = 0.5;

    private const double FacingCosine = 0.9999;

    /// <summary>
    /// Finds the surfaces within <paramref name="reach"/> of a capsule and returns how many it wrote to
    /// <paramref name="surfaces"/>, nearest first. Each convex shape and each triangle gives at most one plane, and the
    /// seams between neighbouring ones that form one floor or wall give none. A landscape always faces up, so a capsule
    /// below it is as deep in it as it lies below. When there are more surfaces than room, the farthest are left out.
    /// The other parameters are those of
    /// <see cref="SweepCapsule(Vector3D, Vector3D, Quaternion, double, double, PlacementFlags)"/>.
    /// </summary>
    /// <param name="center">World centre of the capsule, in centimetres.</param>
    /// <param name="rotation">Orientation of the capsule; its axis is the rotated Z axis.</param>
    /// <param name="radius">Capsule radius.</param>
    /// <param name="halfHeight">Half the capsule's full height, caps included; at least the radius.</param>
    /// <param name="reach">How far around the capsule to look.</param>
    /// <param name="mask">What the placements must block to be found.</param>
    /// <param name="surfaces">Receives the surfaces.</param>
    public int SurfacesNear(Vector3D center, Quaternion rotation, double radius, double halfHeight, double reach, PlacementFlags mask, SurfacePlane[] surfaces)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(reach);
        Double3 halfAxis = CapsuleAxis(rotation, radius, halfHeight);
        Double3 position = FinitePosition(center, nameof(center));
        ValidateMask(mask);
        SurfaceTest test = new(position, halfAxis, radius + reach, reach, surfaces);
        WorldBox bounds = Bounds(position, test.Query.Extent);
        PlacementVisitor<SurfaceTest> placements = new(this, mask, CollisionComplexity.Simple, test);
        _placementTree.Overlap(bounds, ref placements);
        OverlapRaised(bounds, ref placements);
        TileVisitor<SurfaceTest> tiles = new(this, placements.Test);
        _tileTree.Overlap(bounds, ref tiles);
        return WithoutSeams(surfaces.AsSpan(0, tiles.Test.Count));
    }

    /// <summary>Drops, from surfaces in order of their gap, each one that only touches the plane of a nearer one.</summary>
    private static int WithoutSeams(Span<SurfacePlane> surfaces)
    {
        int count = 0;
        foreach (SurfacePlane surface in surfaces)
        {
            bool seam = false;
            for (int index = 0; index < count && !seam; index++)
            {
                SurfacePlane nearer = surfaces[index];
                seam = Math.Abs(Double3.Dot(Double3.From(surface.Point) - Double3.From(nearer.Point), Double3.From(nearer.Normal))) < SeamDistance;
            }

            if (!seam)
            {
                surfaces[count++] = surface;
            }
        }

        return count;
    }

    /// <summary>Collects the surfaces a resting capsule, widened by the reach, touches: in world space, nearest first.</summary>
    private struct SurfaceTest(Double3 center, Double3 halfAxis, double radius, double reach, SurfacePlane[] surfaces) : IShapeTest
    {
        private Double3 _translation;
        private Quaternion _rotation;
        private bool _facesUp;

        public CapsuleQuery Query { get; private set; } = new(center, halfAxis, radius, default);

        public readonly double Limit => 0;

        public int Count { get; private set; }

        public void Enter(CollisionHitKind kind, int index, Double3 translation, Quaternion rotation)
        {
            (_translation, _rotation, _facesUp) = (translation, rotation, kind == CollisionHitKind.HeightField);
            Query = new CapsuleQuery((center - translation).RotateInverse(rotation), halfAxis.RotateInverse(rotation), radius, default);
        }

        public bool Test<T>(in T shape, double shapeRadius)
            where T : struct, IConvexShape
        {
            CapsuleQuery query = Query;
            if (!ConvexQueries.Penetration(shape, shapeRadius, query.Center, query.HalfAxis, query.Radius, out Double3 direction, out double depth, out Double3 point))
            {
                return true;
            }

            if (_facesUp && direction.Z < 0)
            {
                // Below a landscape only the triangle straight across counts: the farther edges around it would look deeper.
                if (!IsFacing(shape, direction))
                {
                    return true;
                }

                direction = -direction;
                depth = (2 * query.Radius) + (2 * Math.Abs(Double3.Dot(query.HalfAxis, direction))) - depth;
            }

            Add(new SurfacePlane((_translation + point.Rotate(_rotation)).ToVector3D(), direction.Rotate(_rotation).ToVector3(), reach - depth));
            return true;
        }

        public readonly void Leave()
        {
        }

        /// <summary>Whether a unit direction is square to a flat shape, such as a triangle.</summary>
        private static bool IsFacing<T>(T shape, Double3 direction)
            where T : struct, IConvexShape
        {
            Span<Double3> axes = stackalloc Double3[8];
            return shape.PenetrationAxisCount <= axes.Length && shape.PenetrationAxes(default, axes) > 0
                && Math.Abs(Double3.Dot(axes[0].Normalized(), direction)) > FacingCosine;
        }

        private void Add(SurfacePlane surface)
        {
            int at = Count;
            while (at > 0 && surfaces[at - 1].Gap > surface.Gap)
            {
                at--;
            }

            if (at == surfaces.Length)
            {
                return;
            }

            Count = Math.Min(Count + 1, surfaces.Length);
            Array.Copy(surfaces, at, surfaces, at + 1, Count - at - 1);
            surfaces[at] = surface;
        }
    }
}
