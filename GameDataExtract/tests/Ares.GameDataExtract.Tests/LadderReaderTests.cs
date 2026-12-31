using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using static Ares.GameDataExtract.Tests.PropertyBlocks;
using static Ares.GameDataExtract.Tests.SyntheticLevels;

namespace Ares.GameDataExtract.Tests;

/// <summary>Placed ladders read from made-up cells, ladder Blueprints and logic data.</summary>
public sealed class LadderReaderTests
{
    private const string CellPath = "/Game/Synthetic/Maps/Test/_Generated_/CELL";
    private const string LadderBlueprint = "/Game/Synthetic/BP_Ladder";
    private const string SharedData = "/Game/Synthetic/DA_SharedLogic";
    private const string OwnData = "/Game/Synthetic/DA_OwnLogic";
    private const string SharedLogic = "/Game/Synthetic/BP_SharedLogic";
    private const string OwnLogic = "/Game/Synthetic/BP_OwnLogic";
    private const string GeneratedClass = "/Script/Engine.BlueprintGeneratedClass";
    private const string LogicDataClass = "/Script/Angelscript.LadderLogicData";
    private const string Actor = "BP_Ladder_C_1";
    private const int Scene = SplineComponentMembers.ScenePart;
    private const int Curves = 1;
    private const string Layer = "DataLayer_A";

    private static readonly byte[] s_straight = [.. Header(0, 3), .. Positions(396), .. Distances(396)];

    [Fact]
    public void A_ladder_has_its_spline_top_its_transform_its_data_layer_and_the_logic_class_of_its_Blueprint()
    {
        (ImmutableArray<LadderPlacement> ladders, ArchetypeClass? logic) = Read(Spline(s_straight, Vector(0, -419.999997, 0)));

        Assert.Equal(new LadderPlacement(CellPath, Actor, 396, new Vector3D(10, 20, 30), -419.999997) { DataLayer = Layer }, Assert.Single(ladders));
        Assert.Equal(LogicClass(SharedLogic), logic);
    }

    [Fact]
    public void A_ladder_takes_the_curve_and_the_rotation_it_does_not_store_from_its_Blueprint()
    {
        byte[] distancesOnly = [.. Header(3), .. Distances(528)];
        LadderPlacement ladder = Assert.Single(Read(Spline(distancesOnly, null)).Ladders);

        Assert.Equal((528, 90), (ladder.SplineTop, ladder.Yaw));
    }

    [Fact]
    public void A_leaning_ladder_keeps_its_pitch_and_roll_without_rounding_left_overs()
    {
        LadderPlacement leaning = Assert.Single(Read(Spline(s_straight, Vector(1.448, 12, -1.4465))).Ladders);
        LadderPlacement upright = Assert.Single(Read(Spline(s_straight, Vector(1e-9, 12, -1e-9))).Ladders);

        Assert.Equal(new Rotator(1.448, 12, -1.4465), leaning.Rotation);
        Assert.Equal(new Rotator(0, 12, 0), upright.Rotation);
    }

    [Fact]
    public void A_ladder_in_a_level_the_map_places_is_where_that_puts_it()
    {
        LevelInstance placed = new(new PlacedLevel(CellPath, "CELL"), TransformMath.FromParts(new Vector3D(200000, 200000, 150000), default, Vector3D.One));

        LadderPlacement ladder = Assert.Single(Read(Spline(s_straight, Vector(0, 30, 0)), placed: placed).Ladders);

        Assert.Equal((new Vector3D(200010, 200020, 150030), 30, 396), (ladder.Location, ladder.Yaw, ladder.SplineTop));
    }

    [Fact]
    public void A_ladder_that_names_other_logic_data_has_that_class()
    {
        (ImmutableArray<LadderPlacement> ladders, ArchetypeClass? logic) = Read(Spline(s_straight, null), [.. Header(0), .. ImportReference(0)]);

        Assert.Equal(LogicClass(OwnLogic), Assert.Single(ladders).Logic);
        Assert.Equal(LogicClass(SharedLogic), logic);
    }

