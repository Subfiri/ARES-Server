using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>Loot container spawners, read from a made-up cell with one spawner at (100, 200, 300).</summary>
public sealed class DynamicLootSpawnerReaderTests
{
    private const string Map = "/Game/Map";
    private const string Cell = "/Game/Map/_Generated_/CELL";
    private const string Crate = "/Game/Loot/BP_SocketContainer_Crate";
    private const string Basket = "/Game/Loot/BP_SalvageContainer_Basket";
    private const string Enemy = "/Game/Arc/BP_Enemy";
    private const string FieldCrate = "/Game/Carry/BP_FieldCrate";
    private const string CarryableScript = "/Script/Angelscript.CarryableBase";
    private const string Tag = "RoundConfiguration.Blizzard";
    private const string SpawnerScript = "/Script/Angelscript.ActorSpawner";

    // Object references: the root component, then the imported classes.
    private const int Root = 4;
    private const int CrateClass = -1;
    private const int BasketClass = -2;
    private const int EnemyClass = -3;
    private const int FieldCrateClass = -4;
    private const int WreckClass = -5;
    private const byte Volumes = 2;

    private static readonly string[] s_names = [Cell, "Map", "PersistentLevel", "Spawner", "Root", "ActorSpawnerComponent", Tag];
    private static readonly byte[] s_nativeData = new byte[ComponentNativeData.HeadSize];
    private static readonly byte[] s_crate = List(Weighted(CrateClass));

    [Fact]
    public void A_spawner_places_at_its_own_place_when_a_group_picks_it()
    {
        DynamicLootSpawner spawner = Read([("WeightedActorTypes", List(Weighted(CrateClass, 0), Weighted(BasketClass)))]);

        Assert.Equal(("CELL", "Spawner", null, null, false, false), (spawner.Cell, spawner.Actor, spawner.DataLayer, spawner.Count, spawner.RandomRotation, spawner.RunsAtStart));
        Assert.Equal([new DynamicLootClass($"{Crate}.BP_SocketContainer_Crate_C", 0), new DynamicLootClass($"{Basket}.BP_SalvageContainer_Basket_C", 1)], spawner.Classes);
        Assert.Equal([new DynamicLootPoint(new Vector3D(100, 200, 300), default, 1)], spawner.Points);
        Assert.Null(spawner.RoundOptions);
        Assert.Null(spawner.VolumePlacement);
    }

    [Fact]
    public void Locked_points_are_drawn_like_the_others_and_keep_their_rotation()
    {
        byte[] points = List(
            [.. PropertyBlocks.Header(0, 1, 2), .. Transform(1, 2, 3), .. BitConverter.GetBytes(0.5), 1],
            [.. PropertyBlocks.Header(0), .. Transform(10, 0, 0)]);

        DynamicLootSpawner spawner = Read([("RotationMethod", [1]), ("RandomActorCount", BitConverter.GetBytes(2)), ("WeightedActorTypes", s_crate)], placement: 1, points);

        Assert.Equal([new DynamicLootPoint(new Vector3D(101, 202, 303), default, 0.5), new DynamicLootPoint(new Vector3D(110, 200, 300), default, 1)], spawner.Points);
        Assert.Equal((2, true), (spawner.Count, spawner.RandomRotation));
    }

    [Fact]
    public void Round_options_count_only_when_the_spawner_uses_them()
    {
        byte[] option = List([.. PropertyBlocks.Header(0, 2, 3), .. BitConverter.GetBytes(1), .. Name(Tag), .. BitConverter.GetBytes(1), .. List(Weighted(BasketClass))]);

        DynamicLootSpawner used = Read([("bSpawnOnBeginPlay", [1]), ("bUseRoundConfiguration", [1]), ("WeightedActorTypes", s_crate), ("RoundOptions", option)]);
        DynamicLootSpawner unused = Read([("WeightedActorTypes", s_crate), ("RoundOptions", option)]);

        Assert.True(used.RunsAtStart);
        DynamicLootRoundOption blizzard = Assert.Single(used.RoundOptions!);
        Assert.Equal(["Blizzard"], blizzard.Rounds);
        Assert.Equal([new DynamicLootClass($"{Basket}.BP_SalvageContainer_Basket_C", 1)], blizzard.Classes);
        Assert.Equal(1, blizzard.Count);
        Assert.Null(unused.RoundOptions);
    }

