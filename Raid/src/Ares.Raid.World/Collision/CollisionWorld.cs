using System.Buffers;
using System.Collections.Immutable;
using System.Numerics;
using Ares.Common.Maps;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.World.Collision;

/// <summary>
/// The static collision one raid queries: the placements and height-field tiles of the map's base cells and of the
/// cells in the raid's active data layers, indexed once when the raid is prepared: a bounding volume hierarchy over
/// the placements and one over the height-field tiles. The bodies' own trees are the map's (<see cref="CollisionTrees"/>).
/// Placements that block no channel,
/// have no shapes or have a zero scale component are left out. Hulls and meshes take the placement's scale exactly; boxes,
/// spheres and capsules stay rigid: a box scales each half extent by its body axis's absolute scale, a sphere's
/// radius by the smallest absolute scale, a capsule's radius by the larger absolute X or Y scale and its full half
/// height by the absolute Z scale. Read-only after construction but for the raid's doors (<see cref="Doors"/>), what
/// comes down during it (<see cref="Arrival"/>) and what raiders put up (<see cref="Raise"/>), whose states change on the
/// raid's own thread: query there.
/// </summary>
public sealed partial class CollisionWorld
{
    private readonly CollisionTrees _trees;
    private readonly int[] _placements;
    private readonly BoundingVolumeHierarchy _placementTree;
    private readonly int[] _tiles;
    private readonly WorldBox[] _tileBounds;
    private readonly BoundingVolumeHierarchy _tileTree;

    /// <summary>Indexes the collision of a map for one raid, with trees of its own.</summary>
    /// <param name="map">The map's static collision.</param>
    /// <param name="activeDataLayers">See the other constructor.</param>
    public CollisionWorld(MapCollision map, IReadOnlyCollection<string>? activeDataLayers = null)
        : this(new CollisionTrees(map), activeDataLayers)
    {
    }

    /// <summary>Indexes the collision of a map for one raid.</summary>
    /// <param name="trees">The search trees of the map's bodies.</param>
    /// <param name="activeDataLayers">
    /// Names of the raid's active data layers. A cell that belongs to data layers collides when any of them is active;
    /// base-map cells always collide. Null or empty keeps the base map only.
    /// </param>
    /// <param name="arrivals">What can come down during the raid, at every place it can stand; none by default.</param>
    public CollisionWorld(CollisionTrees trees, IReadOnlyCollection<string>? activeDataLayers = null, IReadOnlyList<Arrival>? arrivals = null)
    {
        ArgumentNullException.ThrowIfNull(trees);
        _trees = trees;
        MapCollision map = trees.Map;
        _arrivals = arrivals is { Count: > 0 } && trees.Arrivals is { } shapes ? new ArrivalCollision(shapes, arrivals) : null;
        _raised = trees.Arrivals is { } raisable ? new RaisedCollision(raisable) : null;
        HashSet<string> active = new(activeDataLayers ?? [], StringComparer.Ordinal);
        bool[] activeCells = [.. map.Cells.Select(cell => cell.IsBaseMap || cell.DataLayers.Any(active.Contains))];

        List<int> placements = [];
        for (int index = 0; index < map.Placements.Length; index++)
        {
            BodyPlacement placement = map.Placements[index];
            if (activeCells[placement.CellIndex] && CollisionTrees.Collides(map, placement))
            {
                placements.Add(index);
            }
        }

        if (_arrivals?.Placed is { } placed)
        {
            placements.AddRange(placed.Placements.Index().Where(placement => CollisionTrees.Collides(placed, placement.Item)).Select(placement => map.Placements.Length + placement.Index));
        }

        List<int> tiles = [];
        List<WorldBox> tileBounds = [];
        for (int index = 0; index < map.HeightFields.Length; index++)
        {
            HeightFieldTile tile = map.HeightFields[index];
            if (!activeCells[tile.CellIndex])
            {
                continue;
            }

            tiles.Add(index);
            tileBounds.Add(TileBounds(tile));
        }

        _placements = [.. placements];
        _placementTree = BoundingVolumeHierarchy.Build([.. placements.Select(BoundsAt)]);
        _tiles = [.. tiles];
        _tileBounds = [.. tileBounds];
        _tileTree = BoundingVolumeHierarchy.Build(_tileBounds);
    }

