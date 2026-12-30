using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Navigation;

/// <summary>
/// Queries on one ground navigation mesh (<see cref="GroundNavigationMesh"/>): the place on it nearest a point, how its
/// polygons join, and which of them can be reached from each other at all. Built once from the game data and shared by
/// every raid on the map; read-only, so queries may run on any thread.
/// </summary>
/// <remarks>
/// The mesh's links (<see cref="GroundNavigationMesh.Links"/>) are left out unless asked for: they lead through doors,
/// and the mesh does not know which of those are open.
/// </remarks>
public sealed class GroundMesh
{
    // How much of a height counts, and the most there may be, in centimetres, where places are compared as seen from above. Where the
    // agents climb higher steps than that, it is as much as a passage joins.
    private const double LevelShare = 0.1;
    private const double LevelReach = 150;

    // Edge of the squares the polygons are sorted into to find those near a point, in centimetres.
    private const double SquareSize = 1000;

    // How many of the agent's steps two edges may be apart in height where a passage joins them.
    private const double JoinedSteps = 2;

    // A region is roomy when it is as large as a square this many times the agent's radius wide, or this wide in centimetres.
    private const double RoomyRadii = 10;
    private const double RoomyWidth = 5000;

    private readonly GroundNavigationMesh _mesh;
    private readonly double _levelReach;

    // The squares, row by row from the lowest corner: where each one's polygons start in the list.
    private readonly double _lowX;
    private readonly double _lowY;
    private readonly int _columns;
    private readonly int _rows;
    private readonly int[] _squareStarts;
    private readonly int[] _squarePolygons;

    // The passages and links leaving each polygon, after one another: where each polygon's start in the list.
    private readonly int[] _openingStarts;
    private readonly GroundCrossing[] _openings;

    // A polygon of each polygon's region, the same one for the whole region.
    private readonly int[] _regions;

    // The regions large enough to walk around on.
    private readonly HashSet<int> _roomy;

    /// <summary>Indexes a mesh.</summary>
    /// <param name="mesh">The mesh.</param>
    /// <param name="useLinks">Whether ways may use the mesh's links.</param>
    public GroundMesh(GroundNavigationMesh mesh, bool useLinks = false)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        _mesh = mesh;
        (_lowX, _lowY, _columns, _rows) = Extent(mesh);
        (_squareStarts, _squarePolygons) = SortIntoSquares();
        List<(int From, GroundCrossing Crossing)> openings = PassageCrossings();
        if (useLinks)
        {
            AddLinks(openings);
        }