    [Fact]
    public void Ladders_the_server_would_place_or_climb_wrongly_are_rejected()
    {
        byte[] tangents = [.. Header(0, 3), .. Positions(396, mode: 2), .. Distances(396)];
        byte[] otherLength = [.. Header(0, 3), .. Positions(396), .. Distances(400)];
        byte[] scaled =
        [
            .. Header(Curves, Scene + SceneComponentMembers.RelativeLocation, Scene + SceneComponentMembers.RelativeScale3D), .. s_straight, .. Vector(10, 20, 30), .. Vector(1, 1, 2),
            .. new byte[ComponentNativeData.HeadSize],
        ];
        byte[] attached =
        [
            .. Header(Curves, Scene + SceneComponentMembers.AttachParent, Scene + SceneComponentMembers.RelativeLocation), .. s_straight, .. ExportReference(FirstExport + 2),
            .. Vector(10, 20, 30), .. new byte[ComponentNativeData.HeadSize],
        ];
        byte[] stopsAtTheTop = [.. Fragment(1, 1, zeroes: true, last: true), 1];

        Assert.Throws<InvalidDataException>(() => Read(Spline(tangents, null)));
        Assert.Throws<InvalidDataException>(() => Read(Spline(otherLength, null)));
        Assert.Throws<InvalidDataException>(() => Read(scaled));
        Assert.Throws<InvalidDataException>(() => Read(attached));
        Assert.Throws<InvalidDataException>(() => Read(Spline(s_straight, null), stopsAtTheTop));
    }

    /// <summary>
    /// The ladders of a cell that places one ladder with <paramref name="spline"/> and the spawning component
    /// <paramref name="spawning"/>. The cell is at the world's origin unless <paramref name="placed"/> puts it somewhere else.
    /// </summary>
    private static (ImmutableArray<LadderPlacement> Ladders, ArchetypeClass? Logic) Read(byte[] spline, byte[]? spawning = null, LevelInstance? placed = null)
    {
        CookedPackage cell = CookedPackage.Parse(SyntheticArchives.Package(CellPath,
            [
                .. WorldAndLevel,
                (Actor, PersistentLevel, Import(0), 0, []),
                ("LadderMeshSpline", PackageObjectIndex.FromExport(FirstExport), Script(SplineComponentMembers.ClassPath), 0, spline),
                ("LogicSpawner", PackageObjectIndex.FromExport(FirstExport), Script(LadderLogic.SpawningComponentClass), 0, spawning ?? Header()),
            ],
            importedPackages: [LadderBlueprint, OwnData],
            importedHashes: [1, 2, 3],
            imports: [Import(1)],
            templates: new Dictionary<int, PackageObjectIndex> { [FirstExport + 1] = Import(0, 1), [FirstExport + 2] = Import(0, 2) }));
        CookedPackage[] packages = [cell, Blueprint(), LogicData(SharedData, SharedLogic), LogicData(OwnData, OwnLogic), LogicBlueprint(SharedLogic), LogicBlueprint(OwnLogic)];
        Dictionary<PackageObjectIndex, string> scripts = new[] { SplineComponentMembers.ClassPath, LadderLogic.SpawningComponentClass, LogicDataClass, GeneratedClass }
            .ToDictionary(PackageObjectIndex.FromScriptPath);
        PackageCache cache = new(path => packages.SingleOrDefault(package => package.Name == path), scripts.GetValueOrDefault);
        LadderReader reader = new(new MapRuleSources(cache, ScriptLayouts.Current), new ComponentReader(cache, placed is null ? [] : [placed]).Scenes);
        reader.ReadCell(new MapCell(CellPath, [Layer]), cell);
        return reader.Build();
    }

