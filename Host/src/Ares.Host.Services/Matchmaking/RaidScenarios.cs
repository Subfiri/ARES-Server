using Ares.Common.CommandLine;
using Ares.Common.GameData;
using Ares.Structs.Backend.Matchmaking;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.Host.Services.Matchmaking;

/// <summary>A scenario players can start: its entry in the client's map selection and the map its raids run.</summary>
/// <param name="Menu">What the client is told about it, without its map conditions.</param>
/// <param name="Map">World name of the map.</param>
/// <param name="Lightings">Tags of the lightings its raids draw from.</param>
/// <param name="Conditions">The map conditions its raids go through; null when they never have one.</param>
public sealed record RaidScenario(MatchmakingScenario Menu, string Map, IReadOnlyList<string> Lightings, MapConditionTurns? Conditions = null)
{
    /// <summary>The name tickets, raids and the client know the scenario by.</summary>
    public string Name => Menu.Name;

    /// <summary>True for a raid offered next to the map's regular one, which exists only while a map condition is in force.</summary>
    public bool IsOptional => Menu.GameSettings.MapConditions.IsOptIn;

    /// <summary>What the client is told about it at a time.</summary>
    /// <param name="now">The time.</param>
    /// <returns>Its entry, with the map condition in force and the coming ones.</returns>
    public MatchmakingScenario MenuAt(DateTimeOffset now) => Conditions is null
        ? Menu
        : Menu with { GameSettings = Menu.GameSettings with { MapConditions = Menu.GameSettings.MapConditions with { ConditionSettings = Conditions.Announced(now) } } };
}

/// <summary>The scenarios Host offers, and the onboarding raid, which it offers to nobody but starts for an account in its first start.</summary>
public sealed class RaidScenarios
{
    /// <summary>The onboarding raid (<see cref="RaidQueue.IsPrivate"/>). It has no lighting to choose and no map conditions.</summary>
    public static RaidScenario Onboarding { get; } = new(
        new MatchmakingScenario(
            ScenarioNames.Onboarding,
            new ScenarioParameters(ScenarioNames.RaidGameMode, ScenarioNames.Onboarding, 0, 0, MaxSquadSize: 1, new UnknownFeatureFlags()),
            new ScenarioUiSettings(Visible: false, Disabled: false, Active: true, [], []),
            new ScenarioGameSettings(0, new MapConditions(IsOptIn: false, []))),
        GameNames.Maps.Onboarding,
        []);

    /// <summary>Most players a regular raid takes as one squad.</summary>
    public const int RegularSquad = 3;

    private readonly Dictionary<string, RaidScenario> _byName;

    /// <summary>Creates the list.</summary>
    /// <param name="scenarios">The scenarios, in the order the client gets them.</param>
    public RaidScenarios(IReadOnlyList<RaidScenario> scenarios)
    {
        ArgumentNullException.ThrowIfNull(scenarios);
        Dictionary<string, RaidScenario> byName = new(StringComparer.Ordinal);
        foreach (RaidScenario scenario in scenarios)
        {
            ArgumentNullException.ThrowIfNull(scenario);
            if (!byName.TryAdd(scenario.Name, scenario))
            {
                throw new ArgumentException($"Duplicate raid scenario '{scenario.Name}'.", nameof(scenarios));
            }
        }

        All = scenarios;
        byName[Onboarding.Name] = Onboarding;
        _byName = byName;
    }

    /// <summary>The scenarios players choose from, in the order the client gets them; without the onboarding raid.</summary>
    public IReadOnlyList<RaidScenario> All { get; }

    /// <summary>Most players any of the scenarios takes as one squad: a larger party could start none.</summary>
    public int LargestSquad => Math.Max(1, All.Select(scenario => scenario.Menu.Parameters.MaxSquadSize).DefaultIfEmpty(RegularSquad).Max());