    /// <summary>
    /// The map's air navigation, which flying ARCs path through, or null when the raid has none. It is the map's
    /// collision for AI as the game precomputed it for flyers: static like the rest of the world, and shared by every raid.
    /// </summary>
    public Navigation.AirNavigation? Air { get; init; }

    /// <summary>
    /// The raid's bushes and tree canopies (its sight blockers), which flying ARCs steer clear of, or null when the raid
    /// has none. They have no collision, so no query of this world hits them.
    /// </summary>
    public Sight.VisibilityBlockerIndex? Blockers { get; init; }

    /// <summary>
    /// Which parts of the raid's doors are there: no query of this world hits the others. Null when every part always is, as
    /// in a map without a raid.
    /// </summary>
    public DoorCollision? Doors { get; init; }

    /// <summary>The map the world was built from.</summary>
    private MapCollision Map => _trees.Map;

    /// <summary>Number of placements the world collides with.</summary>
    public int PlacementCount => _placements.Length;

    /// <summary>Number of height-field tiles the world collides with.</summary>
    public int HeightFieldCount => _tiles.Length;

    /// <summary>
    /// A short name for what a query hit: the file name of the placed body's source (its name after the last '/', up to
    /// its first '.'), or "landscape" for a height-field tile.
    /// </summary>
    /// <param name="hit">A hit of a query on this world.</param>
    /// <returns>The name.</returns>
    public string HitName(CollisionHit hit)
    {
        if (hit.Kind == CollisionHitKind.HeightField)
        {
            return "landscape";
        }

        string name = BodyAt(hit.Index).Name;
        string leaf = name[(name.LastIndexOf('/') + 1)..];
        int dot = leaf.IndexOf('.', StringComparison.Ordinal);
        return dot > 0 ? leaf[..dot] : leaf;
    }

    /// <summary>
    /// Casts a ray on one channel; see <see cref="Raycast(Vector3D, Vector3, double, PlacementFlags, CollisionComplexity)"/>.
    /// </summary>
    public CollisionHit? Raycast(Vector3D origin, Vector3 direction, double maxDistance, CollisionChannel channel, CollisionComplexity complexity) =>
        Raycast(origin, direction, maxDistance, CollisionChannelMask.Of(channel), complexity);

