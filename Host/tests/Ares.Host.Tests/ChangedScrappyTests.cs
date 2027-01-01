using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using static Ares.Host.Tests.WorkshopScenarios;

namespace Ares.Host.Tests;

/// <summary>Real-data tier: Scrappy while the content lacks some of the shipped levels, finds and foods, and once it has them again.</summary>
public sealed class ChangedScrappyTests : IDisposable
{
    private readonly TestDatabase _database = new();

    private static ScrappyContent Shipped => TestCatalog.Content.Scrappy;

    public void Dispose() => _database.Dispose();

    [RealDataFact]
    public void A_level_a_find_and_a_food_come_back_as_they_were()
    {
        long[] foods = [.. Shipped.Offers.Where(offer => Shipped.IsFood(offer.OfferId)).Select(offer => offer.OfferId)];
        PlayerScrappy before = new(Level(5), [new ScrappyFind(Find(4), 2, 10), new ScrappyFind(Find(5), 3, 20), new ScrappyFind(Find(3), 1, 30)],
            [Food(foods[0], 11), Food(foods[1], 12), Food(foods[0], 13)]);
        InventoryStore store = Open();
        store.Import(store.Inventory with { Scrappy = before }, store.Inventory.Revision);
        _ = Open();
        InventoryCatalog without = Catalog([1, 2, 3, 4], foods[0]);

        for (int time = 0; time < 2; time++)
        {
            store = Open(without);
            PlayerScrappy meanwhile = store.Inventory.Scrappy!;
            Assert.Equal(Level(4), meanwhile.Level);
            Assert.Equal([before.Finds[0], before.Finds[2]], meanwhile.Finds);
            Assert.Equal([before.Food[1]], meanwhile.Food);
            Assert.Equal(3, store.TimedOfferTransactions(DateTimeOffset.UnixEpoch).TimedOfferTransactions.Count);
            store.AddItem(ItemTechnicalNames.RubberDuck, DateTimeOffset.UnixEpoch);
        }

        store = Open();
        for (int time = 0; time < 2; time++)
        {
            PlayerScrappy back = store.Inventory.Scrappy!;
            Assert.Equal(before.Level, back.Level);
            Assert.Equal(before.Finds, back.Finds);
            Assert.Equal(before.Food, back.Food);
            Assert.Null(store.Inventory.SetAside);
            store = Open();
        }
    }

    [RealDataFact]
    public void He_is_at_the_highest_level_there_is_below_his_own()
    {
        SetLevel(3);

        Assert.Equal(2, LevelWith(1, 2, 4, 5));
        Assert.Equal(1, LevelWith(1, 5));
        Assert.Equal(2, LevelWith(1, 2, 5));
        Assert.Equal(4, LevelWith(4, 5));
        Assert.Equal(3, LevelWith(1, 2, 3, 4, 5));
        Assert.Null(Open().Inventory.SetAside);
    }

    [RealDataFact]
    public void What_he_finds_meanwhile_stays_when_the_rest_comes_back()
    {
        InventoryStore store = Open();
        store.Import(store.Inventory with { Scrappy = new PlayerScrappy(Level(2), [new ScrappyFind(Find(2), 2, 50)], []) }, store.Inventory.Revision);
        _ = Open();

        store = Open(Catalog([1, 3, 4, 5]));
        string ticket = Guid.NewGuid().ToString("D");
        long revision = store.Reserve(ticket).Revision;
        store = Open(Catalog([1, 3, 4, 5]));
        Assert.Equal(RaidSettlement.Saved,
            store.Settle(new RaidResult(ticket, TestDatabase.UserId, revision, RaidOutcomes.Lost, []) { Seconds = 60 }, DateTimeOffset.FromUnixTimeSeconds(60)));
        ScrappyFind found = Assert.Single(store.Inventory.Scrappy!.Finds);
        Assert.Equal(Level(1), Shipped.Offer(found.OfferId).OwnerGameAssetId);

        Assert.Equal([new ScrappyFind(Find(2), 2, 50), found], Open().Inventory.Scrappy!.Finds);
    }

