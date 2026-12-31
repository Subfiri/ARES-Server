using System.Numerics;
using Ares.Common.Maps;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.World;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

public sealed class GroundNavigationReaderTests
{
    private const string MapPackage = "/Game/Maps/Test_P";
    private const string CellPackage = MapPackage + "/_Generated_/CELL";
    private const string AgentClass = "/Script/Angelscript.EmbarkConstructableRecastNavMesh_XS";
    private const ushort Wall = 0;
    private const ushort GreaterX = 0x8000;
    private const ushort LesserX = 0x8004;
    private const byte TwoWay = 0xC0;

    [Fact]
    public void Tiles_are_joined_in_world_axes()
    {
        RecastMeshData data = RecastMeshData.Read(Mesh(Tiles()));
        Assert.Equal(3, data.TileCount);
        Assert.Equal(2, data.StoredLinkCount);
        GroundNavigationMesh mesh = data.ToMesh("XS");

        Assert.Equal(new GroundAgent("XS", 50, 100, 40), mesh.Agent);
        Assert.Equal(4, mesh.Polygons.Length);
        Assert.Equal(new GroundPolygon(0, 3, 0, 0, 0, 0, 63, 1), mesh.Polygons[0]);
        Assert.Equal(new GroundPolygon(6, 4, 0, 1, 0, 4, 63, 1), mesh.Polygons[2]);
        Assert.Equal([new Vector3(0, 0, 10), new Vector3(0, -100, 10), new Vector3(-100, -100, 10)], Corners(mesh, 0));
        Assert.Equal([-1, -1, 1, 0, -1, -1], mesh.CornerNeighbours[..6]);
        Assert.All(mesh.CornerNeighbours[6..], neighbour => Assert.Equal(GroundNavigationMesh.NoNeighbour, neighbour));
        Assert.Equal([new Vector3(-150, -50, 70)], mesh.HeightPoints);
        Assert.Equal(new GroundTriangle(0, 1, 4), mesh.Triangles[0]);

        // The layer 5 m up is not joined, and the link both layers hold is there once.
        Assert.Equal([new GroundPassage(4, 6)], mesh.Passages);
        Assert.Equal([new GroundLink(new Vector3(-10, -10, 10), new Vector3(-10, -400, 10), 200, true, 2, 0x8000)], mesh.Links);
    }

    [Fact]
    public void The_mesh_of_an_agent_size_is_found_in_the_map_s_cells()
    {
        MapGroundNavigation navigation = Read(Actor(Mesh(Tiles())), ["XS", "L"]);

        Assert.Equal("Test_P", navigation.MapName);
        Assert.Equal(4, Assert.Single(navigation.Meshes).Polygons.Length);
        Assert.NotNull(navigation.For("XS"));
        Assert.Null(navigation.For("L"));
        Assert.Empty(Read(Actor(Mesh(Tiles())), ["L"]).Meshes);

        // Some maps store the settings the mesh was once built with beside it.
        Assert.Equal(4, Assert.Single(Read(Actor(Mesh(Tiles()), oldSettings: true), ["XS"]).Meshes).Polygons.Length);
    }

