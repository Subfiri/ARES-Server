using System.Collections.Immutable;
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

/// <summary>The areas and photo targets quests refer to, read from a made-up cell.</summary>
public sealed class QuestPlaceReaderTests
{
    private const string CellPath = "/Game/Synthetic/Maps/Test/_Generated_/CELL";
    private const string TriggerBoxClass = "/Script/Engine.TriggerBox";
    private const string Area = "DA_QuestArea_Yard";
    private const string AssetPath = "/Game/Synthetic/" + Area;
    private const string MeshPath = "/Game/Synthetic/SM_Yard";

    private static readonly byte[] s_asOneArea = [.. Header(IndexOfQuests("UWorldQuestComponent")), .. BitConverter.GetBytes(1), .. ImportReference(0)];

    [Fact]
    public void A_box_is_read_with_its_shape()
    {
        QuestArea area = Assert.Single(Read(TriggerBoxClass, s_asOneArea));

        Assert.Equal((CellPath, "Yard"), (area.Cell, area.Actor));
        Assert.Equal([Area], area.Quests);
        LootVolumePlane[] planes = [.. Assert.Single(area.Hulls!).Planes];
        Assert.Equal(6, planes.Length);

        // 30 by 20 by 10 to each side of (100, 200, 300), turned a quarter.
        Assert.Equal([-290, -170, -80, 120, 230, 310], planes.Select(plane => Math.Round(plane.Distance, 3)).Order());
    }

    [Fact]
    public void A_photo_target_is_read_with_the_bounds_of_its_turned_mesh()
    {
        const int Scene = StaticMeshComponentMembers.ScenePart;
        byte[] component =
        [
            .. Header(StaticMeshComponentMembers.StaticMesh, Scene + SceneComponentMembers.RelativeLocation, Scene + SceneComponentMembers.RelativeRotation), .. ImportReference(1),
            .. Vector(100, 200, 300), .. Vector(0, 90, 0), .. new byte[ComponentNativeData.HeadSize + ComponentNativeData.LodCountSize], .. ComponentNativeData.StaticMeshTrailer,
        ];
        byte[] mesh = [.. Header(StaticMeshMembers.ExtendedBounds), .. Header(BoxSphereBoundsMembers.Origin, BoxSphereBoundsMembers.BoxExtent), .. Vector(5, 0, -4), .. Vector(30, 20, 10)];

        QuestPlaceReader reader = Read(QuestPlaceMembers.PhotoClassPath, QuestPlaceMembers.PhotoTargetClassPath,
            [.. Header(IndexOfQuests("AQuestPhotoObjectiveActor")), .. BitConverter.GetBytes(1), .. ImportReference(0)],
            [(QuestPlaceMembers.PhotoMesh, StaticMeshComponentMembers.ClassPath, component)], mesh);

        Assert.Empty(reader.Areas());
        QuestPhotoTarget target = Assert.Single(reader.PhotoTargets());
        Assert.Equal((CellPath, "Yard", Area), (target.Cell, target.Actor, Assert.Single(target.Quests)));
        Assert.Equal((new Vector3D(100, 200, 300), new Vector3D(100, 205, 296), new Vector3D(20, 30, 10)), (target.Location, target.Center, target.HalfExtent));
    }

    [Fact]
    public void A_point_of_interest_keeps_the_shape_it_has_as_one() =>
        Assert.Null(Assert.Single(Read(QuestPlaceMembers.PointOfInterestClassPath, s_asOneArea)).Hulls);

    [Fact]
    public void A_volume_that_counts_for_nothing_is_none() => Assert.Empty(Read(TriggerBoxClass, Header()));

    private static ImmutableArray<QuestArea> Read(string actorClass, byte[] quests)
    {
        const int Scene = BoxComponentMembers.ScenePart;
        byte[] box =
        [
            .. Header(BoxComponentMembers.BoxExtent, Scene + SceneComponentMembers.RelativeLocation, Scene + SceneComponentMembers.RelativeRotation),
            .. Vector(30, 20, 10), .. Vector(100, 200, 300), .. Vector(0, 90, 0), .. new byte[ComponentNativeData.HeadSize],
        ];
        QuestPlaceReader reader = Read(actorClass, QuestPlaceMembers.AreaTargetClassPath, [],
            [("CollisionComp", BoxComponentMembers.ClassPath, box), ("WorldQuestComponent", QuestPlaceMembers.AreaClassPath, quests)], Header());
        Assert.Empty(reader.PhotoTargets());
        return reader.Areas();
    }

    // Reads a cell with one actor. It can refer to the quest asset (import 0) and a mesh (import 1); its first component is as in its script class.
    private static QuestPlaceReader Read(string actorClass, string assetClass, byte[] actor, (string Name, string Class, byte[] Payload)[] components, byte[] mesh)
    {
        PackageObjectIndex owner = PackageObjectIndex.FromExport(FirstExport);
        CookedPackage cell = CookedPackage.Parse(SyntheticArchives.Package(CellPath,
            [
                .. WorldAndLevel,
                ("Yard", PersistentLevel, PackageObjectIndex.FromScriptPath(actorClass), 0, actor),
                .. components.Select(component => (component.Name, owner, PackageObjectIndex.FromScriptPath(component.Class), 0UL, component.Payload)),
            ],
            importedPackages: [AssetPath, MeshPath],
            importedHashes: [1],
            imports: [Import(0), Import(1)],
            templates: new Dictionary<int, PackageObjectIndex> { [FirstExport + 1] = PackageObjectIndex.FromScriptPath(BoxComponentMembers.DefaultObject) }));
        CookedPackage asset = CookedPackage.Parse(SyntheticArchives.Package(AssetPath, [(Area, PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(assetClass), 1, Header())]));
        CookedPackage shown = CookedPackage.Parse(SyntheticArchives.Package(MeshPath,
            [("SM_Yard", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath("/Script/Engine.StaticMesh"), 1, mesh)]));
        Dictionary<PackageObjectIndex, string> scripts = components.Select(component => component.Class).Concat([actorClass, assetClass, BoxComponentMembers.DefaultObject])
            .ToDictionary(PackageObjectIndex.FromScriptPath);
        PackageCache cache = new(path => path switch { AssetPath => asset, MeshPath => shown, _ => null }, scripts.GetValueOrDefault);
        QuestPlaceReader reader = new(new MapRuleSources(cache, ScriptLayouts.Current), new ComponentReader(cache));
        reader.ReadLevel(CellPath, cell);
        return reader;
    }

    private static int IndexOfQuests(string type) =>
        ScriptLayouts.Current.ReflectedChain(type, out _).Index().Single(member => member.Item.Name == InteractQuestMembers.Quests).Index;
}
