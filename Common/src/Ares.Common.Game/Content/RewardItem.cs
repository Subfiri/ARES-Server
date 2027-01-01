using System.Text.Json.Serialization;

namespace Ares.Common.Game.Content;

/// <summary>An item a Reward Pass or the store gives or shows.</summary>
/// <param name="Item">The item's asset id.</param>
/// <param name="Amount">How many.</param>
/// <param name="Hidden">Left out of the list the menu shows.</param>
/// <param name="Parts">What sits in its slots, such as the parts of an outfit; null for nothing.</param>
public sealed record RewardItem(
    [property: JsonPropertyName("item")] long Item,
    [property: JsonPropertyName("amount")] long Amount = 1,
    [property: JsonPropertyName("hidden")] bool Hidden = false,
    [property: JsonPropertyName("parts")] IReadOnlyList<RewardItem>? Parts = null)
{
    /// <summary>The item and everything in it.</summary>
    [JsonIgnore]
    public IEnumerable<RewardItem> All => [this, .. (Parts ?? []).SelectMany(part => part.All)];
}
