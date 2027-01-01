using Ares.Common.Game.Content;
using Ares.Common.Game.Store;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>store.json</c> and <c>store-texts.json</c> in a content folder.</summary>
public sealed class StoreContentTests : IDisposable
{
    private static readonly StoreProduct s_product = new(100, "Hat", 500, [new RewardItem(1)]);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-store-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_store_sells_every_product_and_the_premium_pass()
    {
        StoreContent store = ShippedContent.Value.Store;

        Assert.True(store.Enabled);
        Assert.Equal((311, 0, 69), (store.Products.Count, store.Products.Count(product => product.Currency is not null), store.Products.Count(product => product.Bundle is not null)));
        Assert.All(store.Products, product => Assert.NotNull(store.OnSale(product.ProductId, 1_798_700_000)));
        Assert.All(store.Products.Where(product => product.Bundle is not null), bundle => Assert.InRange(bundle.Cost, 1, store.Parts(bundle).Sum(part => part.Cost)));
        long premium = Assert.IsType<long>(ShippedContent.Value.RewardPasses.Passes[0].PremiumItem);
        Assert.Equal(1150, Assert.Single(store.Products, product => product.Currency is null && store.Gives(product).Any(item => item.Item == premium)).Cost);
    }

    [Fact]
    public void What_the_official_store_sells_for_real_money_is_sold_for_coins_only_when_an_operator_wants_it()
    {
        ShippedContent.CopyTo(_directory);
        string file = Path.Combine(_directory, AresContent.StoreFile);
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"packsForCoins\": false", "\"packsForCoins\": true", StringComparison.Ordinal));

        StoreContent store = AresContent.Load(_directory).Store;

        Assert.False(ShippedContent.Value.Store.PacksForCoins);
        Assert.Equal((323, 12), (store.Products.Count, store.Products.Count(product => product.Currency is not null)));
        Assert.All(store.Products, product => Assert.NotNull(store.OnSale(product.ProductId, 1_798_700_000)));
    }

    [Fact]
    public void Titles_come_in_the_language_of_the_client_or_in_English()
    {
        StoreTexts texts = ShippedContent.Value.StoreTexts;

        Assert.Equal(("FEATURED", "DESTAQUES"), Title("pt-BR"));
        Assert.Equal(("FEATURED", "FEATURED"), Title("de"));
        Assert.Equal("", texts.Key(7));
        return;

        (string, string) Title(string language) => texts.Of(language).Where(text => text.Key == texts.Key(279359571)).Select(text => (text.English, text.Text)).Single();
    }

    [Fact]
    public void A_product_is_on_sale_while_one_of_its_entries_is_open()
    {
        StoreContent store = Load([s_product, s_product with { ProductId = 101 }], [new StorePlace(1, 100, 0, 10, 20), new StorePlace(2, 100, 0, 30, 40)]);

        Assert.Equal([false, true, false, true, false], new long[] { 9, 10, 20, 39, 40 }.Select(now => store.OnSale(100, now) is not null));
        Assert.Null(store.OnSale(101, 10));
        Assert.Null(store.OnSale(7, 10));
    }

    [Fact]
    public void Packs_for_coins_can_be_left_out()
    {
        _ = Load([s_product, new StoreProduct(101, "Tokens", 50000, [new RewardItem(2)], Currency: "coins")], [new StorePlace(1, 100, 0), new StorePlace(2, 101, 1)]);
        string file = Path.Combine(_directory, AresContent.StoreFile);
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"packsForCoins\":true", "\"packsForCoins\":false", StringComparison.Ordinal));

        StoreContent store = AresContent.Load(_directory).Store;

        Assert.Equal([100], store.Products.Select(product => product.ProductId));
        Assert.Equal([1], store.Pages[0].Sections[0].Entries.Select(entry => entry.EntryId));
        Assert.Null(store.OnSale(101, 1_798_700_000));
    }

    [Fact]
    public void A_contradictory_file_is_refused()
    {
        StoreProduct bundle = new(200, "Set", 800, Bundle: [100]);
        Refused("defines product 100 twice", s_product, s_product);
        Refused("cost from 0", s_product with { Cost = -1 });
        Refused("rewards", s_product with { Rewards = [] });
        Refused("amounts from 1", s_product with { Rewards = [new RewardItem(1, Parts: [new RewardItem(2, 0)])] });
        Refused("products that are there", s_product, bundle with { Bundle = [7] });
        Refused("each once", s_product, bundle with { Bundle = [100, 100] });
        Refused("cost the same currency", s_product with { Currency = "coins" }, bundle);
        Refused("no bundle itself", s_product, bundle, bundle with { ProductId = 300, Bundle = [200] });
        Assert.Contains("entry 1", Assert.Throws<AresContentException>(() => Load([s_product], [new StorePlace(1, 7, 0)])).Message, StringComparison.Ordinal);
        Assert.Contains("entry 1", Assert.Throws<AresContentException>(() => Load([s_product], [new StorePlace(1, 100, 0, 20, 20)])).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}", "must have the language en")]
    [InlineData("""{"en": {"7": "Hats"}}""", "section 7")]
    [InlineData("""{"en": {}, "de": {"1": "Vorn"}}""", "English title for section 1")]
    [InlineData("""{"en": {}, "EN": {}}""", "language EN twice")]
    [InlineData("""{"en": {}, "de": null}""", "no titles for the language de")]
    public void Contradictory_titles_are_refused(string texts, string problem)
    {
        _ = Load([s_product], []);
        File.WriteAllText(Path.Combine(_directory, AresContent.StoreTextsFile), texts);
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.StoreTextsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }

    private StoreContent Load(IReadOnlyList<StoreProduct> products, IReadOnlyList<StorePlace> entries)
    {
        ShippedContent.CopyTo(_directory);
        TestStore.Write(_directory, "tokens", products, entries);
        return AresContent.Load(_directory).Store;
    }

    private void Refused(string problem, params IReadOnlyList<StoreProduct> products)
    {
        AresContentException error = Assert.Throws<AresContentException>(() => Load(products, []));
        Assert.Contains(AresContent.StoreFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }
}
