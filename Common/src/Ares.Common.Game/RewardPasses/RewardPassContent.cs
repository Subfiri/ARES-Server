using System.Text.Json.Serialization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.RewardPasses;

/// <summary>
/// The Reward Passes (<see cref="AresContent.RewardPassesFile"/>): the points feats give go into the pass a player chose, and every level
/// they reach gives its reward.
/// </summary>
public sealed class RewardPassContent
{
    internal RewardPassContent(RewardPassesDocument file, Func<string, AresContentException> invalid)
    {
        (Enabled, PointsFrom, Items, Passes) = (file.Enabled, file.PointsFrom, file.Items, file.Passes);
        CheckOnce(Items.Select(item => item.GameAssetId));
        CheckOnce(Passes.Select(pass => pass.BattlePassId));
        CheckOnce(Passes.SelectMany(pass => pass.Entries).Select(entry => entry.EntryId));
        if (Items.FirstOrDefault(item => item.SlotConfig is not null) is { } slotted)
        {
            throw invalid($"item {slotted.GameAssetId} must be without slots");
        }

        HashSet<long> items = [.. Items.Select(item => item.GameAssetId)];
        foreach (RewardPass pass in Passes)
        {
            if (pass.StartAt >= pass.EndAt || !items.Contains(pass.FreeItem) || pass.PremiumItem is { } premium && !items.Contains(premium))
            {
                throw invalid($"pass {pass.BattlePassId} ({pass.Name}) must end after it starts, and have its freeItem and premiumItem among the items");
            }

            if (pass.Entries.FirstOrDefault(entry => entry is not { Level: > 0, Cost: >= 0, Rewards.Count: > 0 } || entry.Premium && pass.PremiumItem is null
                || entry.Rewards.Concat(entry.Shown ?? []).SelectMany(item => item.All).Any(item => item.Amount < 1)) is { } wrong)
            {
                throw invalid($"entry {wrong.EntryId} of pass {pass.BattlePassId} ({pass.Name}) needs a level from 1, a cost from 0, rewards with amounts from 1, and a premiumItem if it is premium");
            }
        }

        return;

        void CheckOnce(IEnumerable<long> ids)
        {
            if (ids.GroupBy(id => id).FirstOrDefault(id => id.Count() > 1) is { } twice)
            {
                throw invalid($"defines {twice.Key} twice");
            }
        }
    }

    /// <summary>Whether there are Reward Passes.</summary>
    public bool Enabled { get; }

    /// <summary>Technical name of the currency that becomes points of a pass.</summary>
    public string PointsFrom { get; }

    /// <summary>The items the passes need that nothing else defines: those that show that a player has a pass, and unlocks they give.</summary>
    public IReadOnlyList<ItemDescription> Items { get; }

    /// <summary>The passes, in the order the points go into them.</summary>
    public IReadOnlyList<RewardPass> Passes { get; }

    /// <summary>Technical names of the currencies of the passes.</summary>
    public IEnumerable<string> Currencies => Passes.Count == 0 ? [] : Passes.Select(pass => pass.Points).Prepend(PointsFrom).Distinct();
}

/// <summary>The Reward Passes file.</summary>
/// <param name="Enabled">Whether there are Reward Passes.</param>
/// <param name="PointsFrom">Technical name of the currency that becomes points of a pass.</param>
/// <param name="Items">The items the passes need that nothing else defines.</param>
/// <param name="Passes">The passes.</param>
internal sealed record RewardPassesDocument(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("pointsFrom")] string PointsFrom,
    [property: JsonPropertyName("items")] IReadOnlyList<ItemDescription> Items,
    [property: JsonPropertyName("passes")] IReadOnlyList<RewardPass> Passes);
