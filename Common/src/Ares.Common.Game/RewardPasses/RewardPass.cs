using System.Text.Json.Serialization;

namespace Ares.Common.Game.RewardPasses;

/// <summary>A Reward Pass.</summary>
/// <param name="BattlePassId">Its id. Accounts keep their progress under it and the ids of its entries.</param>
/// <param name="Name">Its English name, for operators and errors.</param>
/// <param name="AssetId">The item every pass names.</param>
/// <param name="Points">Technical name of the currency of its points.</param>
/// <param name="StartAt">When it starts, in Unix seconds.</param>
/// <param name="EndAt">When it ends, in Unix seconds.</param>
/// <param name="FreeItem">The item everybody owns who has the pass.</param>
/// <param name="Pages">Its pages.</param>
/// <param name="PremiumItem">The item of those who bought it; null for a pass that is not sold.</param>
public sealed record RewardPass(
    [property: JsonPropertyName("battlePassId")] long BattlePassId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("assetId")] long AssetId,
    [property: JsonPropertyName("points")] string Points,
    [property: JsonPropertyName("startAt")] long StartAt,
    [property: JsonPropertyName("endAt")] long EndAt,
    [property: JsonPropertyName("freeItem")] long FreeItem,
    [property: JsonPropertyName("pages")] IReadOnlyList<RewardPassPage> Pages,
    [property: JsonPropertyName("premiumItem")] long? PremiumItem = null)
{
    /// <summary>Its rewards on all pages, by level.</summary>
    [JsonIgnore]
    public IReadOnlyList<RewardPassEntry> Entries => field ??= [.. Pages.SelectMany(page => page.Entries).OrderBy(entry => entry.Level)];

    /// <summary>Whether players can go on with it at <paramref name="now"/>, in Unix seconds.</summary>
    public bool IsOpen(long now) => now >= StartAt && now < EndAt;
}

/// <summary>A page of a Reward Pass.</summary>
/// <param name="PageId">The page's id.</param>
/// <param name="Entries">Its rewards.</param>
public sealed record RewardPassPage(
    [property: JsonPropertyName("pageId")] long PageId,
    [property: JsonPropertyName("entries")] IReadOnlyList<RewardPassEntry> Entries);

/// <summary>A reward of a Reward Pass.</summary>
/// <param name="EntryId">The entry's id.</param>
/// <param name="Level">Its level, from 1.</param>
/// <param name="Cost">The points it takes.</param>
/// <param name="Rewards">What it gives.</param>
/// <param name="Premium">Only for those who bought the pass.</param>
/// <param name="Shown">What the menu shows instead of <paramref name="Rewards"/>, such as an outfit in the color it gives; null for the same.</param>
/// <param name="Style">Asset id of how its card looks; 0 for the usual look.</param>
public sealed record RewardPassEntry(
    [property: JsonPropertyName("entryId")] long EntryId,
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("cost")] long Cost,
    [property: JsonPropertyName("rewards")] IReadOnlyList<RewardPassItem> Rewards,
    [property: JsonPropertyName("premium")] bool Premium = false,
    [property: JsonPropertyName("shown")] IReadOnlyList<RewardPassItem>? Shown = null,
    [property: JsonPropertyName("style")] long Style = 0);

/// <summary>An item a Reward Pass gives or shows.</summary>
/// <param name="Item">The item's asset id.</param>
/// <param name="Amount">How many.</param>
/// <param name="Hidden">Left out of the list the menu shows.</param>
/// <param name="Parts">What sits in its slots, such as the parts of an outfit; null for nothing.</param>
public sealed record RewardPassItem(
    [property: JsonPropertyName("item")] long Item,
    [property: JsonPropertyName("amount")] long Amount = 1,
    [property: JsonPropertyName("hidden")] bool Hidden = false,
    [property: JsonPropertyName("parts")] IReadOnlyList<RewardPassItem>? Parts = null)
{
    /// <summary>The item and everything in it.</summary>
    [JsonIgnore]
    public IEnumerable<RewardPassItem> All => [this, .. (Parts ?? []).SelectMany(part => part.All)];
}
