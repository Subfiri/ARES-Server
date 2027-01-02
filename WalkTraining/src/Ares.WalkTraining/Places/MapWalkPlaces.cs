using System.Text.Json;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;

namespace Ares.WalkTraining.Places;

/// <summary>A stretch of a map that an ARC walks over in raids.</summary>
/// <param name="Map">The map's world name.</param>
/// <param name="Way">The corners of the way.</param>
/// <param name="Spots">How hard it is, place after place.</param>
public sealed record MapStretch(string Map, IReadOnlyList<Vector3D> Way, IReadOnlyList<GroundSpotHardness> Spots);

/// <summary>Stretches of a map's ground, where the ARC walks in raids too. They come from each person's own game data.</summary>
public static class MapWalkPlaces
{
    // How many stretches, and how long they may be, in centimetres.
    private const int Stretches = 3;
    private const double Shortest = 6000;
    private const double Longest = 15000;

    /// <summary>How many of the hardest stretches walks are measured at.</summary>
    public const int Measured = 10;

    // How long the stretches are that are surveyed, and the shortest rest that counts as one, in centimetres.
    private const double Surveyed = 6000;
    private const double LeastSurveyed = 3000;

    // How far from the route of its spawner the ground it walks on may be, in centimetres.
    private const double Reach = 2500;

    // It has as long as it takes at this speed, in centimetres per second, and a little to get going.
    private const double LeastSpeed = 100;
    private const double StartSeconds = 20;

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Finds stretches along the routes of an ARC's spawners: the same ones every time.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="data">The game data, and the spawners.</param>
    /// <param name="map">The map's world name.</param>
    /// <returns>The stretches.</returns>
    /// <exception cref="GameDataException">The game data lacks the map's collision or its ground for an ARC of that size.</exception>
    public static IReadOnlyList<WalkPlace> Of(WalkSubject subject, WalkData data, string map)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(data);
        CollisionWorld world = World(data, map);
        GroundNavigation paths = Paths(subject, data, map);
        List<WalkPlace> places = [];
        foreach (ArcSpawner spawner in Spawners(subject, data, map))
        {
            if (Stretch(paths, Stops(data, map, paths, spawner.Routes[0])) is not { } way)
            {
                continue;
            }

            places.Add(Place($"{map} {places.Count + 1}", way, world));
            if (places.Count == Stretches)
            {
                break;
            }
        }

