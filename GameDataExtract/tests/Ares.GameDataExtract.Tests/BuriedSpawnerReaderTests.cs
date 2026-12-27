using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>
/// Spawners of buried containers, read from a made-up cell with one at (100, 200, 300). Its Blueprint draws four suitcases at the
/// start of every raid.
/// </summary>
public sealed class BuriedSpawnerReaderTests
{
    private const string Map = "/Game/Map";
    private const string Cell = "/Game/Map/_Generated_/CELL";
    private const string Suitcase = "/Game/Loot/BP_BuriedDetectableItem_Suitcase";
    private const string Bag = "/Game/Loot/BP_BuriedDetectableItem_MedicalBag";
    private const string GeneratedClass = "/Script/Engine.BlueprintGeneratedClass";
    private const string SpawnerScript = "/Script/Angelscript.ActorSpawner";
    private const string ComponentScript = "/Script/Angelscript.ActorSpawnerComponent";
    private const string Component = "ActorSpawnerComponent";
    private const string Always = "Always";
    private const string Blizzard = "Blizzard";

    // Public export hashes of the spawner's Blueprint: the class, its class default and the template of its component.
    private const ulong ClassHash = 1;
    private const ulong DefaultHash = 2;
    private const ulong TemplateHash = 3;

    private static readonly byte[] s_nativeData = new byte[ComponentNativeData.HeadSize];

    private static readonly DataLayer[] s_layers =
    [
        new(Blizzard, "/Game/Layers/Blizzard.Blizzard", DataLayerRuntimeState.Unloaded),
        new(Always, "/Game/Layers/Always.Always", DataLayerRuntimeState.Activated),
    ];

    [Fact]
    public void What_a_spawner_does_not_set_is_as_its_Blueprint_has_it()
    {
        DynamicLootSpawner spawner = Read([]);

        Assert.Equal(("CELL", "Spawner", 4, true, true), (spawner.Cell, spawner.Actor, spawner.Count, spawner.RandomRotation, spawner.RunsAtStart));
        Assert.Equal([new DynamicLootClass($"{Suitcase}.BP_BuriedDetectableItem_Suitcase_C", 6)], spawner.Classes);
        Assert.Equal([new DynamicLootPoint(new Vector3D(110, 200, 300), default, 1)], spawner.Points);
    }

    [Fact]
    public void A_spawner_with_classes_of_its_own_draws_from_those()
    {
        DynamicLootSpawner spawner = Read([("bSpawnOnBeginPlay", null), ("RandomActorCount", BitConverter.GetBytes(2)), ("WeightedActorTypes", Weighted(-4, 1))]);

        Assert.Equal((2, false), (spawner.Count, spawner.RunsAtStart));
        Assert.Equal([new DynamicLootClass($"{Bag}.BP_BuriedDetectableItem_MedicalBag_C", 1)], spawner.Classes);
    }

    [Fact]
    public void A_cell_of_several_layers_is_there_with_the_one_every_raid_has()
    {
        Assert.Null(Read([]).DataLayer);
        Assert.Equal(Blizzard, Read([], Blizzard).DataLayer);
        Assert.Equal(Always, Read([], Blizzard, Always).DataLayer);
    }

