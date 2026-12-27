using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>
/// The loot groups of an activity tree, read from a made-up cell: a root over two nodes, one with a container of spawners
/// and one with a container that sets loot values.
/// </summary>
public sealed class ActivityTreeReaderTests
{
    private const string Map = "/Game/Map";
    private const string Cell = "/Game/Map/_Generated_/Cell";
    private const string Standard = "RoundConfiguration.Standard";
    private const string Blizzard = "RoundConfiguration.Blizzard";
    private const string NoRound = "GameMode.Location.TheDam";
    private const string Shelf = "PersistentLevel.Shelf";
    private const string Crate = "PersistentLevel.Crate";
    private const string Town = "PersistentLevel.Town";
    private const string Other = "PersistentLevel.Other";

    // Members of an activity node, by index.
    private const int ContentTags = 2;
    private const int ActivationEvent = 5;
    private const int SubnodesMin = 6;
    private const int SubnodesMax = 7;
    private const int Subnodes = 11;
    private const int Activities = 13;

    private static readonly string[] s_exports = ["Map", "PersistentLevel", "Area", "Root", "Loot", "Values", "Pick", "Set"];
    private static readonly string[] s_names = [Cell, .. s_exports, Standard, Blizzard, NoRound, Map];
    private static readonly byte[] s_bothRounds = [.. BitConverter.GetBytes(2), .. Name(Standard), .. Name(Blizzard)];

    private static readonly DynamicLootSpawner[] s_spawners = [Spawner("Crate"), Spawner("Shelf")];

    [Fact]
    public void Containers_of_a_cell_are_groups_of_the_rounds_their_whole_path_is_for()
    {
        ActivityTreeLoot loot = Read();

        DynamicLootGroupEntry group = Assert.Single(loot.Spawners);
        Assert.Equal(("Loot/0", 1, 2), (group.Id, group.Min, group.Max));
        Assert.Equal(["Root", "Loot"], group.Path);
        Assert.Equal(["Blizzard", "Standard"], group.Rounds);
        Assert.Equal([0, 1], group.Spawners);
        Assert.Equal([new DynamicLootSelection("Root", 1, 1, 2, false)], group.ParentSelections);

        DynamicLootValueGroup values = Assert.Single(loot.LootValues);
        Assert.Equal(("Values/0", 1, 1), (values.Id, values.Min, values.Max));
        Assert.Equal(["Blizzard"], values.Rounds);
        Assert.Equal([new DynamicLootValueArea("Town", PointOfInterestLootValue.High)], values.Areas);
    }

    [Fact]
    public void A_node_that_stores_no_rounds_is_for_standard_rounds()
    {
        DynamicLootGroupEntry group = Assert.Single(Read(loot: Node((Activities, References("Pick")))).Spawners);

        Assert.Equal(["Standard"], group.Rounds);
    }

    [Fact]
    public void A_container_that_takes_all_it_lists_drops_its_other_actors()
    {
        DynamicLootGroupEntry group = Assert.Single(Read(pick: SpawnerContainer(2, 2, Crate, Other)).Spawners);

        Assert.Equal((1, 1), (group.Min, group.Max));
        Assert.Equal([0], group.Spawners);
        Assert.Empty(Read(pick: SpawnerContainer(1, 1, Other)).Spawners);
    }

    [Fact]
    public void Groups_of_carried_objects_are_apart_from_those_of_loot()
    {
        ActivityTreeLoot loot = Read(pick: SpawnerContainer(1, 1, Other), carryables: [Spawner("Unlisted"), Spawner("Other")]);

        Assert.Empty(loot.Spawners);
        DynamicLootGroupEntry group = Assert.Single(loot.Carryables);
        Assert.Equal(("Loot/0", 1, 1), (group.Id, group.Min, group.Max));
        Assert.Equal([1], group.Spawners);
        Assert.Empty(Read().Carryables);
    }

    [Fact]
    public void Groups_of_crashed_arcs_are_apart_from_the_others()
    {
        ActivityTreeLoot loot = Read(pick: SpawnerContainer(1, 1, Other), crashedArcs: [Spawner("Unlisted"), Spawner("Other")]);

        Assert.Empty(loot.Spawners);
        Assert.Empty(loot.Carryables);
        DynamicLootGroupEntry group = Assert.Single(loot.CrashedArcs);
        Assert.Equal(("Loot/0", 1, 1), (group.Id, group.Min, group.Max));
        Assert.Equal([1], group.Spawners);
        Assert.Empty(Read().CrashedArcs);
    }

