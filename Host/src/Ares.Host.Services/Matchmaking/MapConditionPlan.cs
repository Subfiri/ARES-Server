using Ares.Common.CommandLine;
using Ares.Common.Game.Content;
using Ares.Common.Game.Raids;
using Ares.Common.GameData;
using Ares.Structs.Game.World;

namespace Ares.Host.Services.Matchmaking;

/// <summary>The map conditions each map offers: the content's schedule, checked against the game data and cut down to what the operator allows.</summary>
public sealed class MapConditionPlan
{
    private readonly Dictionary<string, MapConditionTurns> _regular = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MapConditionTurns> _optional = new(StringComparer.Ordinal);

    private MapConditionPlan()
    {
    }

    /// <summary>A plan without any map condition.</summary>
    public static MapConditionPlan None { get; } = new();

    /// <summary>Makes the plan. Game data extracted before map conditions were read has none, and then neither has the plan.</summary>
    /// <param name="gameData">The game data.</param>
    /// <param name="schedule">The content's schedule.</param>
    /// <param name="allowed">
    /// Names of the only conditions to offer, on the maps whose schedule has them, off rotation or not, and without the turns in
    /// between; empty offers none, and null follows the schedule.
    /// </param>
    /// <returns>The plan.</returns>
    /// <exception cref="AresContentException">The schedule names a map or a condition the game data does not have.</exception>
    /// <exception cref="CommandLineException">No map's schedule has a condition of <paramref name="allowed"/>.</exception>
    public static MapConditionPlan Of(GameDataSet gameData, MapConditionSchedule schedule, IReadOnlyList<string>? allowed)
    {
        ArgumentNullException.ThrowIfNull(gameData);
        ArgumentNullException.ThrowIfNull(schedule);
        if (allowed is { Count: 0 } || (allowed is null && gameData.MapConditions.Count == 0))
        {
            return None;
        }

        if (gameData.MapConditions.Count == 0)
        {
            throw new CommandLineException("--map-conditions: the game data has no map conditions; extract it again with this version of ARES");
        }

        Check(gameData, schedule);
        string[] offered = [.. schedule.Maps.Values.SelectMany(rotations => rotations.Names).Distinct(StringComparer.Ordinal)];
        if (allowed?.FirstOrDefault(name => !offered.Contains(name, StringComparer.OrdinalIgnoreCase)) is { } unknown)
        {
            throw new CommandLineException($"--map-conditions: no map of {AresContent.MapConditionsFile} has {unknown}; they have {string.Join(", ", offered.Order(StringComparer.Ordinal))}");
        }

        HashSet<string> noFreeLoadout = new(schedule.NoFreeLoadout ?? [], StringComparer.OrdinalIgnoreCase);
        MapConditionPlan plan = new();
        foreach ((string map, MapConditionRotations rotations) in schedule.Maps)
        {
            Add(plan._regular, map, rotations.Regular);
            Add(plan._optional, map, allowed is null ? rotations.Optional : [.. rotations.Optional, .. rotations.OffRotation]);
        }

        return plan;

        void Add(Dictionary<string, MapConditionTurns> turns, string map, IReadOnlyList<string?> names)
        {
            RoundConfiguration?[] conditions =
            [
                .. (allowed is null ? names : names.Where(name => name is not null && allowed.Contains(name, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.Ordinal))
                    .Select(name =>
                    {
                        if (name is null)
                        {
                            return null;
                        }

                        RoundConfiguration condition = gameData.MapConditions[name];
                        return noFreeLoadout.Contains(condition.Key) ? condition with { AllowsFreeLoadout = false } : condition;
                    }),
            ];
            if (conditions.Any(condition => condition is not null))
            {
                turns.Add(map, new MapConditionTurns(conditions, schedule.Clock));
            }
        }
    }

    /// <summary>The conditions a map's regular raid goes through.</summary>
    /// <param name="scenario">Scenario name of the map.</param>
    /// <returns>The conditions, or null when it is always a plain raid.</returns>
    public MapConditionTurns? Regular(string scenario) => _regular.GetValueOrDefault(scenario);

    /// <summary>The conditions of the raid a map offers next to its regular one.</summary>
    /// <param name="scenario">Scenario name of the map.</param>
    /// <returns>The conditions, or null when it never offers one.</returns>
    public MapConditionTurns? Optional(string scenario) => _optional.GetValueOrDefault(scenario);

    private static void Check(GameDataSet gameData, MapConditionSchedule schedule)
    {
        foreach ((string map, MapConditionRotations rotations) in schedule.Maps)
        {
            if (!gameData.RaidMaps.Any(known => known.Scenario == map))
            {
                throw new AresContentException($"{AresContent.MapConditionsFile}: the game data has no raid map {map}; it has {string.Join(", ", gameData.RaidMaps.Select(known => known.Scenario))}");
            }

            if (rotations.Names.FirstOrDefault(name => !gameData.MapConditions.ContainsKey(name)) is { } unknown)
            {
                throw new AresContentException($"{AresContent.MapConditionsFile}: {map}: the game data has no map condition {unknown}; it has "
                    + string.Join(", ", gameData.MapConditions.Keys.Order(StringComparer.Ordinal)));
            }
        }
    }
}