    private static DynamicLootSpawner Read((string Member, byte[]? Value)[] members, params string[] layers)
    {
        string blueprint = BuriedLootClasses.Spawners[0];
        string leaf = blueprint[(blueprint.LastIndexOf('/') + 1)..];
        byte[] blueprintClass = [.. PropertyBlocks.Header(), 0, 0, 0, 0, .. BitConverter.GetBytes(-1), .. new byte[16]];
        CookedPackage spawner = CookedPackage.Parse(SyntheticArchives.Package(blueprint,
            [
                ($"{leaf}_C", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(GeneratedClass), ClassHash, blueprintClass),
                ($"Default__{leaf}_C", PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), DefaultHash,
                    Block([("RotationMethod", [1]), ("bSpawnOnBeginPlay", [1]), ("RandomActorCount", BitConverter.GetBytes(4)), ("WeightedActorTypes", Weighted(-2, 6))])),
                (Component, PackageObjectIndex.FromExport(1), PackageObjectIndex.FromScriptPath(ComponentScript), TemplateHash, [.. PropertyBlocks.Header(0), 1, .. s_nativeData]),
            ],
            importedPackages: [Suitcase],
            importedHashes: [ClassHash],
            imports: [PackageObjectIndex.FromScriptPath(SpawnerScript), Import(0, 0)],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = PackageObjectIndex.FromScriptPath(SpawnerScript) }));

        // The point list of the component: one point 10 to the side.
        byte[] points = [.. BitConverter.GetBytes(1), .. PropertyBlocks.Header(0), .. PropertyBlocks.Header(1), .. PropertyBlocks.Vector(10, 0, 0)];
        CookedPackage cell = CookedPackage.Parse(SyntheticArchives.Package(Cell,
            [
                ("Map", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath("/Script/Engine.World"), 0, []),
                ("PersistentLevel", PackageObjectIndex.FromExport(0), PackageObjectIndex.FromScriptPath("/Script/Engine.Level"), 0, []),
                ("Spawner", PackageObjectIndex.FromExport(1), Import(0, 0), 0, Block(members)),
                ("Root", PackageObjectIndex.FromExport(2), PackageObjectIndex.FromScriptPath(SceneComponentMembers.ClassPath), 0,
                    [.. PropertyBlocks.Header(SceneComponentMembers.ScenePart + SceneComponentMembers.RelativeLocation), .. PropertyBlocks.Vector(100, 200, 300), .. s_nativeData]),
                (Component, PackageObjectIndex.FromExport(2), PackageObjectIndex.FromScriptPath(ComponentScript), 0, [.. PropertyBlocks.Header(1), .. points, .. s_nativeData]),
            ],
            importedPackages: [blueprint, Bag],
            importedHashes: [ClassHash, DefaultHash, TemplateHash],
            imports: [Import(0, 0), Import(0, 1), Import(0, 2), Import(1, 0)],
            templates: new Dictionary<int, PackageObjectIndex> { [2] = Import(0, 1), [4] = Import(0, 2) }));
        CookedPackage[] known = [spawner, Container(Suitcase), Container(Bag)];
        Dictionary<PackageObjectIndex, string> scripts = new[] { SpawnerScript, ComponentScript, GeneratedClass }.ToDictionary(PackageObjectIndex.FromScriptPath);
        PackageCache packages = new(path => known.SingleOrDefault(package => package.Name == path), scripts.GetValueOrDefault);
        BuriedSpawnerReader reader = new(new MapRuleSources(packages, ScriptLayouts.Current), new SceneResolver(packages, (_, _) => null), Map, s_layers);
        reader.ReadCell(new MapCell(Cell, [.. layers]), cell);
        return Assert.Single(reader.Rows);
    }

    private static CookedPackage Container(string path) => CookedPackage.Parse(SyntheticArchives.Package(path,
        [($"{path[(path.LastIndexOf('/') + 1)..]}_C", PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(GeneratedClass), ClassHash, [])]));

    /// <summary>Public export <paramref name="hash"/> of the imported hashes, in imported package <paramref name="package"/>.</summary>
    private static PackageObjectIndex Import(uint package, uint hash) => new(((ulong)PackageObjectKind.PackageImport << 62) | ((ulong)package << 32) | hash);

    /// <summary>A spawner's block with the given members, which must be in class order; one without a value is a false.</summary>
    private static byte[] Block((string Member, byte[]? Value)[] members)
    {
        string[] names = [.. ScriptLayouts.Current.Type("AActorSpawner").Members.Select(member => member.Name)];
        List<byte> header = [];
        int next = 0;
        foreach (((string member, byte[]? value), int index) in members.Select((entry, index) => (entry, index)))
        {
            int position = Array.IndexOf(names, member);
            header.AddRange(PropertyBlocks.Fragment(position - next, 1, zeroes: value is null, last: index == members.Length - 1));
            next = position + 1;
        }

        byte[] zeroes = members.Any(member => member.Value is null) ? [1] : [];
        return [.. members.Length == 0 ? PropertyBlocks.Header() : [.. header, .. zeroes], .. members.SelectMany(member => member.Value ?? []), 0, 0, 0, 0];
    }

    private static byte[] Weighted(int type, double weight) =>
        [.. BitConverter.GetBytes(1), .. PropertyBlocks.Header(0, 1), .. BitConverter.GetBytes(type), .. BitConverter.GetBytes(weight)];
}
