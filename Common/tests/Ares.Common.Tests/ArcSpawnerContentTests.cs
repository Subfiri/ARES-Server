using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>
/// The <c>arc-spawners.json</c> of each raid map in a content folder: every shipped file on made-up maps that have what it names, and on the
/// extracted maps, which the real-data tests need (<see cref="RealGameData.DirectoryVariable"/>).
/// </summary>
public sealed class ArcSpawnerContentTests : IDisposable
{
    private const string Frigate = "FrigateStaticSpawner";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-arc-spawners-" + Guid.NewGuid().ToString("N"));

    public static TheoryData<string> Worlds { get; } = [.. GameNames.Maps.All];

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [MemberData(nameof(Worlds))]
    public void The_shipped_spawners_of_every_map_load(string world)
    {
        string file = AresContent.ArcSpawnersFile(world);
        Assert.Equal($"maps/{world}/arc-spawners.json", file);
        Assert.Contains(file, AresContent.FileNames);

        IReadOnlyList<ArcSpawner> spawners = ShippedContent.Value.ArcSpawners(Map(world))[world];

        Assert.Equal(Rows(ShippedContent.Directory, world).Count, spawners.Count);
        Assert.NotEmpty(spawners);
        Assert.All(spawners, spawner => Assert.Equal(["DA_EnemyType_Synthetic"], spawner.EnemyTypes));
    }

    [Fact]
    public void Only_the_files_of_the_loaded_maps_are_read()
    {
        ShippedContent.CopyTo(_directory);
        File.WriteAllText(PathOf(GameNames.Maps.Spaceport), "[{}]");
        AresContent content = AresContent.Load(_directory);

        Assert.Equal([GameNames.Maps.Dam], content.ArcSpawners(Map(GameNames.Maps.Dam)).Keys);
        Assert.Contains(AresContent.ArcSpawnersFile(GameNames.Maps.Spaceport), Refused(GameNames.Maps.Spaceport), StringComparison.Ordinal);
    }

    [Fact]
    public void A_map_folder_without_its_spawners_is_refused()
    {
        ShippedContent.CopyTo(_directory);
        File.Delete(PathOf(GameNames.Maps.Spaceport));

        Assert.Contains($"has no {AresContent.ArcSpawnersFile(GameNames.Maps.Spaceport)}", Refused(GameNames.Maps.Spaceport), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("TheDam", "arc-spawners.json")]
    [InlineData(GameNames.Maps.Dam, "arc-spawner.json")]
    [InlineData(GameNames.Maps.Dam, "old/arc-spawners.json")]
    public void A_file_for_an_unknown_map_or_of_another_name_is_refused(string folder, string file)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.MapsFolder, folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "[]");

