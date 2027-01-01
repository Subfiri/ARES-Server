using System.Text.Json.Serialization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Trials;

/// <summary>The Trials file.</summary>
/// <param name="Enabled">Whether there are Trials.</param>
/// <param name="Level">The player level that opens them.</param>
/// <param name="UnlockItem">The item that level gives, by which the game opens them.</param>
/// <param name="IdleSteps">How many ranks a week without points costs.</param>
/// <param name="SeasonSteps">How many ranks lower a player begins the next season.</param>
/// <param name="Rewards">What stars draw their reward from, by name.</param>
/// <param name="Seasons">The seasons, with their weeks.</param>
/// <param name="Ranks">The ranks of every season.</param>
/// <param name="Trials">The Trials of every week.</param>
internal sealed record TrialsDocument(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("unlockItem")] ItemDescription UnlockItem,
    [property: JsonPropertyName("idleSteps")] int IdleSteps,
    [property: JsonPropertyName("seasonSteps")] int SeasonSteps,
    [property: JsonPropertyName("rewards")] IReadOnlyDictionary<string, IReadOnlyList<TrialLot>> Rewards,
    [property: JsonPropertyName("seasons")] IReadOnlyList<TrialSeason> Seasons,
    [property: JsonPropertyName("ranks")] IReadOnlyList<TrialRank> Ranks,
    [property: JsonPropertyName("trials")] IReadOnlyList<Trial> Trials);

/// <summary>Something a star may give.</summary>
/// <param name="Item">The item's asset id.</param>
/// <param name="Weight">How often it is drawn, against the weights of the others.</param>
/// <param name="Amount">How many.</param>
public sealed record TrialLot(
    [property: JsonPropertyName("item")] long Item,
    [property: JsonPropertyName("weight")] double Weight,
    [property: JsonPropertyName("amount")] long Amount = 1);

/// <summary>A season of the ranks. The dates are in Unix seconds.</summary>
/// <param name="Id">Its id.</param>
/// <param name="StartAt">When it starts.</param>
/// <param name="EndAt">When it ends.</param>
/// <param name="Windows">Its weeks.</param>
public sealed record TrialSeason(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("startAt")] long StartAt,
    [property: JsonPropertyName("endAt")] long EndAt,
    [property: JsonPropertyName("windows")] IReadOnlyList<TrialWindow> Windows);

/// <summary>A week of a season, in Unix seconds.</summary>
public sealed record TrialWindow(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("startAt")] long StartAt,
    [property: JsonPropertyName("endAt")] long EndAt);

/// <summary>A rank of a season.</summary>
/// <param name="Id">Its id.</param>
/// <param name="SeasonId">The season.</param>
/// <param name="Index">Its place among the ranks, 0 for the lowest.</param>
/// <param name="Color">Its color, as <c>#rrggbb</c>.</param>
/// <param name="IconAssetId">Asset id of its picture.</param>
/// <param name="Size">How many players the game says are in one of its tables.</param>
/// <param name="Shares">What becomes of the shares of a table at the end of a week, from the top.</param>
/// <param name="TopN">It is for the first of all in the rank below.</param>
/// <param name="Rewards">What it gives at the end of the season; null for nothing.</param>
public sealed record TrialRank(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("seasonId")] long SeasonId,
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("color")] string Color,
    [property: JsonPropertyName("iconAssetId")] long IconAssetId,
    [property: JsonPropertyName("size")] int Size,
    [property: JsonPropertyName("shares")] IReadOnlyList<TrialShare> Shares,
    [property: JsonPropertyName("topN")] bool TopN = false,
    [property: JsonPropertyName("rewards")] IReadOnlyList<RewardItem>? Rewards = null);

/// <summary>So much of a table, after the shares before it, goes so many ranks up.</summary>
public sealed record TrialShare(
    [property: JsonPropertyName("share")] double Share,
    [property: JsonPropertyName("up")] int Up);

/// <summary>A star of a Trial.</summary>
/// <param name="Points">The points it takes.</param>
/// <param name="Reward">The name of what it draws its reward from.</param>
public sealed record TrialStar(
    [property: JsonPropertyName("points")] int Points,
    [property: JsonPropertyName("reward")] string Reward);
