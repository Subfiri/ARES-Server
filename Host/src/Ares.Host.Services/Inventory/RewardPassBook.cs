using Ares.Common.Game.RewardPasses;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>The Reward Passes as the client gets them.</summary>
internal sealed class RewardPassBook
{
    private readonly RewardPassContent _content;
    private readonly EventBook _events;

    /// <summary>Builds the book.</summary>
    /// <param name="content">The passes.</param>
    /// <param name="events">The live events, which decide when their passes are open.</param>
    /// <param name="assetId">The asset id of an item by its technical name.</param>
    internal RewardPassBook(RewardPassContent content, EventBook events, Func<string, long> assetId)
    {
        _content = content;
        _events = events;
        PointsFrom = content.Passes.Count == 0 ? 0 : assetId(content.PointsFrom);
        Points = content.Passes.ToDictionary(pass => pass.BattlePassId, pass => assetId(pass.Points));
    }

    /// <summary>The definitions, with the dates they have at <paramref name="now"/>, in Unix seconds.</summary>
    internal BattlePassTable Table(long now) => new([.. Dated(now).Select(Description)]);

    /// <summary>Asset id of the currency that becomes points of a pass.</summary>
    internal long PointsFrom { get; }

    /// <summary>Asset id of the currency of each pass's points, by pass.</summary>
    internal IReadOnlyDictionary<long, long> Points { get; }

    /// <summary>The passes players can go on with at <paramref name="now"/>, in Unix seconds.</summary>
    internal IEnumerable<RewardPass> Open(long now) => Dated(now).Where(pass => pass.IsOpen(now));

    /// <summary>What everybody can still get of <paramref name="pass"/>, by level.</summary>
    internal static IEnumerable<RewardPassEntry> Left(RewardPass pass, PlayerRewardPasses? own) =>
        pass.Entries.Where(entry => !entry.Premium && own?.Claimed.Contains(entry.EntryId) != true);

    /// <summary>The premium rewards that wait for the player, by level: those of the levels they reached, if they bought <paramref name="pass"/>.</summary>
    internal static IEnumerable<RewardPassEntry> PremiumLeft(RewardPass pass, PlayerInventory inventory)
    {
        if (!Bought(pass, inventory))
        {
            return [];
        }

        int next = Left(pass, inventory.RewardPasses).Select(entry => entry.Level).DefaultIfEmpty(int.MaxValue).First();
        return pass.Entries.Where(entry => entry.Premium && entry.Level < next && inventory.RewardPasses?.Claimed.Contains(entry.EntryId) != true);
    }

    /// <summary>The pass the player's points go into: the chosen one while it is open and has something left, then the next; null when there is none.</summary>
    internal RewardPass? Active(PlayerRewardPasses? own, long now)
    {
        RewardPass[] open = [.. Open(now).Where(pass => Left(pass, own).Any())];
        return open.FirstOrDefault(pass => pass.BattlePassId == own?.Active) ?? open.FirstOrDefault();
    }

    /// <summary>The player's place in every open pass.</summary>
    internal IReadOnlyList<BattlePassState> States(PlayerInventory inventory, long now) =>
    [
        .. Open(now).Select(pass => new BattlePassState(pass.BattlePassId, pass.BattlePassId == inventory.RewardPasses?.Active,
            [.. pass.Entries.Select(entry => entry.EntryId).Where(entry => inventory.RewardPasses?.Claimed.Contains(entry) == true)],
            [.. pass.Pages.Select(page => page.PageId)], IsOwned: false,
            Bought(pass, inventory) ? BattlePassTiers.Premium : BattlePassTiers.Free)),
    ];

    /// <summary>Whether an item is the premium of a pass players can't go on with at <paramref name="now"/>, in Unix seconds.</summary>
    internal bool IsClosedPremium(long item, long now) => _content.Passes.Any(pass => pass.PremiumItem == item) && Open(now).All(pass => pass.PremiumItem != item);

    private static bool Bought(RewardPass pass, PlayerInventory inventory) => pass.PremiumItem is { } premium && inventory.Unlocks.Contains(premium);

    /// <summary>What an entry gives, each part of an item as an item of its own that the other names in its slots.</summary>
    internal static QuestRewardPackage Package(RewardPassEntry entry) => RewardPackages.Of(entry.Rewards, entry.Shown);

    private IEnumerable<RewardPass> Dated(long now) => _content.Enabled ? _content.Passes.Select(pass => _events.Dated(pass, now)) : [];

    private BattlePassDescription Description(RewardPass pass)
    {
        long points = Points[pass.BattlePassId];
        return new BattlePassDescription(pass.AssetId, pass.BattlePassId, new OfferCostPackage([new OfferCostItem(points, 0, 0)]), pass.EndAt, BattlePassDescription.Auto,
            [.. pass.Pages.Select(page => new BattlePassPage([.. page.Entries.Select(Entry)], page.PageId, new OfferCostPackage([new OfferCostItem(points, 0, 0)])))],
            points, PointsFrom, pass.StartAt,
            [
                new BattlePassTier(pass.EndAt, pass.FreeItem, pass.StartAt, BattlePassTiers.Free),
                .. pass.PremiumItem is { } premium ? [new BattlePassTier(pass.EndAt, premium, pass.StartAt, BattlePassTiers.Premium)] : Array.Empty<BattlePassTier>(),
            ]);

        BattlePassEntry Entry(RewardPassEntry entry) => new(new OfferCostPackage([new OfferCostItem(points, entry.Cost, OwnedItem.FullDurability)]), entry.EntryId, entry.Level,
            Package(entry), entry.Style, entry.Premium ? BattlePassTiers.Premium : BattlePassTiers.Free);
    }
}
