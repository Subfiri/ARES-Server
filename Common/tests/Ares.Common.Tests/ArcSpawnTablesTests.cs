using System.Collections.Immutable;
using System.Text.Json;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>
/// The tables that fill a raid with ARCs: their JSON form and checks on made-up data, and the extracted values
/// (<see cref="RealGameData.DirectoryVariable"/>).
/// </summary>
public sealed class ArcSpawnTablesTests
{
    private const string Arc = "/Game/Synthetic/C_Arc.C_Arc_C";

    private static readonly ArcSpawnNode s_root = new("Root", "Map", ["RoundConfiguration.Synthetic"], null, false, 1, 2, true, 1, [1, 2], []);
    private static readonly ArcSpawnNode s_early = new("Early", "Early", [], null, true, 0, 0, false, 0.75, [], [new ArcSpawnContainer(0, 1, ["Spawner_1"])]);
    private static readonly ArcSpawnNode s_late = new("Late", "Late", [], "SyntheticEvent", false, 0, 0, false, 0.25, [], []);
    private static readonly EnemyTable s_table = new("EGT_Synthetic", [new EnemyGroup(0.5, [new EnemyGroupKind("DA_EnemyType_Synthetic", 0, 2)])]);

    [Fact]
    public void Rows_read_back_from_their_json()
    {
        string node = JsonSerializer.Serialize(s_root, GameDataJsonContext.Default.ArcSpawnNode);
        string spawning = JsonSerializer.Serialize(s_early, GameDataJsonContext.Default.ArcSpawnNode);
        string table = JsonSerializer.Serialize(s_table, GameDataJsonContext.Default.EnemyTable);

        Assert.Equal(node, JsonSerializer.Serialize(JsonSerializer.Deserialize(node, GameDataJsonContext.Default.ArcSpawnNode)!, GameDataJsonContext.Default.ArcSpawnNode));
        Assert.Equal("Spawner_1", JsonSerializer.Deserialize(spawning, GameDataJsonContext.Default.ArcSpawnNode)!.Containers[0].Spawners[0]);
        Assert.Equal(new EnemyGroupKind("DA_EnemyType_Synthetic", 0, 2), JsonSerializer.Deserialize(table, GameDataJsonContext.Default.EnemyTable)!.Groups[0].Kinds[0]);
    }

    [Fact]
    public void Tables_are_found_by_name_and_costs_by_class()
    {
        GameDataSet data = Data([s_table], [new ArcSpawnCost(Arc, 16)], s_root, s_early, s_late);

        Assert.Same(s_table, data.EnemyTables["EGT_Synthetic"]);
        Assert.Equal(16, data.ArcSpawnCosts[Arc]);
        Assert.Equal([s_root, s_early, s_late], data.Maps[0].ArcSpawnNodes);
    }

    [Fact]
    public void Nodes_that_are_no_trees_or_cannot_be_drawn_are_refused()
    {
        Refused("names subnode 3 of 3 nodes", s_root with { Subnodes = [3] }, s_early, s_late);
        Refused("names subnode -1", s_root with { Subnodes = [-1] }, s_early, s_late);
        Refused("Early is listed as a subnode twice", s_root, s_early, s_late with { Subnodes = [1] });
        Refused("their own subnodes", s_root with { Subnodes = [2] }, s_early with { Subnodes = [1] }, s_late);
        Refused("two ARC spawn nodes are named Root", s_root, s_early, s_late with { Name = "Root" });
        Refused("node Root needs", s_root with { SubnodesMin = 3 }, s_early, s_late);
        Refused("node Late needs", s_root, s_early, s_late with { Weight = double.NaN });
        Refused("node Early needs", s_root, s_early with { Containers = [new ArcSpawnContainer(-1, 1, ["Spawner_1"])] }, s_late);
    }

    [Fact]
    public void Tables_and_costs_that_cannot_be_used_are_refused()
    {
        EnemyTable negative = s_table with { Groups = [new EnemyGroup(-1, [])] };
        EnemyTable reversed = s_table with { Groups = [new EnemyGroup(1, [new EnemyGroupKind("DA_EnemyType_Synthetic", 2, 1)])] };

        Assert.Contains("EGT_Synthetic needs", Assert.Throws<GameDataException>(() => Data([negative], [])).Message, StringComparison.Ordinal);
        Assert.Contains("EGT_Synthetic needs", Assert.Throws<GameDataException>(() => Data([reversed], [])).Message, StringComparison.Ordinal);
        Assert.Contains("twice", Assert.Throws<GameDataException>(() => Data([s_table, s_table], [])).Message, StringComparison.Ordinal);
        Assert.Contains("is negative", Assert.Throws<GameDataException>(() => Data([], [new ArcSpawnCost(Arc, -1)])).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_enemy_tables_and_spawn_costs_build_cleanly()
    {
        GameDataSet data = Data([], []);
        Assert.Empty(data.EnemyTables);
        Assert.Empty(data.ArcSpawnCosts);
    }

    [RealDataFact]
    public void Every_arc_has_its_enemy_table_and_its_cost()
    {
        GameDataSet data = RealGameData.Data;

        Assert.All(Arcs.All, arc => Assert.Contains(data.EnemyTables.Values, table => table.Groups.Any(group => group.Kinds.Any(kind => kind.EnemyType == arc.EnemyType))));
        Assert.Equal(data.ArcDamage.ByClass.Keys.Order(StringComparer.Ordinal), data.ArcSpawnCosts.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((16, 16), (data.ArcSpawnCosts[Arcs.Wasp.Class.Class], data.ArcSpawnCosts[Arcs.Hornet.Class.Class]));
    }

    private static void Refused(string problem, params ArcSpawnNode[] nodes) =>
        Assert.Contains(problem, Assert.Throws<GameDataException>(() => Data([], [], nodes)).Message, StringComparison.Ordinal);

    private static GameDataSet Data(ImmutableArray<EnemyTable> tables, ImmutableArray<ArcSpawnCost> costs, params ArcSpawnNode[] nodes) => new SyntheticGameData()
        .WithMap(map => map with { ArcSpawnNodes = [.. nodes] })
        .With(content => content with { EnemyTables = tables, ArcSpawnCosts = costs })
        .Build();
}
