using Ares.Common.Game.Store;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>The store as the client gets it.</summary>
/// <param name="content">What it sells.</param>
/// <param name="texts">The titles of its sections.</param>
/// <param name="assetId">The asset id of a currency by its technical name.</param>
internal sealed class StoreBook(StoreContent content, StoreTexts texts, Func<string, long> assetId)
{
    /// <summary>Asset id of what a product costs.</summary>
    internal long Currency(StoreProduct product) => assetId(content.CurrencyOf(product));

    /// <summary>What it sells and where that stands; null when there is no store.</summary>
    internal StoreResponse? Response { get; } = !content.Enabled ? null : new StoreResponse(
        new StoreProductTable(
        [
            .. content.Products.Select(product => new StoreProductDescription(product.ProductId, product.Bundle ?? [],
                new OfferCostPackage([new OfferCostItem(assetId(content.CurrencyOf(product)), product.Cost, OwnedItem.FullDurability)]), product.AssetId, RewardPackages.Of(content.Gives(product)))),
        ]),
        new StoreViewTable([.. content.Pages.Select(page => new StoreView(page.ViewId, [.. Shown(page, texts).Select((section, index) => Section(section, index, texts.Key(section.SectionId)))]))]));

    // A row of tiles with nothing in it is left out.
    private static IEnumerable<StoreShelf> Shown(StorePage page, StoreTexts texts) => page.Sections.Where(section => section.Entries.Count > 0 || texts.Key(section.SectionId).Length == 0);

    private static StoreSection Section(StoreShelf section, int index, string title) => new(section.SectionId, section.TypeId, index, title,
        new StoreLayout(title.Length == 0 ? [] : [.. section.Entries.Select((_, column) => new StoreTile(column, 1, 0, 1))]),
        [.. section.Entries.Select(entry => new StoreEntry(entry.EntryId, entry.ProductId, section.SectionId, entry.Place, entry.StartAt, entry.EndAt))]);
}
