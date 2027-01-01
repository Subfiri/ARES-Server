using System.Text.Json;
using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

/// <summary>Feeding Scrappy, from the payment to what the food brought, with content of one find and one food.</summary>
public sealed class ScrappyFeedingTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly InventoryStore _store;

    public ScrappyFeedingTests()
    {
        _store = new InventoryStore(_database.Store, TestDatabase.UserId, SyntheticHost.Catalog(_database.Directory));
        _store.InitializeLayout(DateTimeOffset.UnixEpoch);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Food_is_paid_once_waits_for_a_raid_and_joins_the_stack_when_collected()
    {
        _store.AddItem(ItemTechnicalNames.Wires, DateTimeOffset.UnixEpoch, 2);
        _store.AddItem(ItemTechnicalNames.MetalParts, DateTimeOffset.UnixEpoch);
        InventoryOperationsRequest feed = new([new AcceptOffer(SyntheticHost.ScrappyFoodId, 1, null, [])], "feed");

        ServiceReply first = _store.Commit(feed, DateTimeOffset.UnixEpoch);
        ServiceReply repeated = _store.Commit(feed, DateTimeOffset.UnixEpoch);

        ChangedOfferTransaction fed = Assert.Single(Assert.IsType<InventoryOperationsResponse>(first.Body).Changeset.Offers.TransactionsCreated);
        Assert.Equal((SyntheticHost.ScrappyFoodId, 0L), (fed.OfferId, fed.Amount));
        Assert.Equal(200, repeated.StatusCode);
        Assert.Equal(1, Quantity(ItemTechnicalNames.Wires));

        ExtractAfterAMinute();
        long ducks = Quantity(ItemTechnicalNames.RubberDuck);
        ItemChanges collected = Assert.IsType<ClaimRoundCraftingOffersResponse>(_store.CollectScrappy(DateTimeOffset.UnixEpoch).Body).Changeset.Items;

        // Five it found, two for the food, and the food's extra.
        Assert.Empty(collected.Created);
        Assert.Equal([(SyntheticHost.Asset(ItemTechnicalNames.MetalParts), 1L + 5 + 2), (SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), ducks + 1)],
            collected.Updated.Select(item => (item.GameAssetId, item.Amount)).OrderByDescending(item => item.Amount));
        Assert.Equal((1 + 5 + 2, ducks + 1), (Quantity(ItemTechnicalNames.MetalParts), Quantity(ItemTechnicalNames.RubberDuck)));
        Assert.Empty(_store.Inventory.Scrappy!.Food);
    }

    [Fact]
    public void A_batch_with_one_purchase_per_piece_feeds_them_all()
    {
        _store.AddItem(ItemTechnicalNames.Wires, DateTimeOffset.UnixEpoch, 3);

        ServiceReply reply = _store.Commit(FeedPieces(2), DateTimeOffset.UnixEpoch);

        Assert.Equal(2, Assert.IsType<InventoryOperationsResponse>(reply.Body).Changeset.Offers.TransactionsCreated.DistinctBy(fed => fed.Id).Count());
        Assert.Equal(2, _store.Inventory.Scrappy!.Food.Count(food => !food.Eaten));
        Assert.Equal(1, Quantity(ItemTechnicalNames.Wires));
    }

    [Fact]
    public void A_batch_whose_second_piece_overflows_the_queue_feeds_and_costs_nothing()
    {
        _store.AddItem(ItemTechnicalNames.Wires, DateTimeOffset.UnixEpoch, 4);
        _ = _store.Commit(FeedPieces(2), DateTimeOffset.UnixEpoch);

        ServiceReply reply = _store.Commit(FeedPieces(2), DateTimeOffset.UnixEpoch);

        Assert.Equal("scrappy_not_hungry", WorkshopScenarios.Error(reply));
        Assert.Equal(2, _store.Inventory.Scrappy!.Food.Count);
        Assert.Equal(2, Quantity(ItemTechnicalNames.Wires));
    }

    [Fact]
    public void What_the_content_no_longer_has_is_set_aside_and_logged_once()
    {
        ScrappyFind find = new(SyntheticHost.ScrappyFindId, 1, 0);
        ScrappyFood food = new(Guid.NewGuid().ToString("D"), SyntheticHost.ScrappyFoodId, 0, Eaten: false);
        PlayerScrappy first = _store.Inventory.Scrappy!;
        _database.Accounts.UpdateOne(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Set("inventory.scrappy", BsonDocument.Parse(JsonSerializer.Serialize(
            new PlayerScrappy(1, [find, find with { OfferId = 2 }], [food with { Id = Guid.NewGuid().ToString("D"), OfferId = 3 }, food]), InventoryStore.SerializationOptions))),
            cancellationToken: TestContext.Current.CancellationToken);
        using StringWriter log = new();

        InventoryStore store = new(_database.Store, TestDatabase.UserId, SyntheticHost.Catalog(_database.Directory), new JsonEventLog(log));
        store.InitializeLayout(DateTimeOffset.UnixEpoch);

        PlayerScrappy read = store.Inventory.Scrappy!;
        Assert.Equal((first.Level, find, food), (read.Level, Assert.Single(read.Finds), Assert.Single(read.Food)));
        Assert.Equal($"{{\"player_data\":\"set_aside\",\"player\":{TestDatabase.UserId},\"items\":[],\"unlocks\":[],\"stations\":[],\"offers\":[],\"scrappy\":[1,2,3]}}", log.ToString().TrimEnd());
    }

    [Fact]
    public void A_full_Scrappy_gathers_and_eats_nothing_more()
    {
        _store.AddItem(ItemTechnicalNames.Wires, DateTimeOffset.UnixEpoch);
        ExtractAfterAMinute();
        ExtractAfterAMinute();
        _ = _store.Commit(new InventoryOperationsRequest([new AcceptOffer(SyntheticHost.ScrappyFoodId, 1, null, [])], ""), DateTimeOffset.UnixEpoch);

        ExtractAfterAMinute();

        Assert.Equal(2, Assert.Single(_store.Inventory.Scrappy!.Finds).Rounds);
        Assert.False(Assert.Single(_store.Inventory.Scrappy.Food).Eaten);
    }

    // The game's feed screen buys every piece on its own, all in one batch.
    private InventoryOperationsRequest FeedPieces(int pieces)
    {
        string wires = _store.Inventory.Stash.Items.Single(item => item.Type == ItemTechnicalNames.Wires).InstanceId;
        return new InventoryOperationsRequest([.. Enumerable.Repeat(new AcceptOffer(SyntheticHost.ScrappyFoodId, 1, [new ItemAmountToConsume(wires, 1)], []), pieces)], "");
    }

    private long Quantity(string type) => _store.Inventory.Stash.Items.Single(item => item.Type == type).Quantity;

    private void ExtractAfterAMinute()
    {
        string ticket = Guid.NewGuid().ToString("D");
        long revision = _store.Reserve(ticket).Revision;
        _store.Settle(new RaidResult(ticket, TestDatabase.UserId, revision, RaidOutcomes.Extracted, []) { Seconds = 60 }, DateTimeOffset.UnixEpoch);
    }
}