    [Fact]
    public void A_mesh_left_from_an_earlier_build_of_the_map_is_passed_over()
    {
        byte[] outdated = Actor(Mesh(Tiles(), version: 26));
        Assert.Equal(4, Assert.Single(Read(Actor(Mesh(Tiles())), ["XS"], inMap: outdated).Meshes).Polygons.Length);
        Assert.Contains("only mesh for XS", Assert.Throws<InvalidDataException>(() => Read(outdated, ["XS"])).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unexpected_format_is_refused()
    {
        byte[] mesh = Mesh(Tiles());
        Assert.Contains("version 28", Assert.Throws<InvalidDataException>(() => RecastMeshData.Read(Mesh(Tiles(), version: 28))).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => RecastMeshData.Read(mesh.AsSpan(..^1)));
        Assert.Throws<InvalidDataException>(() => RecastMeshData.Read([.. mesh, 0]));
        Assert.Contains("not supported", Error([Tile(0, 0, 0, [Square(0, Wall)], linkMarks: 0x40)]), StringComparison.Ordinal);
        Assert.Contains("does not fit", Error([Tile(0, 0, 0, [Square(0, 9)])]), StringComparison.Ordinal);
        Assert.Contains("does not fit", Error([Tile(0, 0, 0, [Square(0, 0x8001)])]), StringComparison.Ordinal);
        Assert.Contains("does not fit", Error([Tile(0, 0, 0, [Square(0, Wall)], ground: [new Polygon([0, 1, 9], [0, 0, 0])])]), StringComparison.Ordinal);

        // An actor for another size, with a member that is not known, or twice in one map.
        Assert.Contains("not for its agent", Assert.Throws<InvalidDataException>(() => Read(Actor(mesh, radius: 80), ["XS"])).Message, StringComparison.Ordinal);
        Assert.Contains("unexpected member 90", Assert.Throws<InvalidDataException>(() => Read(Actor(mesh, extraMember: true), ["XS"])).Message, StringComparison.Ordinal);
        Assert.Contains("a second mesh", Assert.Throws<InvalidDataException>(() => Read(Actor(mesh), ["XS"], inMap: Actor(mesh))).Message, StringComparison.Ordinal);
        return;

        static string Error(byte[][] tiles) => Assert.Throws<InvalidDataException>(() => RecastMeshData.Read(Mesh(tiles))).Message;
    }

    private static Vector3[] Corners(GroundNavigationMesh mesh, int polygon) =>
        [.. mesh.CornerVertices.Skip(mesh.Polygons[polygon].FirstCorner).Take(mesh.Polygons[polygon].CornerCount).Select(vertex => mesh.Vertices[vertex])];

    // Two triangles in one tile, a square with a rise in its middle in the tile beside it, and another square 5 m above that one.
    private static byte[][] Tiles() =>
    [
        Tile(0, 0, 0, [(0, 10, 0), (0, 10, 100), (100, 10, 100), (100, 10, 0)], ground: [new Polygon([0, 1, 2], [0, 0, 2]), new Polygon([0, 2, 3], [1, GreaterX, 0])], linkMarks: TwoWay),
        Tile(1, 0, 0, [Square(30, LesserX)], heightPoint: (150, 70, 50)),
        Tile(1, 0, 1, [Square(530, LesserX)], linkMarks: TwoWay),
    ];

    // A square in the second tile whose first edge names what is given.
    private static SquareOf Square(double height, ushort firstEdge) => new(height, firstEdge);

    private static byte[] Tile(int x, int y, ushort layer, SquareOf[] square, Polygon[]? ground = null, (double, double, double)? heightPoint = null, byte? linkMarks = null) =>
        Tile(x, y, layer, [(100, square[0].Height, 20), (100, square[0].Height, 80), (200, square[0].Height, 80), (200, square[0].Height, 20)],
            ground ?? [new Polygon([0, 1, 2, 3], [square[0].FirstEdge, 0, 0, 0])], heightPoint, linkMarks);

    private static byte[] Tile(int x, int y, ushort layer, (double X, double Y, double Z)[] vertices, Polygon[] ground, (double X, double Y, double Z)? heightPoint = null, byte? linkMarks = null)
    {
        ushort links = (ushort)(linkMarks is null ? 0 : 1);
        ushort polygons = (ushort)(ground.Length + links);
        ushort points = (ushort)(heightPoint is null ? 0 : 1);
        ushort triangles = (ushort)(points * 4);
        ushort vertexCount = (ushort)(vertices.Length + (2 * links));
        MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        foreach (ushort count in (ReadOnlySpan<ushort>)[vertexCount, polygons, 9, (ushort)ground.Length, points, triangles, 0, links, 0, 1, 7])
        {
            writer.Write(count);
        }

        writer.Write(x);
        writer.Write(y);
        writer.Write(layer);
        foreach (ushort count in (ReadOnlySpan<ushort>)[polygons, vertexCount, 9, (ushort)ground.Length, points, triangles, 0, links, (ushort)ground.Length])
        {
            writer.Write(count);
        }

        writer.Write((byte)1);
        writer.Write(new byte[6 * sizeof(double)]);
        foreach (ushort count in (ReadOnlySpan<ushort>)[1, 0, polygons, vertexCount])
        {
            writer.Write(count);
        }

        (double, double, double) linkStart = (10, 10, 10);
        (double, double, double) linkEnd = (10, 10, 400);
        foreach ((double, double, double) vertex in linkMarks is null ? vertices : [.. vertices, linkStart, linkEnd])
        {
            WriteVector(writer, vertex);
        }

        foreach (Polygon polygon in ground)
        {
            WritePolygon(writer, polygon, 1, 63);
        }

        if (linkMarks is not null)
        {
            WritePolygon(writer, new Polygon([(ushort)vertices.Length, (ushort)(vertices.Length + 1)], [0, 0]), 0x8000, (1 << 6) | 2);
        }

        for (int index = 0; index < ground.Length; index++)
        {
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((byte)points);
            writer.Write((byte)triangles);
        }

        if (heightPoint is { } point)
        {
            WriteVector(writer, point);
            writer.Write([0, 1, 4, 1, 1, 2, 4, 1, 2, 3, 4, 1, 3, 0, 4, 1]);
        }

        if (linkMarks is { } marks)
        {
            WriteVector(writer, linkStart);
            WriteVector(writer, linkEnd);
            writer.Write(200.0);
            writer.Write((ushort)ground.Length);
            writer.Write(marks);
            writer.Write((byte)0x80);
            writer.Write(77UL);
            writer.Write(200.0);
        }

        // One cluster, each polygon's cluster, and no build cache.
        writer.Write(new byte[3 * sizeof(double)]);
        writer.Write(new byte[ground.Length * sizeof(ushort)]);
        writer.Write(0);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteVector(BinaryWriter writer, (double X, double Y, double Z) value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
    }

    private static void WritePolygon(BinaryWriter writer, Polygon polygon, ushort flags, byte kindAndArea)
    {
        writer.Write(0U);
        foreach (ushort[] values in (ushort[][])[polygon.Vertices, polygon.Edges])
        {
            for (int corner = 0; corner < 6; corner++)
            {
                writer.Write(corner < values.Length ? values[corner] : (ushort)0);
            }
        }

        writer.Write(flags);
        writer.Write((byte)polygon.Vertices.Length);
        writer.Write(kindAndArea);
    }

    private static byte[] Mesh(byte[][] tiles, uint version = 27)
    {
        MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        writer.Write(tiles.Length);
        foreach (double value in (ReadOnlySpan<double>)[0, 0, 0, 100, 100])
        {
            writer.Write(value);
        }

        writer.Write(16);
        writer.Write(int.MaxValue);
        foreach (double value in (ReadOnlySpan<double>)[100, 50, 40, 0.025, 0.05, 0.1])
        {
            writer.Write(value);
        }

        for (int index = 0; index < tiles.Length; index++)
        {
            writer.Write((ulong)index << 31);
            writer.Write(1);
            writer.Write(tiles[index]);
        }

        writer.Flush();
        return [.. BitConverter.GetBytes(version), .. BitConverter.GetBytes((int)stream.Length + sizeof(int)), .. stream.ToArray()];
    }

    // The payload of a placed mesh actor: its properties, the actor's native data and the mesh.
    private static byte[] Actor(byte[] mesh, float radius = 50, bool extraMember = false, bool oldSettings = false)
    {
        int[] first = oldSettings ? [28, 29, 30, 31] : [];
        int[] later = oldSettings ? [37, 38, 41, 44] : [];
        int[] extra = extraMember ? [90] : [];
        byte[] step = oldSettings
            ? [.. PropertyBlocks.Header(0, 1, 2), .. BitConverter.GetBytes(19f), .. BitConverter.GetBytes(10f), .. BitConverter.GetBytes(40f)]
            : [.. PropertyBlocks.Header(2), .. BitConverter.GetBytes(40f)];
        byte[] agent =
        [
            .. PropertyBlocks.Header(0, 1, 2, 3, 4, 5, 6, 8, 11), .. PropertyBlocks.Name(0), 0, 255, 140, 164, .. PropertyBlocks.Vector(50, 50, 200), .. new byte[20],
            .. BitConverter.GetBytes(radius), .. BitConverter.GetBytes(100f), .. BitConverter.GetBytes(40f), .. new byte[20], 1,
        ];
        byte[] areas = [1, 0, 0, 0, .. PropertyBlocks.Header(0, 1, 2), .. PropertyBlocks.String("NavArea_Default"), 63, 0, 0, 0, 0, 0, 0, 0];
        const int Root = 95 + ActorMembers.RootComponent;
        return
        [
            .. PropertyBlocks.Header([.. first, 32, 33, 34, 35, 36, .. later, 84, .. extra, 94, Root]), .. Values(first),
            .. step, .. step, .. step, .. BitConverter.GetBytes(radius), .. BitConverter.GetBytes(100f), .. Values(later), .. agent, .. areas, 1, 0, 0, 0,
            .. BitConverter.GetBytes(PlacedActorNativeData.FirstWord), .. BitConverter.GetBytes(PlacedActorNativeData.SecondWord), .. PropertyBlocks.String("Mesh-XSAgent"),
            .. new byte[PlacedActorNativeData.TailSize], .. mesh,
        ];

        static byte[] Values(int[] members) => [.. members.SelectMany(BitConverter.GetBytes)];
    }

    // Reads a map whose one cell holds the actor.
    private static MapGroundNavigation Read(byte[] actor, string[] agents, byte[]? inMap = null)
    {
        Dictionary<string, CookedPackage> packages = new() { [MapPackage] = Level(MapPackage, inMap), [CellPackage] = Level(CellPackage, actor) };
        MapLevels levels = new(packages[MapPackage], [CellPackage], [], [], [new MapCell(MapPackage, []), new MapCell(CellPackage, [])]);
        return GroundNavigationReader.Read(new PackageCache(packages.GetValueOrDefault, _ => null), 1, levels, agents);
    }

    private static CookedPackage Level(string path, byte[]? actor)
    {
        List<(string Name, PackageObjectIndex Outer, PackageObjectIndex Class, ulong PublicHash, byte[] Payload)> exports =
        [
            ("Test_P", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(MapWorldClasses.World), 0, [0]),
            ("PersistentLevel", PackageObjectIndex.FromExport(0), PackageObjectIndex.FromScriptPath(MapWorldClasses.Level), 0, [0]),
        ];
        if (actor is not null)
        {
            exports.Add(("Mesh", PackageObjectIndex.FromExport(1), PackageObjectIndex.FromScriptPath(AgentClass), 0, actor));
        }

        return CookedPackage.Parse(SyntheticArchives.Package(path, exports));
    }

    private readonly record struct Polygon(ushort[] Vertices, ushort[] Edges);

    private readonly record struct SquareOf(double Height, ushort FirstEdge);
}