        string message = Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message;
        Assert.Contains($"holds maps/{folder}/{file}, which is not a content file", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("class", "BP_Toaster", "BP_Toaster, a class without an entry in the profiles of arc-population.json")]
    [InlineData("enemyTable", "EGT_Missing", "the enemy table EGT_Missing, which the game data does not have")]
    [InlineData("routes", "BP_SplinePath_Missing", "keeps to route BP_SplinePath_Missing, which TheDam_02_P does not have")]
    [InlineData("id", " ", "needs an id of its own")]
    public void A_spawner_that_names_what_does_not_exist_is_refused(string member, string value, string expected)
    {
        const string World = GameNames.Maps.Dam;
        GameDataSet data = Map(World);
        ShippedContent.CopyTo(_directory);
        JsonArray rows = Rows(_directory, World);
        rows[3]![member] = member == "routes" ? new JsonArray(value) : value;
        File.WriteAllText(PathOf(World), rows.ToJsonString());

        Assert.Contains(expected, Assert.Throws<AresContentException>(() => AresContent.Load(_directory).ArcSpawners(data)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Arc_spawners_file_uses_expected_maps_path_for_every_world()
    {
        Assert.All(GameNames.Maps.All, world =>
        {
            string file = AresContent.ArcSpawnersFile(world);
            Assert.Equal($"maps/{world}/arc-spawners.json", file);
        });
    }

    [RealDataFact]
    public void The_spawners_of_every_extracted_map_keep_to_its_routes_and_enemy_tables()
    {
        GameDataSet data = RealGameData.Data;
        IReadOnlyDictionary<string, IReadOnlyList<ArcSpawner>> spawners = ShippedContent.Value.ArcSpawners(data);

        Assert.Equal(data.Maps.Select(map => map.WorldName).Order(StringComparer.Ordinal), spawners.Keys.Order(StringComparer.Ordinal));
        Assert.All(spawners.Values.SelectMany(map => map), spawner => Assert.NotEmpty(spawner.EnemyTypes));
        // A spline spawner needs its route: an ARC that flies has nowhere to go without one.
        Assert.All(spawners.Values.SelectMany(map => map).Where(spawner => spawner.EnemyTypes.Contains(Arcs.Wasp.EnemyType)), spawner => Assert.Single(spawner.Routes));
    }

    [RealDataFact]
    public void Every_extracted_map_has_one_activity_tree_that_picks_the_spawners_of_the_content()
    {
        IReadOnlyDictionary<string, IReadOnlyList<ArcSpawner>> content = ShippedContent.Value.ArcSpawners(RealGameData.Data);
        Assert.All(RealGameData.Data.Maps, map =>
        {
            HashSet<int> subnodes = [.. map.ArcSpawnNodes.SelectMany(node => node.Subnodes)];
            HashSet<string> picked = [.. map.ArcSpawnNodes.SelectMany(node => node.Containers).SelectMany(container => container.Spawners)];
            HashSet<string> known = [.. content[map.WorldName].Select(spawner => spawner.Id)];

            Assert.Single(map.ArcSpawnNodes.Where((_, index) => !subnodes.Contains(index)));
            // Nothing else picks a spawner; a Frigate uses its own.
            Assert.All(content[map.WorldName].Where(spawner => !picked.Contains(spawner.Id)), spawner => Assert.Equal(Frigate, spawner.Class));
            // The places of a few spawners are not known: those are left out, and the raid does without them.
            Assert.InRange(picked.Count(spawner => !known.Contains(spawner)), 0, picked.Count / 20);
        });
        Assert.Subset(content[GameNames.Maps.Dam].Select(spawner => spawner.Id).ToHashSet(StringComparer.Ordinal),
            RealGameData.Dam.ArcSpawnNodes.SelectMany(node => node.Containers).SelectMany(container => container.Spawners).ToHashSet(StringComparer.Ordinal));
    }

    private string PathOf(string world) => Path.Combine(_directory, AresContent.ArcSpawnersFile(world));

    private string Refused(string world) =>
        Assert.Throws<AresContentException>(() => AresContent.Load(_directory).ArcSpawners(Map(world))).Message;

    // Made-up game data with one map that has every route and enemy table its shipped spawners name.
    private static GameDataSet Map(string world)
    {
        JsonArray rows = Rows(ShippedContent.Directory, world);
        string[] routes = [.. rows.SelectMany(row => row!["routes"]!.AsArray()).Select(route => (string)route!).Distinct(StringComparer.Ordinal)];
        string[] tables = [.. rows.Select(row => (string)row!["enemyTable"]!).Distinct(StringComparer.Ordinal)];
        return new SyntheticGameData()
            .WithMap(map => map with { World = map.World with { WorldName = world }, SplinePaths = [.. routes.Select(route => new SplinePathPlacement(route, false))] })
            .With(content => content with
            {
                EnemyTables = [.. tables.Select(table => new EnemyTable(table, [new EnemyGroup(1, [new EnemyGroupKind("DA_EnemyType_Synthetic", 1, 1)])]))],
            })
            .Build();
    }

    private static JsonArray Rows(string directory, string world) => JsonNode.Parse(File.ReadAllText(Path.Combine(directory, AresContent.ArcSpawnersFile(world))))!.AsArray();
}