    /// <summary>
    /// Casts a ray and returns the first surface it reaches within <paramref name="maxDistance"/>, or null. Height
    /// fields always collide; placements collide when they block any channel of <paramref name="mask"/>. Boxes,
    /// spheres, capsules and convex hulls are solid, triangle meshes and height fields collide from both sides. A
    /// simple query hits each body's simple collision; a complex query hits what the body offers complex queries (see
    /// <see cref="CollisionBody.TraceFlag"/>) and reports the surface type of the triangle it hits.
    /// </summary>
    /// <param name="origin">World start of the ray, in centimetres.</param>
    /// <param name="direction">Ray direction; it is normalized.</param>
    /// <param name="maxDistance">Longest distance to test, in centimetres.</param>
    /// <param name="mask">The channels the placements must block to be hit.</param>
    /// <param name="complexity">Which collision of the bodies the ray hits.</param>
    /// <exception cref="ArgumentException">An argument is not finite, the direction is zero or the mask is empty.</exception>
    public CollisionHit? Raycast(Vector3D origin, Vector3 direction, double maxDistance, PlacementFlags mask,
        CollisionComplexity complexity = CollisionComplexity.Simple)
    {
        Double3 start = Double3.From(origin);
        Double3 unit = Double3.From(direction);
        double length = unit.Length();
        if (!double.IsFinite(start.X) || !double.IsFinite(start.Y) || !double.IsFinite(start.Z))
        {
            throw new ArgumentException("The origin must be finite.", nameof(origin));
        }

        if (!double.IsFinite(length) || length == 0)
        {
            throw new ArgumentException("The direction must be finite and not zero.", nameof(direction));
        }

        if (!double.IsFinite(maxDistance) || maxDistance < 0)
        {
            throw new ArgumentException("The distance must be finite and not negative.", nameof(maxDistance));
        }

        ValidateMask(mask);
        unit *= 1 / length;
        PlacementRay placementRay = new(this, start, unit, mask, complexity);
        _placementTree.Raycast(start, unit, maxDistance, ref placementRay);
        if (Raised is { } raised)
        {
            placementRay.Raised = raised;
            raised.Tree.Raycast(start, unit, placementRay.Index >= 0 ? placementRay.Distance : maxDistance, ref placementRay);
        }

        double limit = placementRay.Index >= 0 ? placementRay.Distance : maxDistance;
        TileRay tileRay = new(this, start, unit);
        _tileTree.Raycast(start, unit, limit, ref tileRay);
        if (tileRay.Index < 0)
        {
            return placementRay.Index >= 0
                ? Hit(start, unit, placementRay.Distance, placementRay.Normal, CollisionHitKind.Placement, placementRay.Index) with { Surface = placementRay.Surface }
                : null;
        }

        CollisionHit tileHit = Hit(start, unit, tileRay.Distance, tileRay.Normal, CollisionHitKind.HeightField, tileRay.Index);
        return tileHit with { Surface = Map.HeightFields[tileRay.Index].SurfaceAt(tileHit.Point.X, tileHit.Point.Y) };
    }

    /// <summary>
    /// Height of the first surface straight below (<paramref name="x"/>, <paramref name="y"/>, <paramref name="fromZ"/>)
    /// within <paramref name="maxDrop"/>, or null; a downward <see cref="Raycast(Vector3D, Vector3, double, PlacementFlags, CollisionComplexity)"/>.
    /// </summary>
    public double? GroundHeight(double x, double y, double fromZ, double maxDrop, PlacementFlags mask) =>
        Raycast(new Vector3D(x, y, fromZ), -Vector3.UnitZ, maxDrop, mask)?.Point.Z;

    private static void ValidateMask(PlacementFlags mask)
    {
        if (mask == PlacementFlags.None)
        {
            throw new ArgumentException("The mask must name at least one channel.", nameof(mask));
        }
    }

    private static CollisionHit Hit(Double3 origin, Double3 direction, double distance, Double3 normal, CollisionHitKind kind, int index) =>
        new(distance, (origin + (direction * distance)).ToVector3D(), normal.ToVector3(), kind, index);

    /// <summary>Whether a query of <paramref name="complexity"/> hits the body's complex meshes instead of its simple collision.</summary>
    private static bool UsesComplexMeshes(CollisionBody body, CollisionComplexity complexity) =>
        complexity == CollisionComplexity.Complex && !body.UsesSimpleAsComplex;

    /// <summary>
    /// The indexes of a body's hulls whose grown bounds a box of half size <paramref name="halfExtent"/> touches while moving
    /// along a body-space ray (a point for a zero extent), in the body's hull order: a superset of the hulls the exact bounds
    /// tests accept. The array is rented from <see cref="ArrayPool{T}.Shared"/>; the caller returns it.
    /// </summary>
    private static int[] HullCandidates(BoundingVolumeHierarchy tree, int hullCount, Double3 origin, Double3 direction, Double3 halfExtent, double maxDistance,
        out int count)
    {
        int[] buffer = ArrayPool<int>.Shared.Rent(hullCount);
        HullCollector collector = new(buffer);
        tree.Sweep(origin, direction, halfExtent, maxDistance, ref collector);
        count = collector.Count;
        buffer.AsSpan(0, count).Sort();
        return buffer;
    }

