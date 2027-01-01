using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>Rewards of the content files as the client gets them.</summary>
internal static class RewardPackages
{
    /// <summary>A package of items, each part of an item as an item of its own that the other names in its slots.</summary>
    /// <param name="given">What it gives.</param>
    /// <param name="shown">What the menu shows instead; null for the same.</param>
    internal static QuestRewardPackage Of(IReadOnlyList<RewardItem> given, IReadOnlyList<RewardItem>? shown = null)
    {
        int parts = 0;
        return new QuestRewardPackage(Rows(given)) { DisplayItems = shown is null ? null : Rows(shown) };

        IReadOnlyList<OfferRewardedItem> Rows(IReadOnlyList<RewardItem> items) => [.. items.SelectMany(item => Row(item, ""))];

        IEnumerable<OfferRewardedItem> Row(RewardItem item, string alias)
        {
            (RewardItem Part, string Alias)[] inside =
                [.. (item.Parts ?? []).Select(part => (part, string.Create(CultureInfo.InvariantCulture, $"part-{++parts}")))];
            return
            [
                new OfferRewardedItem(item.Item, item.Amount, OwnedItem.FullDurability, [.. inside.Select(part => part.Alias)], alias, 0, item.Hidden),
                .. inside.SelectMany(part => Row(part.Part, part.Alias)),
            ];
        }
    }
}
