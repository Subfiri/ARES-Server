using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Matchmaking;

/// <summary>Response of <c>POST /v1/shared/scenarios</c>: the selectable matchmaking scenarios.</summary>
public sealed record ScenariosResponse(
    [property: JsonPropertyName("matchmakingScenarios")] IReadOnlyList<MatchmakingScenario> MatchmakingScenarios);

/// <summary>A selectable map/mode.</summary>
public sealed record MatchmakingScenario(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("parameters")] ScenarioParameters Parameters,
    [property: JsonPropertyName("UISettings")] ScenarioUiSettings UiSettings,
    [property: JsonPropertyName("pioneerSettings")] ScenarioGameSettings GameSettings);

/// <summary>Matchmaking parameters of a scenario.</summary>
public sealed record ScenarioParameters(
    [property: JsonPropertyName("gameMode")] string GameMode,
    [property: JsonPropertyName("mapName")] string MapName,
    [property: JsonPropertyName("roundsRequiredToPlay")] int RoundsRequiredToPlay,
    [property: JsonPropertyName("characterLevelRequiredToPlay")] int CharacterLevelRequiredToPlay,
    [property: JsonPropertyName("maxSquadSize")] int MaxSquadSize,
    [property: JsonPropertyName("featureFlags")] UnknownFeatureFlags FeatureFlags);

/// <summary>Menu visibility of a scenario.</summary>
public sealed record ScenarioUiSettings(
    [property: JsonPropertyName("visible")] bool Visible,
    [property: JsonPropertyName("disabled")] bool Disabled,
    [property: JsonPropertyName("active")] bool Active,
    [property: JsonPropertyName("visiblePeriods")] IReadOnlyList<UnknownSchedulePeriod> VisiblePeriods,
    [property: JsonPropertyName("activePeriods")] IReadOnlyList<UnknownSchedulePeriod> ActivePeriods);

/// <summary>Game-specific scenario settings (<c>pioneerSettings</c>).</summary>
public sealed record ScenarioGameSettings(
    [property: JsonPropertyName("mapAssetId")] int MapAssetId,
    [property: JsonPropertyName("mapConditions")] MapConditions MapConditions);

/// <summary>The map conditions of a scenario.</summary>
/// <param name="IsOptIn">True for a raid offered next to the map's regular one; false when the conditions change the regular raid.</param>
/// <param name="ConditionSettings">When each condition is in force; the client shows the earliest that is not over.</param>
public sealed record MapConditions(
    [property: JsonPropertyName("isOptIn")] bool IsOptIn,
    [property: JsonPropertyName("conditionSettings")] IReadOnlyList<MapConditionSetting> ConditionSettings);

/// <summary>Scenario feature flags; members not decoded yet.</summary>
public sealed record UnknownFeatureFlags;

/// <summary>A visibility/activity period; members not decoded yet.</summary>
public sealed record UnknownSchedulePeriod;

/// <summary>A map condition and the time it is in force. A start and a duration of 0 mean always.</summary>
/// <param name="Condition">Name of the condition.</param>
/// <param name="StartTime">Start, in Unix seconds.</param>
/// <param name="DurationInSecond">Duration in seconds.</param>
/// <param name="ConditionAssetId">Asset id of the condition's round configuration, by which the client finds its title and text.</param>
public sealed record MapConditionSetting(
    [property: JsonPropertyName("condition")] string Condition,
    [property: JsonPropertyName("startTime")] long StartTime,
    [property: JsonPropertyName("durationInSecond")] long DurationInSecond,
    [property: JsonPropertyName("conditionAssetId")] long ConditionAssetId);

/// <summary>Scenario, game mode and map names.</summary>
public static class ScenarioNames
{
    /// <summary>The Dam Battlegrounds scenario.</summary>
    public const string TheDam = "TheDam";

    /// <summary>The onboarding raid. The client asks for it by this name during a new player's first start, without a choice on the map screen.</summary>
    public const string Onboarding = "Onboarding";

    /// <summary>Follows a map's scenario name in the name of its optional scenario. The client reads the map from the part before the underscore.</summary>
    public const string OptionalSuffix = "_MapCondition";

    /// <summary>The game mode of regular raids.</summary>
    public const string RaidGameMode = "pioneer";
}
