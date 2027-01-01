using System.Text.Json.Serialization;
using Ares.Common.Game.Content;

namespace Ares.Common.Game.Store;

/// <summary>Something the store sells.</summary>
/// <param name="ProductId">Its id.</param>
/// <param name="Name">Its English name, for operators and errors.</param>
/// <param name="Cost">What it costs.</param>
/// <param name="Rewards">What it gives; for a bundle, what it gives besides its products. Null for nothing.</param>
/// <param name="Bundle">The products it is a bundle of, which it all gives; null for a single product.</param>
/// <param name="Currency">Technical name of what it costs instead of the store's currency, for what the official store sells for real money.</param>
/// <param name="AssetId">The asset with the name and picture of a bundle; 0 for those of what it gives.</param>
public sealed record StoreProduct(
    [property: JsonPropertyName("productId")] long ProductId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("cost")] long Cost,
    [property: JsonPropertyName("rewards")] IReadOnlyList<RewardItem>? Rewards = null,
    [property: JsonPropertyName("bundle")] IReadOnlyList<long>? Bundle = null,
    [property: JsonPropertyName("currency")] string? Currency = null,
    [property: JsonPropertyName("assetId")] long AssetId = 0);

/// <summary>A page of the store.</summary>
/// <param name="ViewId">Its id, which the client knows the page by.</param>
/// <param name="Name">Its English name, for operators.</param>
/// <param name="Sections">Its sections, from the top.</param>
public sealed record StorePage(
    [property: JsonPropertyName("viewId")] long ViewId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("sections")] IReadOnlyList<StoreShelf> Sections);

/// <summary>A section of a page. One with a title (<see cref="StoreTexts"/>) is a row of tiles.</summary>
/// <param name="SectionId">Its id.</param>
/// <param name="TypeId">Asset id of how it looks.</param>
/// <param name="Entries">The products in it.</param>
public sealed record StoreShelf(
    [property: JsonPropertyName("sectionId")] long SectionId,
    [property: JsonPropertyName("typeId")] long TypeId,
    [property: JsonPropertyName("entries")] IReadOnlyList<StorePlace> Entries);

/// <summary>A product's place in a section.</summary>
/// <param name="EntryId">Its id.</param>
/// <param name="ProductId">The product.</param>
/// <param name="Place">Where it stands, from the lowest.</param>
/// <param name="StartAt">Since when it is sold there, in Unix seconds.</param>
/// <param name="EndAt">Until when it is sold there, in Unix seconds.</param>
public sealed record StorePlace(
    [property: JsonPropertyName("entryId")] long EntryId,
    [property: JsonPropertyName("productId")] long ProductId,
    [property: JsonPropertyName("place")] int Place,
    [property: JsonPropertyName("startAt")] long StartAt = StorePlace.Always,
    [property: JsonPropertyName("endAt")] long EndAt = StorePlace.Never)
{
    /// <summary>The start of what was always sold: 2025-10-01, before the game came out.</summary>
    public const long Always = 1_759_276_800;

    /// <summary>The end of what has none: 2049-12-31.</summary>
    public const long Never = 2_524_521_600;

    /// <summary>Whether the product is sold there at <paramref name="now"/>, in Unix seconds.</summary>
    public bool IsOpen(long now) => now >= StartAt && now < EndAt;
}