    [Fact]
    public void Volumes_are_moved_by_the_spawner_and_unset_members_have_their_class_defaults()
    {
        byte[] volumes = List(
            [.. PropertyBlocks.Header(0, 1, 2), 1, .. Transform(0, 0, 50), .. PropertyBlocks.Vector(30, 40, 50)],
            PropertyBlocks.Header());

        DynamicLootSpawner spawner = Read([("RandomActorCount", BitConverter.GetBytes(3)), ("WeightedActorTypes", s_crate), ("Volumes", volumes), ("bRotateToSurfaceNormal", [1])], Volumes);

        Assert.Empty(spawner.Points);
        Assert.Equal(3, spawner.Count);
        DynamicLootVolumePlacement placement = spawner.VolumePlacement!;
        Assert.Equal([new DynamicLootVolume(DynamicLootVolumeShape.Box, new Vector3D(100, 200, 350), 0, new Vector3D(30, 40, 50)),
            new DynamicLootVolume(DynamicLootVolumeShape.Cylinder, new Vector3D(100, 200, 300), 0, new Vector3D(1000, 1000, 1000))], placement.Volumes);
        Assert.Equal((false, 40.0, 50, true, true), (placement.OnNavigationMesh, placement.MaxTilt, placement.Attempts, placement.AvoidOverlap, placement.AlignToGround));
    }

    [Fact]
    public void Spawners_of_other_actors_are_left_out() => Assert.Empty(ReadAll(SpawnerScript, [("WeightedActorTypes", List(Weighted(EnemyClass)))]));

    [Fact]
    public void Spawners_of_carried_objects_are_a_table_of_their_own()
    {
        DynamicLootSpawnerReader reader = ReaderOf(SpawnerScript, [("bSpawnOnBeginPlay", [1]), ("WeightedActorTypes", List(Weighted(FieldCrateClass)))]);

        Assert.Empty(reader.Build());
        DynamicLootSpawner spawner = Assert.Single(reader.BuildCarryables());
        Assert.True(spawner.RunsAtStart);
        Assert.Equal([new DynamicLootClass($"{FieldCrate}.BP_FieldCrate_C", 1)], spawner.Classes);
        Assert.Equal([new DynamicLootPoint(new Vector3D(100, 200, 300), default, 1)], spawner.Points);
    }

    [Fact]
    public void Spawners_of_crashed_arcs_are_a_table_of_their_own()
    {
        DynamicLootSpawnerReader reader = ReaderOf(SpawnerScript, [("RotationMethod", [1]), ("WeightedActorTypes", List(Weighted(WreckClass)))]);

        Assert.Empty(reader.Build());
        Assert.Empty(reader.BuildCarryables());
        DynamicLootSpawner spawner = Assert.Single(reader.BuildCrashedArcs());
        Assert.True(spawner.RandomRotation);
        Assert.Equal([new DynamicLootClass($"{CrashedArcClasses.Courier}.BP_ARC_CargoShip_C", 1)], spawner.Classes);
        Refused("crashed ARCs and other classes", [("WeightedActorTypes", List(Weighted(WreckClass), Weighted(EnemyClass)))]);
    }

    [Fact]
    public void A_spawner_that_puts_all_at_one_place_is_one_of_the_carried_object_among_them()
    {
        DynamicLootSpawnerReader reader = ReaderOf(SpawnerScript, [("SpawnerMode", [2]), ("WeightedActorTypes", List(Weighted(FieldCrateClass), Weighted(EnemyClass)))]);

        Assert.Equal([new DynamicLootClass($"{FieldCrate}.BP_FieldCrate_C", 1)], Assert.Single(reader.BuildCarryables()).Classes);
        Assert.Contains("2 carried objects at one location", Assert.Throws<InvalidDataException>(() =>
            ReaderOf(SpawnerScript, [("SpawnerMode", [2]), ("WeightedActorTypes", List(Weighted(FieldCrateClass), Weighted(FieldCrateClass)))])).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Spawners_that_are_not_understood_do_not_read()
    {
        Refused("spawner mode 2", [("SpawnerMode", [2]), ("WeightedActorTypes", s_crate)]);
        Refused("container and other classes", [("WeightedActorTypes", List(Weighted(CrateClass), Weighted(EnemyClass)))]);
        Refused("outside the weighted classes", [("ActorType", BitConverter.GetBytes(CrateClass))]);
        Refused("spawner mode 1", [("SpawnerMode", [1]), ("WeightedActorTypes", s_crate)]);
        Refused("a weight of -1", [("WeightedActorTypes", List(Weighted(CrateClass, -1)))]);
        Refused("2 actors from 1 points", [("RandomActorCount", BitConverter.GetBytes(2)), ("WeightedActorTypes", s_crate)]);
        Refused("without points", [("WeightedActorTypes", s_crate)], placement: 1);
        Refused("without volumes", [("WeightedActorTypes", s_crate)], Volumes);
        Refused("other than a full turn", [("RotationMethod", [1]), ("WeightedActorTypes", s_crate),
            ("RandomRotationRange", [.. PropertyBlocks.Header(1), .. PropertyBlocks.Vector(0, 90, 0)])]);
        Assert.Contains("a powered spawner places containers",
            Assert.Throws<InvalidDataException>(() => ReadAll("/Script/Angelscript.PoweredActorSpawner", [("WeightedActorTypes", s_crate)])).Message, StringComparison.Ordinal);
    }

    private static void Refused(string reason, (string Member, byte[] Value)[] members, byte placement = 0) =>
        Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => Read(members, placement)).Message, StringComparison.Ordinal);