        (_openingStarts, _openings) = Group(openings, mesh.Polygons.Length, opening => opening.From, opening => opening.Crossing);
        _regions = Regions();
        _levelReach = StepHeight > LevelReach ? JoinedSteps * StepHeight : LevelReach;
        double roomy = Math.Pow(Math.Min(RoomyRadii * mesh.Agent.Radius, RoomyWidth), 2);
        _roomy = [.. Enumerable.Range(0, _regions.Length).GroupBy(polygon => _regions[polygon], Area).Where(region => region.Sum() >= roomy).Select(region => region.Key)];
    }

    /// <summary>The radius of the agents the mesh is for, which is how far its border is from walls and ledges, in centimetres.</summary>
    public double AgentRadius => _mesh.Agent.Radius;

    /// <summary>The highest step the agents climb, in centimetres.</summary>
    public double StepHeight => _mesh.Agent.StepHeight;

    /// <summary>The number of regions: parts of the mesh that no way joins.</summary>
    public int RegionCount => _regions.Where((region, polygon) => region == polygon && IsOpen(polygon)).Count();

    /// <summary>The place on the mesh nearest a point.</summary>
    /// <param name="point">The point, in world centimetres.</param>
    /// <param name="maxDistance">How far to look, in centimetres.</param>
    /// <returns>The place, or null when the mesh is nowhere that near.</returns>
    public Vector3D? Nearest(Vector3D point, double maxDistance) => Locate(Double3.From(point), maxDistance)?.Position.ToVector3D();

    /// <summary>The polygon nearest a point and the place on it nearest the point, or null when there is none within a distance.</summary>
    /// <param name="point">The point.</param>
    /// <param name="maxDistance">How far to look.</param>
    /// <param name="region">The region to stay in (<see cref="RegionOf"/>), or null for the whole mesh.</param>
    /// <param name="level">
    /// Whether it is about where the point is seen from above: heights hardly count then, and only ground not far above or
    /// below. Neighbouring polygons do not quite agree on the height of the edge between them.
    /// </param>
    internal GroundPlace? Locate(Double3 point, double maxDistance, int? region = null, bool level = false)
    {
        GroundPlace? best = null;
        double bestSquared = maxDistance * maxDistance;
        if (!(bestSquared >= 0) || !double.IsFinite(point.LengthSquared()))
        {
            return null;
        }

        // Looks at the squares around the point's in growing rings, until the next ring is further away than what is found.
        double column = Math.Floor((point.X - _lowX) / SquareSize);
        double row = Math.Floor((point.Y - _lowY) / SquareSize);
        double lastRing = Math.Max(Math.Max(column, _columns - 1 - column), Math.Max(row, _rows - 1 - row));
        double firstRing = Math.Max(0, Math.Max(Math.Max(-column, column - (_columns - 1)), Math.Max(-row, row - (_rows - 1))));
        for (double ring = firstRing; ring <= lastRing; ring++)
        {
            double gap = Math.Max(0, ring - 1) * SquareSize;
            if (gap * gap > bestSquared)
            {
                break;
            }

            for (double y = Math.Max(0, row - ring); y <= Math.Min(_rows - 1, row + ring); y++)
            {
                // The first and the last row of a ring are whole; of the others only the two ends belong to it.
                double step = ring == 0 || Math.Abs(y - row) >= ring ? 1 : 2 * ring;
                for (double x = column - ring; x <= column + ring; x += step)
                {
                    if (x >= 0 && x < _columns)
                    {
                        LocateInSquare((int)((y * _columns) + x), point, region, level, ref best, ref bestSquared);
                    }
                }
            }
        }

        return best;
    }

    /// <summary>Which region a polygon is in: two polygons can be reached from each other only within one region.</summary>
    internal int RegionOf(int polygon) => _regions[polygon];

    /// <summary>Whether a region is large enough for the agent to walk around on, unlike the top of a rock.</summary>
    internal bool IsRoomy(int region) => _roomy.Contains(region);

    /// <summary>The numbers of the crossings out of a polygon: first those over its edges, then its passages and links.</summary>
    /// <param name="polygon">The polygon.</param>
    /// <param name="index">Which of them, from zero.</param>
    /// <param name="crossing">The crossing's number (<see cref="Crossing"/>).</param>
    /// <returns>False past the last one.</returns>
    internal bool TryCrossing(int polygon, int index, out int crossing)
    {
        GroundPolygon shape = _mesh.Polygons[polygon];
        int opening = _openingStarts[polygon] + index - shape.CornerCount;
        crossing = index < shape.CornerCount ? shape.FirstCorner + index : _mesh.CornerVertices.Length + opening;
        return index < shape.CornerCount || opening < _openingStarts[polygon + 1];
    }

    /// <summary>A crossing by its number; one over an edge without a way across leads to <see cref="GroundNavigationMesh.NoNeighbour"/>.</summary>
    /// <param name="polygon">The polygon it leaves.</param>
    /// <param name="number">The number (<see cref="TryCrossing"/>).</param>
    internal GroundCrossing Crossing(int polygon, int number)
    {
        if (number >= _mesh.CornerVertices.Length)
        {
            return _openings[number - _mesh.CornerVertices.Length];
        }

        int neighbour = _mesh.CornerNeighbours[number];
        return neighbour != GroundNavigationMesh.NoNeighbour && IsOpen(neighbour)
            ? new GroundCrossing(neighbour, Corner(number), Corner(NextCorner(_mesh.Polygons[polygon], number)), false)
            : new GroundCrossing(GroundNavigationMesh.NoNeighbour, default, default, false);
    }

    /// <summary>The polygons whose bounds touch a box. Looks at every polygon: for use while a map is prepared.</summary>
    /// <param name="low">The lowest corner of the box.</param>
    /// <param name="high">Its highest corner.</param>
    /// <returns>The polygons.</returns>
    internal IEnumerable<int> Touching(Double3 low, Double3 high)
    {
        for (int polygon = 0; polygon < _mesh.Polygons.Length; polygon++)
        {
            (Double3 lowest, Double3 highest) = Bounds(_mesh.Polygons[polygon]);
            if (lowest.X <= high.X && highest.X >= low.X && lowest.Y <= high.Y && highest.Y >= low.Y && lowest.Z <= high.Z && highest.Z >= low.Z)
            {
                yield return polygon;
            }
        }
    }

    private static int NextCorner(GroundPolygon polygon, int corner) => corner + 1 < polygon.FirstCorner + polygon.CornerCount ? corner + 1 : polygon.FirstCorner;

    // The area of a polygon seen from above, in square centimetres.
    private double Area(int number)
    {
        GroundPolygon polygon = _mesh.Polygons[number];
        double twice = 0;
        for (int corner = polygon.FirstCorner + 1; corner + 1 < polygon.FirstCorner + polygon.CornerCount; corner++)
        {
            twice += Turn(Corner(polygon.FirstCorner), Corner(corner), Corner(corner + 1));
        }

        return Math.Abs(twice) / 2;
    }

    // Twice the area of the triangle, positive when the third point is to the left of the line from the first to the second.
    private static double Turn(Double3 from, Double3 to, Double3 point) => ((to.X - from.X) * (point.Y - from.Y)) - ((to.Y - from.Y) * (point.X - from.X));

    // How far along a segment the point is nearest to seen from above, from 0 to 1.
    private static double Along(Double3 start, Double3 end, Double3 point)
    {
        (double x, double y) = (end.X - start.X, end.Y - start.Y);
        double lengthSquared = (x * x) + (y * y);
        return lengthSquared > 0 ? Math.Clamp((((point.X - start.X) * x) + ((point.Y - start.Y) * y)) / lengthSquared, 0, 1) : 0;
    }

    private static (double LowX, double LowY, int Columns, int Rows) Extent(GroundNavigationMesh mesh)
    {
        if (mesh.Vertices.IsEmpty)
        {
            return (0, 0, 1, 1);
        }

        Vector3 low = mesh.Vertices.Aggregate(Vector3.Min);
        Vector3 high = mesh.Vertices.Aggregate(Vector3.Max);
        return (low.X, low.Y, checked((int)(((double)high.X - low.X) / SquareSize) + 1), checked((int)(((double)high.Y - low.Y) / SquareSize) + 1));
    }

    // Sorts items by the group each belongs to: where each group starts, with one more start for the end, and the values.
    private static (int[] Starts, TValue[] Values) Group<TItem, TValue>(List<TItem> items, int groups, Func<TItem, int> groupOf, Func<TItem, TValue> valueOf)
    {
        int[] starts = new int[groups + 1];
        foreach (TItem item in items)
        {
            starts[groupOf(item) + 1]++;
        }

        for (int group = 0; group < groups; group++)
        {
            starts[group + 1] += starts[group];
        }

        int[] next = starts[..groups];
        TValue[] values = new TValue[items.Count];
        foreach (TItem item in items)
        {
            values[next[groupOf(item)]++] = valueOf(item);
        }

        return (starts, values);
    }

    private Double3 Corner(int corner) => Double3.From(_mesh.Vertices[_mesh.CornerVertices[corner]]);

    private bool IsOpen(int polygon) => _mesh.Polygons[polygon].Flags != 0;

    private (Double3 Low, Double3 High) Bounds(GroundPolygon polygon)
    {
        Double3 low = Corner(polygon.FirstCorner);
        Double3 high = low;
        for (int corner = polygon.FirstCorner + 1; corner < polygon.FirstCorner + polygon.CornerCount; corner++)
        {
            (low, high) = (Double3.Min(low, Corner(corner)), Double3.Max(high, Corner(corner)));
        }

        return (low, high);
    }

    private (int[] Starts, int[] Polygons) SortIntoSquares()
    {
        List<(int Square, int Polygon)> squares = [];
        for (int polygon = 0; polygon < _mesh.Polygons.Length; polygon++)
        {
            if (!IsOpen(polygon))
            {
                continue;
            }

            (Double3 low, Double3 high) = Bounds(_mesh.Polygons[polygon]);
            for (int row = (int)((low.Y - _lowY) / SquareSize); row <= (int)((high.Y - _lowY) / SquareSize); row++)
            {
                for (int column = (int)((low.X - _lowX) / SquareSize); column <= (int)((high.X - _lowX) / SquareSize); column++)
                {
                    squares.Add(((row * _columns) + column, polygon));
                }
            }
        }

        return Group(squares, checked(_columns * _rows), entry => entry.Square, entry => entry.Polygon);
    }

    private void LocateInSquare(int square, Double3 point, int? region, bool level, ref GroundPlace? best, ref double bestSquared)
    {
        for (int index = _squareStarts[square]; index < _squareStarts[square + 1]; index++)
        {
            int polygon = _squarePolygons[index];
            if (region is { } wanted && _regions[polygon] != wanted)
            {
                continue;
            }

            Double3 place = NearestOn(_mesh.Polygons[polygon], point);
            if ((place with { Z = point.Z } - point).LengthSquared() > bestSquared)
            {
                continue;
            }

            place = place with { Z = HeightAt(_mesh.Polygons[polygon], place) };
            Double3 way = place - point;
            if (level)
            {
                if (Math.Abs(way.Z) > _levelReach)
                {
                    continue;
                }

                way = way with { Z = way.Z * LevelShare };
            }

            double squared = way.LengthSquared();
            if (squared < bestSquared || (best is null && squared <= bestSquared))
            {
                (best, bestSquared) = (new GroundPlace(polygon, place), squared);
            }
        }
    }

    // The place on a polygon that is nearest to a point seen from above; its height is only right on an edge that is straight.
    private Double3 NearestOn(GroundPolygon polygon, Double3 point)
    {
        bool inside = true;
        Double3 nearest = default;
        double nearestSquared = double.PositiveInfinity;
        for (int corner = polygon.FirstCorner; corner < polygon.FirstCorner + polygon.CornerCount; corner++)
        {
            Double3 start = Corner(corner);
            Double3 end = Corner(NextCorner(polygon, corner));
            inside &= Turn(start, end, point) <= 0;
            Double3 place = start + ((end - start) * Along(start, end, point));
            double squared = ((place.X - point.X) * (place.X - point.X)) + ((place.Y - point.Y) * (place.Y - point.Y));
            if (squared < nearestSquared)
            {
                (nearest, nearestSquared) = (place, squared);
            }
        }

        return inside ? point with { Z = nearest.Z } : nearest;
    }

    // The height of a polygon at a place on it: that of the triangle the place is in, or least outside of. A polygon
    // without triangles is cut into those of its first corner and each edge.
    private double HeightAt(GroundPolygon polygon, Double3 place)
    {
        double height = place.Z;
        double least = double.PositiveInfinity;
        int count = polygon.TriangleCount == 0 ? polygon.CornerCount - 2 : polygon.TriangleCount;
        for (int index = 0; index < count && least > 0; index++)
        {
            GroundTriangle triangle = polygon.TriangleCount == 0
                ? new GroundTriangle(0, (byte)(index + 1), (byte)(index + 2))
                : _mesh.Triangles[polygon.FirstTriangle + index];
            Double3 first = End(polygon, triangle.First);
            Double3 second = End(polygon, triangle.Second);
            Double3 third = End(polygon, triangle.Third);
            double area = Turn(first, second, third);
            if (area == 0)
            {
                continue;
            }

            double secondShare = Turn(third, first, place) / area;
            double thirdShare = Turn(first, second, place) / area;
            double outside = Math.Max(0, Math.Max(-Math.Min(secondShare, thirdShare), secondShare + thirdShare - 1));
            if (outside < least)
            {
                (least, height) = (outside, first.Z + ((second.Z - first.Z) * Math.Clamp(secondShare, 0, 1)) + ((third.Z - first.Z) * Math.Clamp(thirdShare, 0, 1)));
            }
        }

        return height;
    }

    // An end of one of a polygon's triangles: one of its corners or, past those, of its height points.
    private Double3 End(GroundPolygon polygon, int end) => end < polygon.CornerCount
        ? Corner(polygon.FirstCorner + end)
        : Double3.From(_mesh.HeightPoints[polygon.FirstHeightPoint + end - polygon.CornerCount]);

    // Each passage both ways, over the part of the edge it leaves by that the other edge covers and is no ledge from.
    private List<(int From, GroundCrossing Crossing)> PassageCrossings()
    {
        List<(int From, GroundCrossing Crossing)> crossings = [];
        if (_mesh.Passages.IsEmpty)
        {
            return crossings;
        }

        int[] polygonOf = new int[_mesh.CornerVertices.Length];
        for (int polygon = 0; polygon < _mesh.Polygons.Length; polygon++)
        {
            Array.Fill(polygonOf, polygon, _mesh.Polygons[polygon].FirstCorner, _mesh.Polygons[polygon].CornerCount);
        }

        foreach (GroundPassage passage in _mesh.Passages)
        {
            Add(passage.Corner, passage.OtherCorner);
            Add(passage.OtherCorner, passage.Corner);
        }

        return crossings;

        void Add(int from, int to)
        {
            (int leaves, int enters) = (polygonOf[from], polygonOf[to]);
            if (!IsOpen(leaves) || !IsOpen(enters))
            {
                return;
            }

            Double3 start = Corner(from);
            Double3 way = Corner(NextCorner(_mesh.Polygons[leaves], from)) - start;
            double first = Along(start, start + way, Corner(to));
            double second = Along(start, start + way, Corner(NextCorner(_mesh.Polygons[enters], to)));
            (Double3 left, Double3 right) = (start + (way * Math.Min(first, second)), start + (way * Math.Max(first, second)));
            (double low, double high) = LevelPart(StepBetween(leaves, enters, left), StepBetween(leaves, enters, right));
            crossings.Add((leaves, new GroundCrossing(enters, left + ((right - left) * low), left + ((right - left) * high), false)));
        }

        double StepBetween(int leaves, int enters, Double3 place) => HeightAt(_mesh.Polygons[enters], place) - HeightAt(_mesh.Polygons[leaves], place);
    }

    // Two edges can meet at one end and be a cliff apart at the other. Given the step between them at either end, the
    // shares along them that the part no higher than a step can be begins and ends at; an end itself when no part is.
    private (double Low, double High) LevelPart(double first, double last)
    {
        double limit = JoinedSteps * _mesh.Agent.StepHeight;
        if (Math.Abs(first) <= limit && Math.Abs(last) <= limit)
        {
            return (0, 1);
        }

        double below = Math.Clamp((-limit - first) / (last - first), 0, 1);
        double above = Math.Clamp((limit - first) / (last - first), 0, 1);
        return (Math.Min(below, above), Math.Max(below, above));
    }

    // The links wide enough for the mesh's agent whose ends both have ground near them, in the directions they can be taken.
    private void AddLinks(List<(int From, GroundCrossing Crossing)> crossings)
    {
        foreach (GroundLink link in _mesh.Links)
        {
            if (link.Radius < _mesh.Agent.Radius)
            {
                continue;
            }

            if (Locate(Double3.From(link.Start), link.Radius) is not { } start || Locate(Double3.From(link.End), link.Radius) is not { } end)
            {
                continue;
            }

            crossings.Add((start.Polygon, new GroundCrossing(end.Polygon, start.Position, end.Position, true)));
            if (link.TwoWay)
            {
                crossings.Add((end.Polygon, new GroundCrossing(start.Polygon, end.Position, start.Position, true)));
            }
        }
    }

    // Joins the polygons that any crossing leads between. A link that can be taken one way only joins its ends too: then a
    // region may hold places that cannot be reached, and only a search tells.
    private int[] Regions()
    {
        int[] parents = [.. Enumerable.Range(0, _mesh.Polygons.Length)];
        for (int polygon = 0; polygon < parents.Length; polygon++)
        {
            for (int index = 0; IsOpen(polygon) && TryCrossing(polygon, index, out int number); index++)
            {
                int neighbour = Crossing(polygon, number).Polygon;
                if (neighbour != GroundNavigationMesh.NoNeighbour)
                {
                    parents[Root(neighbour)] = Root(polygon);
                }
            }
        }

        return [.. parents.Select((_, polygon) => Root(polygon))];

        int Root(int polygon)
        {
            while (parents[polygon] != polygon)
            {
                polygon = parents[polygon] = parents[parents[polygon]];
            }

            return polygon;
        }
    }
}

/// <summary>A place on a ground mesh.</summary>
/// <param name="Polygon">The polygon it is on.</param>
/// <param name="Position">Where it is.</param>
internal readonly record struct GroundPlace(int Polygon, Double3 Position);

/// <summary>A way out of a polygon into another one.</summary>
/// <param name="Polygon">The polygon it leads to.</param>
/// <param name="Left">The left end of the opening, seen by who leaves through it; where a link starts.</param>
/// <param name="Right">The right end of the opening; where a link ends.</param>
/// <param name="IsLink">Whether it is a link, taken from its start to its end, rather than an opening.</param>
internal readonly record struct GroundCrossing(int Polygon, Double3 Left, Double3 Right, bool IsLink);