    /// <summary>
    /// A regular raid on each raid map the game data has, in <see cref="GameDataSet.RaidMaps"/> order, each followed by the
    /// map's optional raid when the plan has map conditions for one.
    /// </summary>
    /// <param name="gameData">The game data.</param>
    /// <param name="conditions">The map conditions of each map.</param>
    /// <param name="offered">Scenario names of the only maps to offer; none offers them all.</param>
    /// <returns>The scenarios.</returns>
    /// <exception cref="CommandLineException">A name of <paramref name="offered"/> is no raid map of the game data.</exception>
    public static RaidScenarios Of(GameDataSet gameData, MapConditionPlan conditions, params IReadOnlyList<string> offered)
    {
        ArgumentNullException.ThrowIfNull(gameData);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(offered);
        (RaidMap Map, MapData Data)[] all = [.. gameData.RaidMaps.Where(map => gameData.FindMap(map.World) is not null).Select(map => (map, gameData.FindMap(map.World)!))];
        if (offered.FirstOrDefault(name => !all.Any(entry => IsNamed(entry.Map, name))) is not { } unknown)
        {
            return new RaidScenarios([.. all.Where(entry => offered.Count == 0 || offered.Any(name => IsNamed(entry.Map, name))).SelectMany(entry => Scenarios(entry.Map, entry.Data))]);
        }

        IEnumerable<string> known = gameData.RaidMaps.Where(map => gameData.FindMap(map.World) is not null || gameData.LeftOutMaps.Contains(map.World))
            .Select(map => map.Scenario);
        throw new CommandLineException($"--raid-maps: the game data has no raid map {unknown}; it has {string.Join(", ", known)}");

        IEnumerable<RaidScenario> Scenarios(RaidMap map, MapData data)
        {
            yield return Scenario(map, data, map.Scenario, isOptional: false, conditions.Regular(map.Scenario));
            if (conditions.Optional(map.Scenario) is { } optional)
            {
                yield return Scenario(map, data, map.Scenario + ScenarioNames.OptionalSuffix, isOptional: true, optional);
            }
        }
    }

    /// <summary>The list as the client gets it at a time.</summary>
    /// <param name="now">The time.</param>
    /// <returns>The scenarios with their map conditions.</returns>
    public ScenariosResponse At(DateTimeOffset now) => new([.. All.Select(scenario => scenario.MenuAt(now))]);

    /// <summary>A scenario by its name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The scenario, also <see cref="Onboarding"/>, or null when Host has none of that name.</returns>
    public RaidScenario? Find(string? name) => string.IsNullOrWhiteSpace(name) ? null : _byName.GetValueOrDefault(name);

    /// <summary>Refuses a lighting for the raids that none of the scenarios could have.</summary>
    /// <param name="lighting">Tag of the lighting.</param>
    /// <exception cref="CommandLineException">No scenario's map has it.</exception>
    public void RequireLighting(string lighting)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lighting);
        if (!All.Any(scenario => scenario.Lightings.Contains(lighting)))
        {
            throw new CommandLineException($"--raid-lighting: no offered map has {lighting}; they have "
                + string.Join(", ", All.SelectMany(scenario => scenario.Lightings).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)));
        }
    }

    /// <summary>The map conditions of a list that no scenario ever has.</summary>
    /// <param name="conditions">Names of map conditions.</param>
    /// <returns>Those names.</returns>
    public IReadOnlyList<string> WithoutMap(IReadOnlyList<string> conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        return
        [
            .. conditions.Except(All.SelectMany(scenario => scenario.Conditions?.Conditions ?? []).Select(condition => condition.Key), StringComparer.OrdinalIgnoreCase),
        ];
    }

    // The map selection places a scenario on the map by its location's asset id.
    private static RaidScenario Scenario(RaidMap map, MapData data, string name, bool isOptional, MapConditionTurns? conditions) => new(
        new MatchmakingScenario(
            name,
            new ScenarioParameters(ScenarioNames.RaidGameMode, map.Scenario, 0, 0, RegularSquad, new UnknownFeatureFlags()),
            new ScenarioUiSettings(Visible: true, Disabled: false, Active: true, [], []),
            new ScenarioGameSettings(map.LocationAssetId, new MapConditions(isOptional, []))),
        map.World,
        [.. data.SelectableLightings.Select(row => row.Tag)],
        conditions);

    private static bool IsNamed(RaidMap map, string name) => string.Equals(map.Scenario, name, StringComparison.OrdinalIgnoreCase);
}
