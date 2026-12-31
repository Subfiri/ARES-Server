using System.Net;
using System.Text.Json;
using Ares.Common.CommandLine;
using Ares.Common.Game;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Host.Services.Matchmaking;
using Ares.Structs.Backend.Matchmaking;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.Host.Tests;

/// <summary>The scenarios Host offers, from made-up raid maps.</summary>
public sealed class RaidScenariosTests
{
    [Fact]
    public void The_client_gets_the_dam_as_a_scenario_for_squads_of_three_at_its_location()
    {
        RaidScenarios scenarios = RaidScenarios.Of(SyntheticGameData.Create(), MapConditionPlan.None);

        Assert.Equal(GameNames.Maps.Dam, scenarios.Find("TheDam")?.Map);
        Assert.Equal(
            """{"matchmakingScenarios":[{"name":"TheDam","parameters":{"gameMode":"pioneer","mapName":"TheDam","roundsRequiredToPlay":0,"characterLevelRequiredToPlay":0,"maxSquadSize":3,"featureFlags":{}},"UISettings":{"visible":true,"disabled":false,"active":true,"visiblePeriods":[],"activePeriods":[]},"pioneerSettings":{"mapAssetId":-636184135,"mapConditions":{"isOptIn":false,"conditionSettings":[]}}}]}""",
            JsonSerializer.Serialize(scenarios.At(DateTimeOffset.UnixEpoch)));
    }

    [Fact]
    public void The_onboarding_raid_is_there_whatever_is_offered_and_changes_nothing_of_the_rest()
    {
        RaidScenarios scenarios = new([]);

        Assert.Same(RaidScenarios.Onboarding, scenarios.Find(ScenarioNames.Onboarding));
        Assert.Empty(scenarios.All);
        Assert.Equal(RaidScenarios.RegularSquad, scenarios.LargestSquad);
        Assert.DoesNotContain(GameNames.Maps.Onboarding, GameNames.Maps.All);
    }

