using System.Text.Json.Serialization;

namespace Ares.Common.Game.Trials;

/// <summary>A Trial: something to do in a raid of its week. A player's best raid counts.</summary>
/// <param name="Id">Its id. Accounts keep their progress under it.</param>
/// <param name="WindowId">The week it is of.</param>
/// <param name="ImageId">Asset id of its picture.</param>
/// <param name="Type">What to do, as in the goals of quests.</param>
/// <param name="Parameters">What to do it with, where and how, as in the goals of quests.</param>
/// <param name="Multiplier">The points for one of what it counts.</param>
/// <param name="Stars">Its stars, from the first.</param>
/// <param name="MapIds">Asset ids of the maps it counts on; null for every map.</param>
/// <param name="MapCondition">Asset id of the map condition it counts under; null for every raid.</param>
public sealed record Trial(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("windowId")] long WindowId,
    [property: JsonPropertyName("imageId")] long ImageId,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("parameters")] IReadOnlyDictionary<string, string> Parameters,
    [property: JsonPropertyName("multiplier")] double Multiplier,
    [property: JsonPropertyName("stars")] IReadOnlyList<TrialStar> Stars,
    [property: JsonPropertyName("mapIds")] IReadOnlyList<long>? MapIds = null,
    [property: JsonPropertyName("mapCondition")] long? MapCondition = null)
{
    /// <summary>The points for what was counted, whole ones.</summary>
    /// <param name="amount">What was counted.</param>
    public long Points(int amount) => (long)Math.Floor((amount * Multiplier) + 1e-6); // 0.7 times 10 is a little less than 7.

    /// <summary>How many stars what was counted is worth.</summary>
    /// <param name="amount">What was counted.</param>
    public int StarsFor(int amount) => Stars.Count(star => Points(amount) >= star.Points);
}