    [Fact]
    public void Groups_that_are_not_understood_do_not_read()
    {
        Refused("picks only some of them", () => Read(pick: SpawnerContainer(1, 1, Crate, Other)));
        Refused("container range 2-3 of 2", () => Read(pick: SpawnerContainer(2, 3, Crate, Shelf)));
        Refused("waits for a session event", () => Read(loot: Node((ActivationEvent, [4]), (Activities, References("Pick")))));
        Refused("no round configuration applies", () => Read(root: Node((ContentTags, Tags(Standard)), (Subnodes, References("Values")))));
        Refused("is not a round configuration", () => Read(
            root: Node((ContentTags, Tags(NoRound)), (Subnodes, References("Loot"))),
            loot: Node((ContentTags, Tags(NoRound)), (Activities, References("Pick")))));
        Refused("is not an activity node", () => Read(root: Node((Subnodes, References("Pick")))));
        Refused("is below itself", () => Read(loot: Node((Subnodes, References("Root")))));
    }

    private static void Refused(string reason, Func<ActivityTreeLoot> read) =>
        Assert.Contains(reason, Assert.Throws<InvalidDataException>(read).Message, StringComparison.Ordinal);

    private static ActivityTreeLoot Read(byte[]? root = null, byte[]? loot = null, byte[]? pick = null, IReadOnlyList<DynamicLootSpawner>? carryables = null,
        IReadOnlyList<DynamicLootSpawner>? crashedArcs = null)
    {
        byte[][] payloads =
        [
            [],
            [],
            [.. PropertyBlocks.Header(2), .. References("Root")[sizeof(int)..], 0, 0, 0, 0],
            root ?? Node((ContentTags, s_bothRounds), (SubnodesMin, BitConverter.GetBytes(1)), (SubnodesMax, BitConverter.GetBytes(1)), (Subnodes, References("Loot", "Values"))),
            loot ?? Node((ContentTags, s_bothRounds), (Activities, References("Pick"))),
            Node((ContentTags, Tags(Blizzard)), (Activities, References("Set"))),
            pick ?? SpawnerContainer(1, 2, Shelf, Crate),
            [.. PropertyBlocks.Header(0, 1, 2, 3), .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(1), .. SoftPath(Town), .. BitConverter.GetBytes(3), 0, 0, 0, 0],
        ];
        CookedPackage cell = CookedPackage.Parse(SyntheticArchives.Package(Cell,
            [.. payloads.Select((payload, index) => (s_exports[index], Outer(index), PackageObjectIndex.FromScriptPath(Class(index)), 0UL, payload))],
            extraNames: s_names[(s_exports.Length + 1)..]));
        return new ActivityTreeReader(ScriptLayouts.Current, Map)
            .Read([cell], s_spawners, carryables ?? [], crashedArcs ?? [], (actor, value) => actor == "Town" ? (PointOfInterestLootValue)value : null);
    }

    private static PackageObjectIndex Outer(int index) => index == 0 ? PackageObjectIndex.Null : PackageObjectIndex.FromExport(Math.Min(index - 1, 2));

    private static string Class(int index) => index switch
    {
        0 => "/Script/Engine.World",
        1 => "/Script/Engine.Level",
        2 => "/Script/Angelscript.ActivityArea",
        < 6 => "/Script/Angelscript.ActivityNode",
        6 => "/Script/Angelscript.ActorSpawnerActivityContainer",
        _ => "/Script/Angelscript.SimpleActivityContainer",
    };

    private static DynamicLootSpawner Spawner(string actor) => new("Cell", actor, null, [new DynamicLootClass("Class", 1)], [new DynamicLootPoint(default, default, 1)], null, false);

    private static byte[] Node(params (int Index, byte[] Value)[] members) =>
        [.. PropertyBlocks.Header([.. members.Select(member => member.Index)]), .. members.SelectMany(member => member.Value), 0, 0, 0, 0];

    private static byte[] SpawnerContainer(int min, int max, params string[] actors) =>
    [
        .. PropertyBlocks.Header(0, 1, 2), .. BitConverter.GetBytes(min), .. BitConverter.GetBytes(max), .. BitConverter.GetBytes(actors.Length),
        .. actors.SelectMany(actor => (byte[])[.. PropertyBlocks.Header(0), .. SoftPath(actor)]), 0, 0, 0, 0,
    ];

    private static byte[] Tags(string tag) => [.. BitConverter.GetBytes(1), .. Name(tag)];

    private static byte[] SoftPath(string path) => [.. Name(Map), .. Name("Map"), .. PropertyBlocks.String(path)];

    private static byte[] References(params string[] exports) =>
        [.. BitConverter.GetBytes(exports.Length), .. exports.SelectMany(name => BitConverter.GetBytes(Array.IndexOf(s_exports, name) + 1))];

    private static byte[] Name(string name) => PropertyBlocks.Name(Array.IndexOf(s_names, name));
}
