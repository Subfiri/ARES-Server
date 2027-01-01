using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>Response of <c>POST /v1/pioneer/game-data/store/v2</c>: what the store sells, and where that stands.</summary>
public sealed record StoreResponse(
    [property: JsonPropertyName("products")] StoreProductTable Products,
    [property: JsonPropertyName("store-views")] StoreViewTable Views);

public sealed record StoreProductTable([property: JsonPropertyName("products")] IReadOnlyList<StoreProductDescription> Products);

/// <summary>
/// Something the store sells for what a player owns. The official store has products for real money too, with the discriminator
/// <c>steamProduct</c> and other members.
/// </summary>
/// <param name="ProductId">Its id.</param>
/// <param name="ChildProductIds">The products a bundle is made of. The client takes what the player owns of them off its price.</param>
/// <param name="Cost">What it costs.</param>
/// <param name="GameAssetId">The asset with its name and picture; 0 for those of its reward.</param>
/// <param name="Reward">What it gives.</param>
/// <param name="Discriminator">Its kind.</param>
public sealed record StoreProductDescription(
    [property: JsonPropertyName("productId")] long ProductId,
    [property: JsonPropertyName("childProductIds")] IReadOnlyList<long> ChildProductIds,
    [property: JsonPropertyName("cost")] OfferCostPackage Cost,
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("reward")] QuestRewardPackage Reward,
    [property: JsonPropertyName("discriminator")] string Discriminator = StoreProductDescription.EmbarkProduct)
{
    /// <summary>The <see cref="Discriminator"/> of a product for what a player owns.</summary>
    public const string EmbarkProduct = "embarkProduct";
}

public sealed record StoreViewTable([property: JsonPropertyName("views")] IReadOnlyList<StoreView> Views);

/// <summary>A page of the store.</summary>
public sealed record StoreView(
    [property: JsonPropertyName("viewId")] long ViewId,
    [property: JsonPropertyName("sections")] IReadOnlyList<StoreSection> Sections);

/// <summary>A section of a page.</summary>
/// <param name="SectionId">Its id.</param>
/// <param name="SectionTypeId">Asset id of how it looks.</param>
/// <param name="SortIndex">Its place on the page.</param>
/// <param name="Title">The key of its title in the client's texts (<c>Store</c>); empty for none.</param>
/// <param name="Layout">The tiles of a row.</param>
/// <param name="Entries">What stands in it.</param>
public sealed record StoreSection(
    [property: JsonPropertyName("sectionId")] long SectionId,
    [property: JsonPropertyName("sectionTypeId")] long SectionTypeId,
    [property: JsonPropertyName("sortIndex")] int SortIndex,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("layout")] StoreLayout Layout,
    [property: JsonPropertyName("entries")] IReadOnlyList<StoreEntry> Entries);

public sealed record StoreLayout([property: JsonPropertyName("tiles")] IReadOnlyList<StoreTile> Tiles);

/// <summary>Where a tile stands in a row, and how many columns and rows it fills.</summary>
public sealed record StoreTile(
    [property: JsonPropertyName("column")] int Column,
    [property: JsonPropertyName("columnSpan")] int ColumnSpan,
    [property: JsonPropertyName("row")] int Row,
    [property: JsonPropertyName("rowSpan")] int RowSpan);

/// <summary>A product in a section.</summary>
/// <param name="EntryId">Its id.</param>
/// <param name="ProductId">The product.</param>
/// <param name="SectionId">The section.</param>
/// <param name="SortIndex">Its place in the section.</param>
/// <param name="StartDate">Since when it is sold, in Unix seconds.</param>
/// <param name="EndDate">Until when it is sold, in Unix seconds.</param>
/// <param name="StoreProvider">Who takes the payment.</param>
public sealed record StoreEntry(
    [property: JsonPropertyName("entryId")] long EntryId,
    [property: JsonPropertyName("productId")] long ProductId,
    [property: JsonPropertyName("sectionId")] long SectionId,
    [property: JsonPropertyName("sortIndex")] int SortIndex,
    [property: JsonPropertyName("startDate")] long StartDate,
    [property: JsonPropertyName("endDate")] long EndDate,
    [property: JsonPropertyName("storeProvider")] string StoreProvider = StoreEntry.Embark)
{
    /// <summary>The <see cref="StoreProvider"/> of what the game's own backend sells.</summary>
    public const string Embark = "EMBARK";
}

/// <summary>Request of <c>POST /v1/pioneer/store/purchase-embark-products</c>.</summary>
/// <param name="ProductIds">The products the player buys.</param>
/// <param name="PurchaseCheck">The price the client showed.</param>
public sealed record PurchaseProductsRequest(
    [property: JsonPropertyName("productIds")] IReadOnlyList<long>? ProductIds,
    [property: JsonPropertyName("purchaseCheck")] PurchaseCheck? PurchaseCheck = null);

/// <summary>The price the client showed; its items can be missing or without a durability.</summary>
public sealed record PurchaseCheck([property: JsonPropertyName("costItems")] IReadOnlyList<ItemAssetAmount>? CostItems);