    private static DynamicLootSpawner Read((string Member, byte[] Value)[] members, byte placement = 0, byte[]? points = null) =>
        Assert.Single(ReadAll(SpawnerScript, members, placement, points));

    private static ImmutableArray<DynamicLootSpawner> ReadAll(string script, (string Member, byte[] Value)[] members, byte placement = 0, byte[]? points = null) =>
        ReaderOf(script, members, placement, points).Build();

    private static DynamicLootSpawnerReader ReaderOf(string script, (string Member, byte[] Value)[] members, byte placement = 0, byte[]? points = null)
    {
        byte[] component = points is null
            ? [.. PropertyBlocks.Header(0), placement, .. s_nativeData]
            : [.. PropertyBlocks.Header(0, 1), placement, .. points, .. s_nativeData];
        CookedPackage cell = CookedPackage.Parse(SyntheticArchives.Package(Cell,
            [
                Export("Map", PackageObjectIndex.Null, "/Script/Engine.World", []),
                Export("PersistentLevel", PackageObjectIndex.FromExport(0), "/Script/Engine.Level", []),
                Export("Spawner", PackageObjectIndex.FromExport(1), script, Block(script, [("Root", BitConverter.GetBytes(Root)), .. members])),
                Export("Root", PackageObjectIndex.FromExport(2), SceneComponentMembers.ClassPath,
                    [.. PropertyBlocks.Header(SceneComponentMembers.ScenePart + SceneComponentMembers.RelativeLocation), .. PropertyBlocks.Vector(100, 200, 300), .. s_nativeData]),
                Export("ActorSpawnerComponent", PackageObjectIndex.FromExport(2), "/Script/Angelscript.ActorSpawnerComponent", component),
            ],
            importedPackages: [Crate, Basket, Enemy, FieldCrate, CrashedArcClasses.Courier],
            importedHashes: [1, 2, 3, 4, 5],
            imports: [Import(0), Import(1), Import(2), Import(3), Import(4)],
            extraNames: [Tag]));
        CookedPackage fieldCrate = CookedPackage.Parse(SyntheticArchives.Package(FieldCrate,
            [Export("BP_FieldCrate_C", PackageObjectIndex.Null, "/Script/Engine.BlueprintGeneratedClass", [])],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = PackageObjectIndex.FromScriptPath(CarryableScript) }));
        PackageCache packages = new(path => path == FieldCrate ? fieldCrate : null, index => index == PackageObjectIndex.FromScriptPath(CarryableScript) ? CarryableScript : null);
        DynamicLootSpawnerReader reader = new(new SceneResolver(packages, (_, _) => null), new CarryableClasses(packages, ScriptLayouts.Current), ScriptLayouts.Current, Map);
        reader.ReadCell(new MapCell(Cell, []), cell);
        return reader;
    }

    private static (string Name, PackageObjectIndex Outer, PackageObjectIndex Class, ulong PublicHash, byte[] Payload) Export(string name, PackageObjectIndex outer, string script, byte[] payload) =>
        (name, outer, PackageObjectIndex.FromScriptPath(script), 0, payload);

    /// <summary>The class import of imported package <paramref name="index"/>.</summary>
    private static PackageObjectIndex Import(uint index) => new(((ulong)PackageObjectKind.PackageImport << 62) | ((ulong)index << 32) | index);

    /// <summary>A spawner's block with the given members, which must be in class order.</summary>
    private static byte[] Block(string script, (string Member, byte[] Value)[] members)
    {
        // A class's own members come before those of its super class.
        IEnumerable<ScriptMemberDefinition> chain = ScriptLayouts.Current.Type("AActorSpawner").Members;
        string[] names = [.. (script == SpawnerScript ? chain : ScriptLayouts.Current.Type("APoweredActorSpawner").Members.Concat(chain)).Select(member => member.Name)];
        return [.. PropertyBlocks.Header([.. members.Select(member => Array.IndexOf(names, member.Member))]), .. members.SelectMany(member => member.Value), 0, 0, 0, 0];
    }

    private static byte[] List(params byte[][] elements) => [.. BitConverter.GetBytes(elements.Length), .. elements.SelectMany(element => element)];

    private static byte[] Weighted(int type, double? weight = null) => weight is { } value
        ? [.. PropertyBlocks.Header(0, 1), .. BitConverter.GetBytes(type), .. BitConverter.GetBytes(value)]
        : [.. PropertyBlocks.Header(0), .. BitConverter.GetBytes(type)];

    /// <summary>A transform that stores its translation only.</summary>
    private static byte[] Transform(double x, double y, double z) => [.. PropertyBlocks.Header(1), .. PropertyBlocks.Vector(x, y, z)];

    private static byte[] Name(string name) => PropertyBlocks.Name(Array.IndexOf(s_names, name));
}
