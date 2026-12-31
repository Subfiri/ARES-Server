using System.Collections.Immutable;
using System.Numerics;
using Ares.Common.Maps;
using Ares.GameDataExtract.Cells;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.World;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using static Ares.GameDataExtract.Tests.PropertyBlocks;
using static Ares.GameDataExtract.Tests.SyntheticLevels;

namespace Ares.GameDataExtract.Tests;

/// <summary>Visibility blockers, and the cells of several data layers they and other placements lie in, read from a made-up map.</summary>
public sealed class VisibilityBlockerReaderTests
{
    private const string MapPath = "/Game/Synthetic/Maps/Test";
    private const string CellPath = $"{MapPath}/{RuntimeCellMembers.GeneratedFolder}/CELL";
    private const string MeshPath = "/Game/Synthetic/SM_Bush";
    private const string LayerA = "DataLayer_A";
    private const string LayerB = "DataLayer_B";
    private const string Tag = GameNames.SocketTags.AiVisibilityBlocker + ".Synthetic";

    private static readonly ImmutableArray<DataLayer> s_layers =
    [
        new(LayerA, "/Game/Layers/A.A", DataLayerRuntimeState.Unloaded),
        new(LayerB, "/Game/Layers/B.B", DataLayerRuntimeState.Unloaded),
    ];

    [Fact]
    public void A_cell_of_several_data_layers_gives_its_blockers_to_each_of_them()
    {
        (PackageCache packages, _) = Map();
        CookedPackage persistent = Assert.IsType<CookedPackage>(packages.Load(MapPath));
        MapLevels levels = new(persistent, [CellPath], s_layers, [], [.. MapCellReader.ReadCells(persistent, [MapPath, CellPath], s_layers)]);

        VisibilityBlockerData read = VisibilityBlockerReader.Read(packages, 1, levels);

        Assert.Equal(0, read.Failures);
        Assert.Equal([LayerA, LayerB], read.Blockers.DataLayers);
        Assert.Equal([Tag], read.Blockers.Tags);
        Assert.Equal([0, 1], read.Blockers.Blockers.Select(blocker => blocker.DataLayer));
        Assert.All(read.Blockers.Blockers, blocker => Assert.Equal(new Vector3(10, 20, 80), blocker.Location));
    }

    [Fact]
    public void A_cell_of_several_data_layers_that_places_no_loot_is_accepted()
    {
        (PackageCache packages, CookedPackage cell) = Map();
        MapCell layered = new(CellPath, [LayerA, LayerB]);
        ComponentReader components = new(packages);
        LootSocketReader sockets = new(components, packages, MapPath);
        PlacedLootReader containers = new(new MapRuleSources(packages, SyntheticLootScripts.Layouts()), components.Scenes, MapPath);

        sockets.ReadCell(layered, cell);
        containers.ReadCell(layered, cell);

        Assert.Throws<InvalidDataException>(() => MapCells.DataLayer(layered));
        Assert.Equal(LayerA, MapCells.DataLayer(layered with { DataLayers = [LayerA] }));
        Assert.Null(MapCells.DataLayer(layered with { DataLayers = ImmutableArray<string>.Empty }));
    }

    /// <summary>A map whose only cell belongs to both layers and places a mesh with a blocker socket 50 cm above it at (10, 20, 30).</summary>
    private static (PackageCache Packages, CookedPackage Cell) Map()
    {
        PackageObjectIndex layer = PackageObjectIndex.FromScriptPath("/Script/Engine.DataLayerInstance");
        byte[] runtimeCell =
        [
            .. Header(RuntimeCellMembers.DataLayers), .. Header(DataLayerNamesMembers.Unknown0, DataLayerNamesMembers.Names), 1, .. BitConverter.GetBytes(2), .. Name(1), .. Name(2),
        ];
        CookedPackage level = CookedPackage.Parse(SyntheticArchives.Package(MapPath,
        [
            (LayerA, PackageObjectIndex.Null, layer, 0, []),
            (LayerB, PackageObjectIndex.Null, layer, 0, []),
            ("CELL", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(RuntimeCellMembers.ClassPath), 0, runtimeCell),
        ]));
        byte[] component =
        [
            .. Header(StaticMeshComponentMembers.StaticMesh, StaticMeshComponentMembers.ScenePart + SceneComponentMembers.RelativeLocation), .. ImportReference(0), .. Vector(10, 20, 30),
            .. new byte[ComponentNativeData.HeadSize + ComponentNativeData.LodCountSize], .. ComponentNativeData.StaticMeshTrailer,
        ];
        CookedPackage cell = CookedPackage.Parse(SyntheticArchives.Package(CellPath,
            [
                .. WorldAndLevel,
                ("Bush_1", PersistentLevel, PackageObjectIndex.FromScriptPath("/Script/Engine.StaticMeshActor"), 0, []),
                ("StaticMeshComponent0", PackageObjectIndex.FromExport(FirstExport), PackageObjectIndex.FromScriptPath(StaticMeshComponentMembers.ClassPath), 0, component),
            ],
            importedPackages: [MeshPath],
            importedHashes: [1],
            imports: [Import(0)],
            templates: new Dictionary<int, PackageObjectIndex> { [FirstExport + 1] = PackageObjectIndex.FromScriptPath("/Script/Engine.Default__StaticMeshComponent") }));

        // Name map: the package path, the two export names, then the socket's name and tag.
        byte[] socket =
        [
            .. Header(StaticMeshSocketMembers.GameplayTags, 1 + StaticMeshSocketMembers.SocketName, 1 + StaticMeshSocketMembers.RelativeLocation),
            .. BitConverter.GetBytes(1), .. Name(4), .. Name(3), .. Vector(0, 0, 50), .. new byte[StaticMeshSocketMembers.NativeDataSize],
        ];
        CookedPackage mesh = CookedPackage.Parse(SyntheticArchives.Package(MeshPath,
            [
                ("SM_Bush", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(CollisionObjectClasses.StaticMesh), 1, []),
                ("Socket_0", PackageObjectIndex.FromExport(0), PackageObjectIndex.FromScriptPath(StaticMeshSocketMembers.GameplayTagSocketClassPath), 0, socket),
            ],
            extraNames: ["Blocker", Tag]));
        return (new PackageCache(path => path switch
        {
            MapPath => level,
            CellPath => cell,
            MeshPath => mesh,
            _ => null,
        }, _ => null), cell);
    }
}
