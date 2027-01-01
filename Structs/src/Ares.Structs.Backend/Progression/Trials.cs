using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>The Trials among the definition tables, those of every week.</summary>
public sealed record TrialTable([property: JsonPropertyName("objectives")] IReadOnlyList<TrialDescription> Objectives);

/// <summary>A Trial: something to do in a raid, which gives points.</summary>
/// <param name="Id">Its id.</param>
/// <param name="RankWindowId">The week it is of.</param>
/// <param name="Type">What to do, see <see cref="QuestActionTypes"/>.</param>
/// <param name="Parameters">What to do it with, where and how.</param>
/// <param name="MapIds">Asset ids of the maps it counts on; null for every map.</param>
/// <param name="Multiplier">The points for one of what it counts.</param>
/// <param name="Milestones">Its stars.</param>
/// <param name="ImageId">Asset id of its picture.</param>
/// <param name="Description">Text key of what to do.</param>
/// <param name="LongDescription">Text key of more about it; empty for nothing.</param>
/// <param name="Title">Always empty.</param>
public sealed record TrialDescription(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("rankWindowId")] long RankWindowId,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("parameters")] IReadOnlyList<QuestObjectiveParameter> Parameters,
    [property: JsonPropertyName("mapIds")] IReadOnlyList<long>? MapIds,
    [property: JsonPropertyName("multiplier")] double Multiplier,
    [property: JsonPropertyName("milestones")] IReadOnlyList<TrialMilestone> Milestones,
    [property: JsonPropertyName("imageId")] long ImageId,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("longDescription")] string LongDescription,
    [property: JsonPropertyName("title")] string Title = "")
{
    /// <summary>Asset id of the map condition it counts under; null for every raid.</summary>
    [JsonPropertyName("mapCondition"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? MapCondition { get; init; }
}

/// <summary>A star of a Trial: the points it takes and what it gives.</summary>
public sealed record TrialMilestone(
    [property: JsonPropertyName("points")] int Points,
    [property: JsonPropertyName("reward")] QuestRewardPackage Reward);

/// <summary>The ranks among the definition tables, those of every season.</summary>
public sealed record RankTable([property: JsonPropertyName("ranks")] IReadOnlyList<RankDescription> Ranks);

/// <summary>A rank of a season.</summary>
/// <param name="Id">Its id.</param>
/// <param name="RankSeasonId">The season.</param>
/// <param name="Index">Its place among the ranks, 0 for the lowest.</param>
/// <param name="Title">Text key of its name.</param>
/// <param name="Description">Text key of its name again.</param>
/// <param name="Color">Its color, as <c>#rrggbb</c>.</param>
/// <param name="IconAssetId">Asset id of its picture.</param>
/// <param name="Size">How many players are in one of its tables.</param>
/// <param name="TopN">It is for the best of all players, not for a share of a table.</param>
/// <param name="Thresholds">What becomes of the shares of a table at the end of a week, from the top.</param>
/// <param name="Reward">What it gives at the end of the season.</param>
public sealed record RankDescription(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("rankSeasonId")] long RankSeasonId,
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("color")] string Color,
    [property: JsonPropertyName("iconAssetId")] long IconAssetId,
    [property: JsonPropertyName("size")] int Size,
    [property: JsonPropertyName("topN")] bool TopN,
    [property: JsonPropertyName("thresholds")] IReadOnlyList<RankThreshold> Thresholds,
    [property: JsonPropertyName("reward")] QuestRewardPackage Reward);

/// <summary>So much of a table, after the shares before it, goes so many ranks up.</summary>
public sealed record RankThreshold(
    [property: JsonPropertyName("percentile")] double Percentile,
    [property: JsonPropertyName("transition")] int Transition);

/// <summary>The seasons among the definition tables.</summary>
public sealed record SeasonTable([property: JsonPropertyName("seasons")] IReadOnlyList<RankSeason> Seasons);

/// <summary>A season of the ranks, with its weeks. The dates are in Unix seconds.</summary>
public sealed record RankSeason(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("startDate")] long StartDate,
    [property: JsonPropertyName("endDate")] long EndDate,
    [property: JsonPropertyName("windows")] IReadOnlyList<RankWindow> Windows);

/// <summary>A week of a season, in Unix seconds. It ends an hour or two before the next one begins.</summary>
public sealed record RankWindow(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("startDate")] long StartDate,
    [property: JsonPropertyName("endDate")] long EndDate);

/// <summary>Response of <c>GET /v1/pioneer/mastery/objectives</c>: how far the player is with every Trial.</summary>
public sealed record TrialsResponse([property: JsonPropertyName("objectives")] IReadOnlyList<TrialState> Objectives);