    [Fact]
    public void Every_raid_map_with_data_is_offered_in_table_order_and_no_other()
    {
        RaidMap[] maps =
        [
            new(GameNames.Maps.Spaceport, "/Game/Maps/Spaceport", "Location.Spaceport", "Port", 7),
            new(GameNames.Maps.RivenTides, "/Game/Maps/Riven", "Location.Riven", "Tides", 8),
            new(GameNames.Maps.Dam, "/Game/Maps/Dam", "Location.Dam", "TheDam", 9),
        ];
        GameDataSet data = new SyntheticGameData().With(content => content with
        {
            RaidMaps = [.. maps],
            Maps = [.. content.Maps, content.Maps[0] with { World = content.Maps[0].World with { WorldName = GameNames.Maps.Spaceport } }],
        }).Build();

        RaidScenarios scenarios = RaidScenarios.Of(data, MapConditionPlan.None);

        Assert.Equal([("Port", GameNames.Maps.Spaceport, 7), ("TheDam", GameNames.Maps.Dam, 9)],
            scenarios.All.Select(scenario => (scenario.Name, scenario.Map, scenario.Menu.GameSettings.MapAssetId)));
        Assert.Null(scenarios.Find("Tides"));

        Assert.Equal(["Port"], RaidScenarios.Of(data, MapConditionPlan.None, "port").All.Select(scenario => scenario.Name));
        CommandLineException error = Assert.Throws<CommandLineException>(() => RaidScenarios.Of(data, MapConditionPlan.None, "Port", "Tides"));
        Assert.Contains("no raid map Tides; it has Port, TheDam", error.Message, StringComparison.Ordinal);

        // It names the maps that were left out, too.
        data = new SyntheticGameData().With(content => content with { RaidMaps = [.. maps], LeftOutMaps = [GameNames.Maps.RivenTides] }).Build();
        error = Assert.Throws<CommandLineException>(() => RaidScenarios.Of(data, MapConditionPlan.None, "TheDam", "Port"));
        Assert.Contains("no raid map Port; it has Tides, TheDam", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_scenario_names_the_lightings_its_map_draws_from()
    {
        GameDataSet data = new SyntheticGameData().WithMap(map => map with
        {
            LightingScenarios =
            [
                new LightingScenario("Lighting.Day", 2, [map.GameMode.LocationTag], "/Game/Day", 1),
                new LightingScenario("Lighting.Night", 0, [map.GameMode.LocationTag], "/Game/Night", 2),
                new LightingScenario("Lighting.Haze", 0, [map.GameMode.LocationTag], "/Game/Haze", 4),
                new LightingScenario("Lighting.Elsewhere", 1, ["GameMode.Location.Elsewhere"], "/Game/Elsewhere", 3),
            ],
            RoundLightingGroups = [new RoundLightingGroup("RoundConfigurationLighting.Night", [new WeightedLighting("Lighting.Night", 1)])],
        }).Build();

        RaidScenarios scenarios = RaidScenarios.Of(data, MapConditionPlan.None);
        Assert.Equal(["Lighting.Day", "Lighting.Haze", "Lighting.Elsewhere"], scenarios.Find("TheDam")!.Lightings);

        scenarios.RequireLighting("Lighting.Day");
        scenarios.RequireLighting("Lighting.Haze");
        CommandLineException error = Assert.Throws<CommandLineException>(() => scenarios.RequireLighting("Lighting.Night"));
        Assert.Contains("no offered map has Lighting.Night; they have Lighting.Day, Lighting.Elsewhere, Lighting.Haze", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_raid_starts_on_the_map_of_its_scenario_with_the_set_lighting_only_where_the_map_has_it()
    {
        RaidLaunch launch = new("ARES-Raid", "token", "secret", IPAddress.Loopback, "host", 7777, 17778, 16, 60, "Lighting.Day", RaidSettings.Default with { GearWearRate = 0.5 }, null, "content");
        MatchmakingScenario menu = RaidScenarios.Of(SyntheticGameData.Create(), MapConditionPlan.None).All[0].Menu;

        IReadOnlyList<string> port = RaidProcesses.Arguments(launch, new RaidScenario(menu with { Name = "Port" }, GameNames.Maps.Spaceport, ["Lighting.Dusk"]), "NightRaid", 7778, 17779);
        IReadOnlyList<string> dam = RaidProcesses.Arguments(launch, new RaidScenario(menu, GameNames.Maps.Dam, ["Lighting.Dusk", "Lighting.Day"]), null, 7777, 17778);

        Assert.Equal((GameNames.Maps.Spaceport, "Port", "7778", "17779"), (After(port, "--map"), After(port, "--scenario"), After(port, "--port"), After(port, "--control-port")));
        Assert.DoesNotContain("--lighting", port);
        Assert.Equal("NightRaid", After(port, "--map-condition"));
        Assert.DoesNotContain("--map-condition", dam);
        Assert.Equal((GameNames.Maps.Dam, "TheDam", "Lighting.Day"), (After(dam, "--map"), After(dam, "--scenario"), After(dam, "--lighting")));
        Assert.Equal("0.5", After(dam, "--gear-wear-rate"));

        // The onboarding raid is for one player, whatever the others take.
        IReadOnlyList<string> onboarding = RaidProcesses.Arguments(launch, RaidScenarios.Onboarding, null, 7777, 17778);
        Assert.Equal(("16", "1"), (After(dam, "--max-players"), After(onboarding, "--max-players")));
        Assert.Equal((GameNames.Maps.Onboarding, ScenarioNames.Onboarding), (After(onboarding, "--map"), After(onboarding, "--scenario")));
        Assert.DoesNotContain("--lighting", onboarding);

        // Only plugins with code for raids add an argument.
        Assert.DoesNotContain("--plugins-dir", dam);
        Assert.Equal([.. dam, "--plugins-dir", "copies"], RaidProcesses.Arguments(launch with { PluginsDirectory = "copies" }, new RaidScenario(menu, GameNames.Maps.Dam, ["Lighting.Day"]), null, 7777, 17778));
        return;

        static string After(IReadOnlyList<string> arguments, string option) => arguments[arguments.ToList().IndexOf(option) + 1];
    }
}