    private static WorldBox TileBounds(HeightFieldTile tile)
    {
        short lowest = short.MaxValue;
        short highest = short.MinValue;
        foreach (short height in tile.Heights)
        {
            lowest = Math.Min(lowest, height);
            highest = Math.Max(highest, height);
        }

        double low = lowest * (double)tile.HeightScale;
        double high = highest * (double)tile.HeightScale;
        Vector3D origin = tile.Origin;
        return new WorldBox(
            new Double3(origin.X, origin.Y, origin.Z + Math.Min(low, high)),
            new Double3(
                origin.X + ((tile.CountX - 1) * (double)tile.SpacingX),
                origin.Y + ((tile.CountY - 1) * (double)tile.SpacingY),
                origin.Z + Math.Max(low, high)));
    }

    /// <summary>Casts a world ray against one placement; the normal is a unit world vector, the surface type that of the shape hit.</summary>
    private bool RaycastPlacement(int placementIndex, CollisionComplexity complexity, Double3 origin, Double3 direction, double maxT, out double t,
        out Double3 normal, out PhysicalSurfaceType surface)
    {
        ref readonly BodyPlacement placement = ref PlacementAt(placementIndex);
        (_, _, Vector3D translation, Quaternion rotation, Vector3 scale, _, _) = placement;
        CollisionBody body = BodyAt(placementIndex);
        surface = placement.Surface;
        Double3 frameOrigin = (origin - Double3.From(translation)).RotateInverse(rotation);
        Double3 frameDirection = direction.RotateInverse(rotation);
        Double3 localOrigin = frameOrigin.DivideBy(scale);
        Double3 localDirection = frameDirection.DivideBy(scale);
        t = maxT;
        Double3 frameNormal = default;
        if (UsesComplexMeshes(body, complexity))
        {
            bool complexHit = RaycastMeshes(placement, body.ComplexMeshes, localOrigin, localDirection, ref t, ref frameNormal, ref surface);
            normal = !complexHit ? default : t == 0 ? -direction : frameNormal.Rotate(rotation).Normalized();
            return complexHit;
        }

        bool hit = false;
        foreach (CollisionBox box in body.Boxes)
        {
            hit |= Closer(ShapeRaycasts.Box(ConvexShapes.Box(box, scale), frameOrigin, frameDirection, t, out double candidate, out Double3 shapeNormal), candidate, shapeNormal, ref t, ref frameNormal);
        }

        foreach (CollisionSphere sphere in body.Spheres)
        {
            SegmentShape core = ConvexShapes.Sphere(sphere, scale, out double radius);
            hit |= Closer(ShapeRaycasts.Sphere(core.Center, radius, frameOrigin, frameDirection, t, out double candidate, out Double3 shapeNormal), candidate, shapeNormal, ref t, ref frameNormal);
        }

        foreach (CollisionCapsule capsule in body.Capsules)
        {
            SegmentShape core = ConvexShapes.Capsule(capsule, scale, out double radius, out double halfLength);
            hit |= Closer(
                ShapeRaycasts.Capsule(core.Center, capsule.Rotation, radius, halfLength, frameOrigin, frameDirection, t, out double candidate, out Double3 shapeNormal),
                candidate,
                shapeNormal,
                ref t,
                ref frameNormal);
        }

        // Body-space normals transform with the inverse transpose of the scale.
        if (_trees.Of(body) is { } hullTree)
        {
            int[] candidates = HullCandidates(hullTree, body.ConvexHulls.Length, localOrigin, localDirection, default, t, out int count);
            foreach (int index in candidates.AsSpan(0, count))
            {
                hit |= Closer(ShapeRaycasts.Hull(body.ConvexHulls[index], localOrigin, localDirection, t, out double candidate, out Double3 shapeNormal), candidate,
                    shapeNormal.DivideBy(scale), ref t, ref frameNormal);
            }

            ArrayPool<int>.Shared.Return(candidates);
        }
        else
        {
            foreach (ConvexHull hull in body.ConvexHulls)
            {
                hit |= Closer(ShapeRaycasts.Hull(hull, localOrigin, localDirection, t, out double candidate, out Double3 shapeNormal), candidate, shapeNormal.DivideBy(scale), ref t,
                    ref frameNormal);
            }
        }

        hit |= RaycastMeshes(placement, body.TriangleMeshes, localOrigin, localDirection, ref t, ref frameNormal, ref surface);
        normal = !hit ? default : t == 0 ? -direction : frameNormal.Rotate(rotation).Normalized();
        return hit;
    }

