using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game;

namespace Ares.Common.Tests;

/// <summary>Loading some of the maps of a game data directory, and content that names the ones left out.</summary>
public sealed class MapSelectionTests : IDisposable
{
    // No game data holds it, so nothing is loaded and every extracted map is one of the others.
    private const string NoMap = "NoMap_P";

    private readonly string _directory = Directory.CreateTempSubdirectory("ares-maps-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_selection_includes_every_map_or_only_its_own()
    {
        Assert.True(MapSelection.All.Includes(GameNames.Maps.Dam, "TheDam"));
        Assert.True(MapSelection.Only(GameNames.Maps.Dam).Includes(GameNames.Maps.Dam, "TheDam"));
        Assert.False(MapSelection.Only(GameNames.Maps.Dam).Includes(GameNames.Maps.Spaceport, "Spaceport"));
    }

    [Fact]
    public void A_server_that_offers_some_scenarios_includes_only_their_maps()
    {
        Assert.False(MapSelection.Offered([]).Navigation);
        Assert.True(MapSelection.Offered([]).Includes(GameNames.Maps.Dam, null));
        MapSelection offered = MapSelection.Offered(["thedam", "Spaceport"]);
        Assert.True(offered.Includes(GameNames.Maps.Dam, "TheDam"));
        Assert.True(offered.Includes(GameNames.Maps.Spaceport, "Spaceport"));
        Assert.False(offered.Includes(GameNames.Maps.BlueGate, "TheBlueGate"));
        Assert.False(offered.Includes(NoMap, null));
    }

    [RealDataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_broken_map_stops_only_the_servers_that_offer_it(bool missing)
    {
        // The real data, whose files are linked, but for one table of the Spaceport.
        string broken = Path.Combine(_directory, "maps", GameNames.Maps.Spaceport, "world.json");
        LinkRealDataExcept(broken);
        if (!missing)
        {
            File.WriteAllText(broken, "[]");
        }

        GameDataSet data = GameDataSet.Load(_directory, MapSelection.Offered(["TheDam"]));
        Assert.Equal([GameNames.Maps.Dam], data.Maps.Select(map => map.WorldName));
        Assert.Equal(RealGameData.Data.Maps.Select(map => map.WorldName).Except([GameNames.Maps.Dam]), data.LeftOutMaps);
        GameDataException error = Assert.Throws<GameDataException>(() => GameDataSet.Load(_directory, MapSelection.Offered([])));
        Assert.Contains(broken, error.Message, StringComparison.Ordinal);
    }

    [RealDataFact]
    public void Only_the_selected_map_is_loaded_and_the_rest_stay_known()
    {
        GameDataSet dam = GameDataSet.Load(RealGameData.Directory!, MapSelection.Only(GameNames.Maps.Dam) with { Navigation = false });
        Assert.Equal([GameNames.Maps.Dam], dam.Maps.Select(map => map.WorldName));
        Assert.Equal(GameNames.Maps.All.Except([GameNames.Maps.Dam]).Order(StringComparer.Ordinal), dam.OtherMaps.Order(StringComparer.Ordinal));
        Assert.Empty(dam.Map(GameNames.Maps.Dam).AirNavigation.Octrees);
        Assert.Empty(dam.Map(GameNames.Maps.Dam).GroundNavigation.Meshes);
        Assert.NotEmpty(RealGameData.Dam.AirNavigation.Octrees);

        // Data of fewer maps knows the raid maps it lacks, too.
        Assert.Equal(GameNames.Maps.All.Except(RealGameData.Data.Maps.Select(map => map.WorldName)), RealGameData.Data.OtherMaps);
    }

    [RealDataFact]
    public void Content_may_name_what_only_a_map_left_out_has()
    {
        GameDataSet data = GameDataSet.Load(RealGameData.Directory!, MapSelection.Only(NoMap));
        Assert.Empty(data.Maps);
        Assert.Contains(GameNames.Maps.Dam, data.OtherMaps);
        AresContent content = ShippedContent.Value;
        LoadoutDefinitions items = content.ItemDefinitions(data);
        Assert.NotNull(content.LootRules(data, items));
        Assert.NotNull(content.LootSpawn(data));
        Assert.NotNull(content.VisibilityBlockers(data));
        Assert.Empty(content.ArcSpawners(data));
    }

    [RealDataTheory]
    [InlineData("indoor-volumes.json", true)]
    [InlineData("indoor-volumes.json", false)]
    [InlineData("power-circuits.json", true)]
    [InlineData("power-circuits.json", false)]
    [InlineData("power-generators.json", true)]
    [InlineData("power-generators.json", false)]
    [InlineData("harvesters.json", true)]
    [InlineData("harvesters.json", false)]
    [InlineData("landed-extractors.json", true)]
    [InlineData("landed-extractors.json", false)]
    public void Only_data_without_map_conditions_may_lack_the_tables_of_their_rules(string name, bool conditions)
    {
        string table = GameDataFiles.MapFile(GameNames.Maps.Dam, name);
        string[] left = conditions ? [table] : [table, GameTables.MapConditions];
        string manifest = Path.Combine(_directory, GameDataFiles.ManifestFileName);
        LinkRealDataExcept([manifest, .. left.Select(missing => Path.Combine(_directory, missing))]);
        JsonNode listed = JsonNode.Parse(File.ReadAllText(Path.Combine(RealGameData.Directory!, GameDataFiles.ManifestFileName)))!;
        JsonArray files = listed["files"]!.AsArray();
        foreach (JsonNode file in files.Where(file => left.Contains(file!["name"]!.GetValue<string>())).ToArray()!)
        {
            files.Remove(file);
        }

        File.WriteAllText(manifest, listed.ToJsonString());
        MapSelection dam = MapSelection.Only(GameNames.Maps.Dam) with { Navigation = false };
        if (conditions)
        {
            GameDataException error = Assert.Throws<GameDataException>(() => GameDataSet.Load(_directory, dam));
            Assert.Contains(table, error.Message, StringComparison.Ordinal);
            Assert.Contains("Run the ARES-GameDataExtract of this ARES version again", error.Message, StringComparison.Ordinal);
        }
        else
        {
            MapData map = GameDataSet.Load(_directory, dam).Map(GameNames.Maps.Dam);
            Assert.True(table == MapTables.PowerCircuits(map.WorldName) ? map.PowerCircuits.IsEmpty
                : table == MapTables.PowerGenerators(map.WorldName) ? map.PowerGenerators.IsEmpty
                : table == MapTables.Harvesters(map.WorldName) ? map.Harvesters.IsEmpty
                : table == MapTables.IndoorVolumes(map.WorldName) ? map.IndoorVolumes.IsEmpty
                : map.LandedExtractors.IsEmpty);
        }
    }

    [RealDataFact]
    public void Data_with_maps_has_to_have_the_carried_objects_and_the_probes_that_land()
    {
        // Data of an ARES that did not extract them yet.
        string manifest = Path.Combine(_directory, GameDataFiles.ManifestFileName);
        LinkRealDataExcept(manifest);
        foreach (string table in new[] { MapTables.CarryableGroups(GameNames.Maps.Dam), MapTables.CarryableSpawners(GameNames.Maps.Dam), GameTables.Carryables, GameTables.LandedProbes })
        {
            JsonNode listed = JsonNode.Parse(File.ReadAllText(Path.Combine(RealGameData.Directory!, GameDataFiles.ManifestFileName)))!;
            JsonArray files = listed["files"]!.AsArray();
            Assert.True(files.Remove(files.Single(file => file!["name"]!.GetValue<string>() == table)));
            File.WriteAllText(manifest, listed.ToJsonString());

            GameDataException error = Assert.Throws<GameDataException>(() => GameDataSet.Load(_directory, MapSelection.Only(GameNames.Maps.Dam) with { Navigation = false }));
            Assert.Contains(table, error.Message, StringComparison.Ordinal);
            Assert.Contains("ARES-GameDataExtract", error.Message, StringComparison.Ordinal);
        }
    }

    // Links the files of the real data into the test's directory, but for some.
    private void LinkRealDataExcept(params string[] left)
    {
        foreach (string file in Directory.EnumerateFiles(RealGameData.Directory!, "*", SearchOption.AllDirectories))
        {
            string link = Path.Combine(_directory, Path.GetRelativePath(RealGameData.Directory!, file));
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);
            if (!left.Contains(link))
            {
                File.CreateSymbolicLink(link, file);
            }
        }
    }
}