/// <summary>How far a player is with a Trial.</summary>
/// <param name="ObjectiveId">The Trial.</param>
/// <param name="RankWindowId">Its week.</param>
/// <param name="Amount">What was counted in the player's best raid; the points are this times the multiplier.</param>
/// <param name="MilestoneRewardStates">Of each star, see <see cref="TrialRewardStates"/>.</param>
/// <param name="StreakPoints">Always 0.</param>
/// <param name="StreakState">Always <c>NONE</c>.</param>
public sealed record TrialState(
    [property: JsonPropertyName("objectiveId")] int ObjectiveId,
    [property: JsonPropertyName("rankWindowId")] long RankWindowId,
    [property: JsonPropertyName("amount")] int Amount,
    [property: JsonPropertyName("milestoneRewardStates")] IReadOnlyList<string> MilestoneRewardStates,
    [property: JsonPropertyName("streakPoints")] int StreakPoints = 0,
    [property: JsonPropertyName("streakState")] string StreakState = "NONE");

/// <summary>What became of a reward of the Trials.</summary>
public static class TrialRewardStates
{
    /// <summary>Not earned.</summary>
    public const string Locked = "LOCKED";

    /// <summary>Earned, and not in the player's stash yet.</summary>
    public const string Unlocked = "UNLOCKED";

    /// <summary>The player has it.</summary>
    public const string Claimed = "CLAIMED";
}

/// <summary>Response of <c>GET /v1/pioneer/league</c>: the table of the player's rank in the last week they had points in.</summary>
public sealed record LeagueResponse(
    [property: JsonPropertyName("rankWindowId")] long RankWindowId,
    [property: JsonPropertyName("rankId")] long RankId,
    [property: JsonPropertyName("members")] IReadOnlyList<LeagueMember> Members);

/// <summary>A player in a table.</summary>
/// <param name="TenancyUserExternalId">User id.</param>
/// <param name="Points">Their points of the week.</param>
/// <param name="Position">Their place, from 1.</param>
/// <param name="Transition">How many ranks up the place is.</param>
public sealed record LeagueMember(
    [property: JsonPropertyName("tenancyUserExternalId")] long TenancyUserExternalId,
    [property: JsonPropertyName("points")] long Points,
    [property: JsonPropertyName("position")] int Position,
    [property: JsonPropertyName("transition")] int Transition);

/// <summary>Response of <c>GET /v1/pioneer/league/profiles</c>: the names of those in the player's table.</summary>
public sealed record LeagueProfilesResponse([property: JsonPropertyName("profiles")] IReadOnlyList<LeagueProfile> Profiles);

/// <summary>The name of a player in a table.</summary>
public sealed record LeagueProfile(
    [property: JsonPropertyName("tenancyUserId")] long TenancyUserId,
    [property: JsonPropertyName("displayName")] string DisplayName,
    [property: JsonPropertyName("displayNameDiscriminator")] string DisplayNameDiscriminator,
    [property: JsonPropertyName("thirdPartyUserId")] string ThirdPartyUserId = "",
    [property: JsonPropertyName("thirdPartyLastSeenAccountName")] string ThirdPartyLastSeenAccountName = "");

/// <summary>Request of <c>POST /v1/pioneer/rank/list</c>.</summary>
public sealed record RanksRequest([property: JsonPropertyName("tenancyUserExternalIds")] IReadOnlyList<long>? TenancyUserExternalIds);

/// <summary>Response of <c>POST /v1/pioneer/rank/list</c>: the ranks of players this week.</summary>
public sealed record RanksResponse(
    [property: JsonPropertyName("rankWindowId")] long RankWindowId,
    [property: JsonPropertyName("userRanks")] IReadOnlyList<UserRank> UserRanks);

public sealed record UserRank(
    [property: JsonPropertyName("tenancyUserExternalId")] long TenancyUserExternalId,
    [property: JsonPropertyName("rankId")] long RankId);

/// <summary>Response of <c>GET /v1/pioneer/seasonal-rewards</c>: what became of the reward of every season so far.</summary>
public sealed record SeasonalRewardsResponse([property: JsonPropertyName("states")] IReadOnlyList<SeasonalRewardState> States);

/// <summary>What became of the reward of a season.</summary>
/// <param name="RankSeasonId">The season.</param>
/// <param name="State">See <see cref="TrialRewardStates"/>.</param>
/// <param name="RankId">The rank the player ended it with; null for none.</param>
public sealed record SeasonalRewardState(
    [property: JsonPropertyName("rankSeasonId")] long RankSeasonId,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("rankId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? RankId = null);