        return places;
    }

    /// <summary>Measures the ground of a map wherever spawners send the ARC.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="data">The game data, and the spawners.</param>
    /// <param name="map">The map's world name.</param>
    /// <returns>The ways of all routes, cut into stretches.</returns>
    /// <exception cref="GameDataException">The game data lacks the map's collision or its ground for an ARC of that size.</exception>
    public static IReadOnlyList<MapStretch> Survey(WalkSubject subject, WalkData data, string map)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(data);
        string[] routes = [.. Spawners(subject, data, map).SelectMany(static spawner => spawner.Routes).Distinct(StringComparer.Ordinal)];
        if (routes.Length == 0)
        {
            return [];
        }

        ArcSurroundings ground = new(World(data, map), 0);
        GroundNavigation paths = Paths(subject, data, map);
        return
        [
            .. from route in routes
               let stops = Stops(data, map, paths, route)
               from leg in stops.Zip(stops.Skip(1))
               let way = (Vector3D[])[leg.First, .. paths.Find(leg.First, leg.Second)]
               from piece in Cut(way)
               select new MapStretch(map, piece, GroundSurvey.Measure(ground, piece)),
        ];
    }

    /// <summary>The steepest ground and the highest step the game's ground for an ARC of that size leads over.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="data">The game data.</param>
    /// <param name="map">The map's world name.</param>
    /// <returns>What of it is steeper than each share of the rest, in degrees, by its area, and the step in centimetres.</returns>
    public static (IReadOnlyList<double> Slopes, double Step) Allowed(WalkSubject subject, WalkData data, string map)
    {
        ArgumentNullException.ThrowIfNull(data);
        GroundNavigationMesh mesh = MeshOf(subject, data, map);
        List<(double Slope, double Area)> triangles = [];
        foreach (GroundPolygon polygon in mesh.Polygons.Where(static polygon => polygon.TriangleCount > 0))
        {
            foreach (GroundTriangle triangle in mesh.Triangles.AsSpan().Slice(polygon.FirstTriangle, polygon.TriangleCount))
            {
                (Double3 first, Double3 second, Double3 third) = (End(polygon, triangle.First), End(polygon, triangle.Second), End(polygon, triangle.Third));
                Double3 normal = Double3.Cross(second - first, third - first);
                double size = normal.Length();
                if (size > 1)
                {
                    triangles.Add((Math.Acos(Math.Clamp(Math.Abs(normal.Z) / size, 0, 1)) * 180 / Math.PI, size / 2));
                }
            }
        }

        triangles.Sort(static (one, other) => one.Slope.CompareTo(other.Slope));
        double all = triangles.Sum(static triangle => triangle.Area);
        return ([Share(0.5), Share(0.9), Share(0.99), Share(0.999)], mesh.Agent.StepHeight);

        Double3 End(GroundPolygon polygon, byte end)
        {
            System.Numerics.Vector3 place = end < polygon.CornerCount ? mesh.Vertices[mesh.CornerVertices[polygon.FirstCorner + end]] : mesh.HeightPoints[polygon.FirstHeightPoint + end - polygon.CornerCount];
            return new Double3(place.X, place.Y, place.Z);
        }

        double Share(double share)
        {
            double left = share * all;
            return triangles.First(triangle => (left -= triangle.Area) <= 0).Slope;
        }
    }

    /// <summary>Keeps stretches in a file of one's own, as they are part of the game.</summary>
    /// <param name="file">The file.</param>
    /// <param name="stretches">The stretches by their names.</param>
    public static void Save(string file, IEnumerable<(string Name, MapStretch Stretch)> stretches) =>
        File.WriteAllText(file, JsonSerializer.Serialize(stretches.Select(static one => new Kept(one.Name, one.Stretch.Map, one.Stretch.Way)), s_json));

    /// <summary>Loads stretches that were kept.</summary>
    /// <param name="file">The file.</param>
    /// <param name="data">The game data.</param>
    /// <returns>The places.</returns>
    public static IReadOnlyList<WalkPlace> Load(string file, WalkData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Kept[] kept = JsonSerializer.Deserialize<Kept[]>(File.ReadAllText(file), s_json) ?? [];
        return [.. kept.GroupBy(static one => one.Map).SelectMany(map =>
        {
            CollisionWorld world = World(data, map.Key);
            return map.Select(one => Place(one.Name, one.Way, world));
        })];
    }

    /// <summary>The ground of all maps to learn on, by how hard it is. None of it touches the stretches walks are measured at.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="data">The game data, and the spawners.</param>
    /// <returns>The stretches of each level, from the easiest to the hardest.</returns>
    public static IReadOnlyList<IReadOnlyList<WalkPlace>> ToLearn(WalkSubject subject, WalkData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        IReadOnlyList<MapStretch> stretches = Places.Survey.Of(subject, data)
            .ToLearn(Measured, [.. data.Game.Maps.SelectMany(map => Of(subject, data, map.WorldName).Select(place => (map.WorldName, place.Way)))]);
        Dictionary<string, CollisionWorld> worlds = stretches.Select(static stretch => stretch.Map).Distinct().ToDictionary(static map => map, map => World(data, map));
        WalkPlace[] places = [.. stretches.Select(stretch => Place(stretch.Map, stretch.Way, worlds[stretch.Map]))];
        return [.. Enumerable.Range(0, WalkGrounds.Levels).Select(level => places[(level * places.Length / WalkGrounds.Levels)..((level + 1) * places.Length / WalkGrounds.Levels)])];
    }

    private static WalkPlace Place(string name, IReadOnlyList<Vector3D> way, CollisionWorld world) => new(name, way, StartSeconds + (Length(way) / LeastSpeed)) { World = world, Ends = true };

    private static CollisionWorld World(WalkData data, string map) => new(MapCollisionLoader.Load(data.Directory, map, out string? problem) ?? throw new GameDataException(problem ?? map));

    private static GroundNavigationMesh MeshOf(WalkSubject subject, WalkData data, string map) =>
        data.Game.Map(map).GroundNavigation.Meshes.FirstOrDefault(mesh => mesh.Agent.Name == subject.Arc.GroundAgent)
        ?? throw new GameDataException($"The game data has no ground of {map} for the {subject.Arc.Name}");

    private static GroundNavigation Paths(WalkSubject subject, WalkData data, string map) => new(new GroundMesh(MeshOf(subject, data, map)));

    private static IEnumerable<ArcSpawner> Spawners(WalkSubject subject, WalkData data, string map) =>
        data.Content.ArcSpawners(data.Game)[map].Where(spawner => spawner.Routes.Count > 0 && spawner.EnemyTypes.Contains(subject.Arc.EnemyType));

    private static Vector3D[] Stops(WalkData data, string map, GroundNavigation paths, string route) =>
        [.. data.Game.Map(map).SplinePaths.First(path => path.Name == route).Points.Select(point => paths.Nearest(point, Reach)).OfType<Vector3D>()];

    // The first way between two stops that is neither too short nor too long.
    private static Vector3D[]? Stretch(GroundNavigation paths, Vector3D[] stops)
    {
        for (int from = 0; from < stops.Length; from++)
        {
            for (int to = from + 1; to < stops.Length; to++)
            {
                Vector3D[] way = [stops[from], .. paths.Find(stops[from], stops[to])];
                if (way.Length > 1 && Length(way) is > Shortest and < Longest)
                {
                    return way;
                }
            }
        }

        return null;
    }

    // Cuts a way into stretches of the same length; a rest that is too short is left out.
    private static IEnumerable<Vector3D[]> Cut(Vector3D[] way)
    {
        List<Vector3D> piece = [way[0]];
        double length = 0;
        for (int corner = 1; corner < way.Length; corner++)
        {
            Double3 from = Double3.From(way[corner - 1]);
            Double3 to = Double3.From(way[corner]);
            double left = (to - from).Length();
            while (length + left > Surveyed)
            {
                from += (to - from) * ((Surveyed - length) / left);
                left = (to - from).Length();
                piece.Add(from.ToVector3D());
                yield return [.. piece];
                piece = [from.ToVector3D()];
                length = 0;
            }

            piece.Add(way[corner]);
            length += left;
        }

        if (length > LeastSurveyed)
        {
            yield return [.. piece];
        }
    }

    private static double Length(IReadOnlyList<Vector3D> way) => way.Zip(way.Skip(1), static (from, to) => (Double3.From(to) - Double3.From(from)).Length()).Sum();

    private sealed record Kept(string Name, string Map, IReadOnlyList<Vector3D> Way);
}
