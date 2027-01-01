using System.Text.Json.Serialization;
using Ares.Common.Game.Content;

namespace Ares.Common.Game.Store;

/// <summary>The store (<see cref="AresContent.StoreFile"/>): what players buy with Raider Tokens.</summary>
public sealed class StoreContent
{
    private readonly Dictionary<long, StoreProduct> _byId;

    internal StoreContent(StoreDocument file, Func<string, AresContentException> invalid)
    {
        (Enabled, PacksForCoins, Currency, Products, Pages) = (file.Enabled, file.PacksForCoins, file.Currency, file.Products, file.Pages);
        CheckOnce("product", Products.Select(product => product.ProductId));
        CheckOnce("view", Pages.Select(page => page.ViewId));
        CheckOnce("section", Sections.Select(section => section.SectionId));
        CheckOnce("entry", Sections.SelectMany(section => section.Entries).Select(entry => entry.EntryId));
        _byId = Products.ToDictionary(product => product.ProductId);
        foreach (StoreProduct product in Products)
        {
            if (product.Cost < 0 || product is { Rewards: null or [], Bundle: null or [] } || (product.Rewards ?? []).SelectMany(item => item.All).Any(item => item.Amount < 1))
            {
                throw invalid($"product {product.ProductId} ({product.Name}) needs a cost from 0, and rewards with amounts from 1 or a bundle");
            }

            if ((product.Bundle ?? []).Any(part => !_byId.TryGetValue(part, out StoreProduct? inside) || inside.Bundle is [_, ..] || inside.Currency != product.Currency) || product.Bundle?.Distinct().Count() != product.Bundle?.Count)
            {
                throw invalid($"product {product.ProductId} ({product.Name}) must be a bundle of products that are there and cost the same currency, each once and no bundle itself");
            }
        }

        if (Sections.SelectMany(section => section.Entries).FirstOrDefault(entry => !_byId.ContainsKey(entry.ProductId) || entry.StartAt >= entry.EndAt) is { } wrong)
        {
            throw invalid($"entry {wrong.EntryId} must show a product that is there, and end after it starts");
        }

        if (PacksForCoins)
        {
            return;
        }

        Products = [.. Products.Where(product => product.Currency is null)];
        Pages = [.. Pages.Select(page => page with { Sections = [.. page.Sections.Select(section => section with { Entries = [.. section.Entries.Where(entry => _byId[entry.ProductId].Currency is null)] })] })];

        return;

        void CheckOnce(string what, IEnumerable<long> ids)
        {
            if (ids.GroupBy(id => id).FirstOrDefault(id => id.Count() > 1) is { } twice)
            {
                throw invalid($"defines {what} {twice.Key} twice");
            }
        }
    }

    /// <summary>Whether there is a store.</summary>
    public bool Enabled { get; }

    /// <summary>Whether it sells what the official store sells for real money, for coins.</summary>
    public bool PacksForCoins { get; }

    /// <summary>Technical name of the currency of everything without one of its own.</summary>
    public string Currency { get; }

    /// <summary>Technical name of what a product costs.</summary>
    public string CurrencyOf(StoreProduct product)
    {
        ArgumentNullException.ThrowIfNull(product);
        return product.Currency ?? Currency;
    }

    /// <summary>What it sells.</summary>
    public IReadOnlyList<StoreProduct> Products { get; }

    /// <summary>Its pages.</summary>
    public IReadOnlyList<StorePage> Pages { get; }

    /// <summary>The sections of all pages.</summary>
    internal IEnumerable<StoreShelf> Sections => Pages.SelectMany(page => page.Sections);

    /// <summary>The product with an id when it is sold at <paramref name="now"/>, in Unix seconds; otherwise null.</summary>
    public StoreProduct? OnSale(long productId, long now) =>
        Enabled && Sections.SelectMany(section => section.Entries).Any(entry => entry.ProductId == productId && entry.IsOpen(now)) ? _byId[productId] : null;

    /// <summary>The products a bundle is made of; none for a single product.</summary>
    public IEnumerable<StoreProduct> Parts(StoreProduct product)
    {
        ArgumentNullException.ThrowIfNull(product);
        return (product.Bundle ?? []).Select(part => _byId[part]);
    }

    /// <summary>All a product gives, for a bundle with what its products give.</summary>
    public IReadOnlyList<RewardItem> Gives(StoreProduct product)
    {
        ArgumentNullException.ThrowIfNull(product);
        return [.. Parts(product).SelectMany(part => part.Rewards ?? []), .. product.Rewards ?? []];
    }
}

/// <summary>The store file.</summary>
/// <param name="Enabled">Whether there is a store.</param>
/// <param name="PacksForCoins">Whether it sells the products with a currency of their own.</param>
/// <param name="Currency">Technical name of the currency of everything without one of its own.</param>
/// <param name="Products">What it sells.</param>
/// <param name="Pages">Its pages.</param>
internal sealed record StoreDocument(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("packsForCoins")] bool PacksForCoins,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("products")] IReadOnlyList<StoreProduct> Products,
    [property: JsonPropertyName("views")] IReadOnlyList<StorePage> Pages);