    /// <summary>A ladder Blueprint whose spline has a 528 cm curve and a yaw of 90°, and whose spawning component names the shared logic data.</summary>
    private static CookedPackage Blueprint()
    {
        byte[] curves = [.. Header(0, 3), .. Positions(528), .. Distances(528)];
        return CookedPackage.Parse(SyntheticArchives.Package(LadderBlueprint,
            [
                ("BP_Ladder_C", PackageObjectIndex.Null, Script(GeneratedClass), 1, []),
                ("LadderMeshSpline_GEN_VARIABLE", PackageObjectIndex.FromExport(0), Script(SplineComponentMembers.ClassPath), 2, Spline(curves, Vector(0, 90, 0))),
                ("LogicSpawner_GEN_VARIABLE", PackageObjectIndex.FromExport(0), Script(LadderLogic.SpawningComponentClass), 3, [.. Header(0), .. ImportReference(0)]),
            ],
            importedPackages: [SharedData],
            importedHashes: [1],
            imports: [Import(0)]));
    }

    private static CookedPackage LogicData(string path, string logic) => CookedPackage.Parse(SyntheticArchives.Package(path,
        [("DA_Logic", PackageObjectIndex.Null, Script(LogicDataClass), 1, [.. Header(0), .. ImportReference(0)])],
        importedPackages: [logic],
        importedHashes: [1],
        imports: [Import(0)]));

    private static CookedPackage LogicBlueprint(string path) => CookedPackage.Parse(SyntheticArchives.Package(path,
        [
            ($"{Leaf(path)}_C", PackageObjectIndex.Null, Script(GeneratedClass), 1, []),
            ($"Default__{Leaf(path)}_C", PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 0, []),
            .. LadderLogic.InteractionComponents.Select(name => (name, PackageObjectIndex.FromExport(1), Script(LadderLogic.InteractionClass), 0UL, Array.Empty<byte>())),
        ]));

    private static ArchetypeClass LogicClass(string path) => new($"{path}.{Leaf(path)}_C", $"{path}.Default__{Leaf(path)}_C");

    private static string Leaf(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static PackageObjectIndex Script(string path) => PackageObjectIndex.FromScriptPath(path);

    /// <summary>A spline component at (10, 20, 30) with <paramref name="curves"/>, and <paramref name="rotation"/> when it stores one.</summary>
    private static byte[] Spline(byte[] curves, byte[]? rotation) =>
    [
        .. rotation is null
            ? Header(Curves, Scene + SceneComponentMembers.RelativeLocation)
            : Header(Curves, Scene + SceneComponentMembers.RelativeLocation, Scene + SceneComponentMembers.RelativeRotation),
        .. curves,
        .. Vector(10, 20, 30),
        .. rotation ?? [],
        .. new byte[ComponentNativeData.HeadSize],
    ];

    /// <summary>A position curve from the origin straight up to <paramref name="top"/>; its points have interpolation mode <paramref name="mode"/>.</summary>
    private static byte[] Positions(double top, byte mode = InterpCurveMembers.LinearMode) =>
        Curve([.. BitConverter.GetBytes(0f), .. Vector(0, 0, 0), mode], [.. BitConverter.GetBytes(1f), .. Vector(0, 0, top), mode]);

    /// <summary>The table from the distance along a spline of <paramref name="length"/> to the curve parameter.</summary>
    private static byte[] Distances(float length) =>
        Curve([.. BitConverter.GetBytes(0f), .. BitConverter.GetBytes(0f), 0], [.. BitConverter.GetBytes(length), .. BitConverter.GetBytes(1f), 0]);

    /// <summary>A curve of points that each store their parameter, value and interpolation mode.</summary>
    private static byte[] Curve(params byte[][] points) =>
        [.. Header(0), .. BitConverter.GetBytes(points.Length), .. points.SelectMany(point => (byte[])[.. Header(0, 1, 4), .. point])];
}