    [RealDataFact]
    public void An_upgrade_bought_meanwhile_stays()
    {
        SetLevel(3);
        InventoryStore store = Open(Catalog([1, 2, 4, 5]));
        Prepare(store, Cost(Assert.Single(store.Catalog.Upgrades(Level(2)))), store.Inventory.Workshop!, []);
        string scrappy = Assert.Single(store.Snapshot.Items, item => item.GameAssetId == Level(2)).InstanceId;

        Assert.Equal(200, store.Commit(new InventoryOperationsRequest([new UpgradeItem(scrappy, null, 0)], ""), DateTimeOffset.UnixEpoch).StatusCode);

        Assert.Equal(Level(4), store.Inventory.Scrappy!.Level);
        Assert.Equal(2, LevelWith(1, 2, 5));
        Assert.Equal(3, LevelWith(1, 2, 3, 5));
        Assert.Equal(4, LevelWith(1, 2, 3, 4, 5));
        Assert.Null(Open().Inventory.SetAside);
    }

    [RealDataFact]
    public void A_level_an_operator_sets_meanwhile_stays()
    {
        SetLevel(5);
        InventoryStore store = Open(Catalog([1, 2, 3, 4]));

        store.AddItem(Name(2), DateTimeOffset.UnixEpoch);

        Assert.Equal(2, LevelWith(1, 2, 3, 4, 5));
        Assert.Null(Open().Inventory.SetAside);
    }

    // A level's item, the first being 1, as the player sees it.
    private static long Level(int number) => Shipped.Levels[number - 1];

    private static string Name(int level) => TestCatalog.Data.Items.All.Single(item => item.AssetId == Level(level)).TechnicalName;

    private static long Find(int level) => Shipped.Offers.First(offer => offer.OwnerGameAssetId == Level(level) && Shipped.IsFind(offer.OfferId)).OfferId;

    private static ScrappyFood Food(long offer, long fedAt) => new(Guid.NewGuid().ToString("D"), offer, fedAt, Eaten: fedAt == 11);

    // The level of the player once Host was restarted with these of the shipped levels, and their inventory changed.
    private int LevelWith(params int[] levels)
    {
        InventoryStore store = Open(Catalog(levels));
        store.AddItem(ItemTechnicalNames.RubberDuck, DateTimeOffset.UnixEpoch);
        long level = store.Inventory.Scrappy!.Level;
        return Enumerable.Range(1, Shipped.Levels.Count).Single(number => Level(number) == level);
    }

    private void SetLevel(int level) => Open().AddItem(Name(level), DateTimeOffset.UnixEpoch);

    private InventoryStore Open(InventoryCatalog? catalog = null)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog ?? TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    // The shipped content with only these of Scrappy's levels, and without one of his foods.
    private InventoryCatalog Catalog(int[] levels, long withoutFood = 0)
    {
        string directory = Path.Combine(_database.Directory, "content");
        ShippedContent.CopyTo(directory);
        string path = Path.Combine(directory, AresContent.ScrappyFile);
        JsonObject file = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        JsonArray kept = [.. file["levels"]!.AsArray().Where((_, index) => levels.Contains(index + 1)).Select(level => level!.DeepClone())];
        kept[^1]!["upgradeCost"] = new JsonArray();
        file["levels"] = kept;
        file["foods"] = new JsonArray([.. file["foods"]!.AsArray().Where(food => (long)food!["offerId"]! != withoutFood).Select(food => food!.DeepClone())]);
        File.WriteAllText(path, file.ToJsonString());
        AresContent content = AresContent.Load(directory);
        return new InventoryCatalog(TestCatalog.Data, content, StashUpgradePrices.Of(content.Stash));
    }
}
