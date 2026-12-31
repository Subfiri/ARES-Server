using System.Globalization;
using Ares.Common.Game.RewardPasses;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>The Reward Passes as the client gets them.</summary>
internal sealed class RewardPassBook
{
    private readonly RewardPassContent _content;

    /// <summary>Builds the book.</summary>
    /// <param name="content">The passes.</param>
    /// <param name="assetId">The asset id of an item by its technical name.</param>
    internal RewardPassBook(RewardPassContent content, Func<string, long> assetId)
    {
        _content = content;
        PointsFrom = content.Passes.Count == 0 ? 0 : assetId(content.PointsFrom);
        Points = content.Passes.ToDictionary(pass => pass.BattlePassId, pass => assetId(pass.Points));
        Table = new BattlePassTable(content.Enabled ? [.. content.Passes.Select(Description)] : []);
    }

    /// <summary>The definitions.</summary>
    internal BattlePassTable Table { get; }

    /// <summary>Asset id of the currency that becomes points of a pass.</summary>
    internal long PointsFrom { get; }

    /// <summary>Asset id of the currency of each pass's points, by pass.</summary>
    internal IReadOnlyDictionary<long, long> Points { get; }

    /// <summary>The passes players can go on with at <paramref name="now"/>, in Unix seconds.</summary>
    internal IEnumerable<RewardPass> Open(long now) => _content.Enabled ? _content.Passes.Where(pass => pass.IsOpen(now)) : [];

    /// <summary>What everybody can still get of <paramref name="pass"/>, by level. Nothing sells the rest yet.</summary>
    internal static IEnumerable<RewardPassEntry> Left(RewardPass pass, PlayerRewardPasses? own) =>
        pass.Entries.Where(entry => !entry.Premium && own?.Claimed.Contains(entry.EntryId) != true);

    /// <summary>The pass the player's points go into: the chosen one while it is open and has something left, then the next; null when there is none.</summary>
    internal RewardPass? Active(PlayerRewardPasses? own, long now)
    {
        RewardPass[] open = [.. Open(now).Where(pass => Left(pass, own).Any())];
        return open.FirstOrDefault(pass => pass.BattlePassId == own?.Active) ?? open.FirstOrDefault();
    }

    /// <summary>The player's place in every open pass.</summary>
    internal IReadOnlyList<BattlePassState> States(PlayerRewardPasses? own, long now) =>
    [
        .. Open(now).Select(pass => new BattlePassState(pass.BattlePassId, pass.BattlePassId == own?.Active,
            [.. pass.Entries.Select(entry => entry.EntryId).Where(entry => own?.Claimed.Contains(entry) == true)],
            [.. pass.Pages.Select(page => page.PageId)], IsOwned: false, BattlePassTiers.Free)),
    ];

    /// <summary>What an entry gives, each part of an item as an item of its own that the other names in its slots.</summary>
    internal static QuestRewardPackage Package(RewardPassEntry entry)
    {
        int parts = 0;
        return new QuestRewardPackage(Rows(entry.Rewards)) { DisplayItems = entry.Shown is { } shown ? Rows(shown) : null };

        IReadOnlyList<OfferRewardedItem> Rows(IReadOnlyList<RewardPassItem> items) => [.. items.SelectMany(item => Row(item, ""))];

        IEnumerable<OfferRewardedItem> Row(RewardPassItem item, string alias)
        {
            (RewardPassItem Part, string Alias)[] inside =
                [.. (item.Parts ?? []).Select(part => (part, string.Create(CultureInfo.InvariantCulture, $"part-{++parts}")))];
            return
            [
                new OfferRewardedItem(item.Item, item.Amount, OwnedItem.FullDurability, [.. inside.Select(part => part.Alias)], alias, 0, item.Hidden),
                .. inside.SelectMany(part => Row(part.Part, part.Alias)),
            ];
        }
    }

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