    /// <summary>
    /// Casts a body-space ray against triangle meshes of a placement, keeping the closest hit below <paramref name="t"/>
    /// with its normal (in the placement's frame) and its triangle's surface type.
    /// </summary>
    private bool RaycastMeshes(in BodyPlacement placement, ImmutableArray<TriangleMesh> meshes, Double3 localOrigin, Double3 localDirection,
        ref double t, ref Double3 frameNormal, ref PhysicalSurfaceType surface)
    {
        bool hit = false;
        foreach (TriangleMesh mesh in meshes)
        {
            bool closer = Closer(
                ShapeRaycasts.Mesh(mesh, _trees.Of(mesh), localOrigin, localDirection, t, out double candidate, out Double3 shapeNormal, out int triangle),
                candidate,
                shapeNormal.DivideBy(placement.Scale),
                ref t,
                ref frameNormal);
            if (closer)
            {
                surface = placement.TriangleSurface(mesh, triangle);
            }

            hit |= closer;
        }

        return hit;
    }

    private static bool Closer(bool hit, double candidate, Double3 candidateNormal, ref double t, ref Double3 normal)
    {
        if (!hit || candidate >= t)
        {
            return false;
        }

        t = candidate;
        normal = candidateNormal;
        return true;
    }

    /// <summary>Keeps the closest placement a ray hits.</summary>
    private struct PlacementRay(CollisionWorld world, Double3 origin, Double3 direction, PlacementFlags mask, CollisionComplexity complexity) : IRayVisitor
    {
        public int Index { get; private set; } = -1;

        public double Distance { get; private set; }

        public Double3 Normal { get; private set; }

        public PhysicalSurfaceType Surface { get; private set; }

        /// <summary>What raiders put up while the items are of that; null while they are the world's placements.</summary>
        public RaisedBodies? Raised { get; set; }

        public double Visit(int item, double maxDistance)
        {
            int placementIndex = world.PlacementOf(item, Raised);
            if ((world.PlacementAt(placementIndex).Flags & mask) == 0
                || !world.RaycastPlacement(placementIndex, complexity, origin, direction, maxDistance, out double t, out Double3 normal, out PhysicalSurfaceType surface)
                || !world.Stands(placementIndex))
            {
                return maxDistance;
            }

            Index = placementIndex;
            Distance = t;
            Normal = normal;
            Surface = surface;
            return t;
        }
    }

    /// <summary>Keeps the closest height-field tile a ray hits.</summary>
    private struct TileRay(CollisionWorld world, Double3 origin, Double3 direction) : IRayVisitor
    {
        private readonly Double3 _inverseDirection = WorldBox.InverseDirection(direction);

        public int Index { get; private set; } = -1;

        public double Distance { get; private set; }

        public Double3 Normal { get; private set; }

        public double Visit(int item, double maxDistance)
        {
            int tileIndex = world._tiles[item];
            if (!world._tileBounds[item].Clip(origin, _inverseDirection, maxDistance, out double enter, out double exit)
                || !HeightFieldRaycast.Raycast(world.Map.HeightFields[tileIndex], origin, direction, enter, exit, maxDistance, out double t, out Double3 normal))
            {
                return maxDistance;
            }

            Index = tileIndex;
            Distance = t;
            Normal = normal.Normalized();
            return t;
        }
    }

    /// <summary>Collects every item a hierarchy query reaches, without narrowing the query.</summary>
    private struct HullCollector(int[] buffer) : IRayVisitor
    {
        public int Count { get; private set; }

        public double Visit(int item, double maxDistance)
        {
            buffer[Count++] = item;
            return maxDistance;
        }
    }
}
