using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Store;

namespace Ares.Common.Testing;

/// <summary>Small stores.</summary>
public static class TestStore
{
    /// <summary>The only section of the store, which has a title.</summary>
    public const long Section = 1;

    /// <summary>Replaces the store of a content folder with one that sells these products, each in an entry with the product's id.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="currency">Technical name of what they cost.</param>
    /// <param name="products">Its new products.</param>
    public static void Write(string directory, string currency, params IReadOnlyList<StoreProduct> products) =>
        Write(directory, currency, products, [.. products.Select((product, index) => new StorePlace(product.ProductId, product.ProductId, index))]);

    /// <summary>Replaces the store of a content folder.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="currency">Technical name of what the products cost.</param>
    /// <param name="products">Its new products.</param>
    /// <param name="entries">Where they stand.</param>
    public static void Write(string directory, string currency, IReadOnlyList<StoreProduct> products, IReadOnlyList<StorePlace> entries)
    {
        File.WriteAllText(Path.Combine(directory, AresContent.StoreFile), JsonSerializer.Serialize(new
        {
            enabled = true,
            packsForCoins = true,
            currency,
            products,
            views = new[] { new StorePage(1, "Page", [new StoreShelf(Section, 1, entries)]) },
        }));
        File.WriteAllText(Path.Combine(directory, AresContent.StoreTextsFile), JsonSerializer.Serialize(new Dictionary<string, Dictionary<long, string>>
        {
            ["en"] = new() { [Section] = "Featured" },
            ["pt-BR"] = new() { [Section] = "Destaques" },
        }));
    }
}
