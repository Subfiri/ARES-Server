using System.Net;
using System.Text.Json;
using Ares.Common.Control;
using Ares.Common.Game.Inventory;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class RaidResultTests : IAsyncLifetime
{
    private readonly HostHarness _host = new();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task A_finished_raid_seen_on_the_inventory_read_is_saved_and_confirmed_to_Raid()
    {
        (string bearer, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();
        RaidResult result = ExtractedResult(store, ticket, TestDatabase.UserId);
        _host.Raid.Results = [result];

        JsonElement items = await HostHarness.Json(await _host.Get("/v1/pioneer/inventory", bearer));

        Assert.Null(store.ReservedTicketId);
        Assert.Equal((1, 1), (store.Inventory.RaidsPlayed, store.Inventory.RaidsExtracted));
        Assert.Equal(store.Snapshot.Items.Count, items.GetProperty("items").GetArrayLength());
        Assert.Equal(result.Items[1].Item.InstanceId, Assert.Single(store.Inventory.Loadout.Backpack.Items).InstanceId);
        AllocationSettleRequest settled = _host.Raid.Settled[0];
        Assert.Equal((ticket, _host.Raid.MatchId), (settled.TicketId, settled.MatchId));
        Assert.Equal([TestDatabase.UserId], settled.UserIds);
    }

    [Fact]
    public async Task A_player_a_server_error_dropped_keeps_what_they_still_held_and_can_start_the_next_raid()
    {
        (string bearer, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();
        OwnedItem augment = store.Inventory.Loadout.Augment!;
        Assert.NotEmpty(store.Inventory.Loadout.Backpack.Items);
        long experience = store.Inventory.Experience;
        RaidResult extracted = ExtractedResult(store, ticket, TestDatabase.UserId);
        _host.Raid.Results = [extracted with { Outcome = RaidOutcomes.Returned, Items = [extracted.Items[0]], Experience = 120, Seconds = 60 }];

        Assert.Equal(HttpStatusCode.OK, (await _host.Get("/v1/pioneer/inventory", bearer)).StatusCode);

        Assert.Null(store.ReservedTicketId);
        Assert.Equal(augment, store.Inventory.Loadout.Augment);
        Assert.Empty(store.Inventory.Loadout.Backpack.Items);
        Assert.Equal(experience + 120, store.Inventory.Experience);
        Assert.Equal((1, 0), (store.Inventory.RaidsPlayed, store.Inventory.KnownRaidsExtracted));
        Assert.Equal([TestDatabase.UserId], _host.Raid.Settled[0].UserIds);
        string line = Assert.Single(_host.Log.Split('\n'), entry => entry.Contains("returned_loadout_after_server_error", StringComparison.Ordinal));
        Assert.Equal(TestDatabase.UserId, JsonDocument.Parse(line).RootElement.GetProperty("player").GetInt64());
        _host.Raid.Results = null;
        Assert.NotEqual(ticket, await _host.StartMatch(bearer));
    }

    [Fact]
    public async Task A_returned_loadout_that_holds_too_much_is_lost_confirmed_to_Raid_and_named_in_the_log()
    {
        (string bearer, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();
        // Two rubber ducks, of which the player brought one.
        _host.Raid.Results = [ExtractedResult(store, ticket, TestDatabase.UserId) with { Outcome = RaidOutcomes.Returned }];

        Assert.Equal(HttpStatusCode.OK, (await _host.Get("/v1/pioneer/inventory", bearer)).StatusCode);

        Assert.Null(store.ReservedTicketId);
        Assert.Null(store.Inventory.Loadout.Augment);
        Assert.Empty(store.Inventory.Loadout.Backpack.Items);
        Assert.Equal([TestDatabase.UserId], _host.Raid.Settled[0].UserIds);
        Assert.Contains("returned_loadout_held_too_much_settled_as_lost", _host.Log, StringComparison.Ordinal);
        Assert.DoesNotContain("returned_loadout_after_server_error", _host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Scrappys_find_of_a_finished_raid_is_in_the_first_transactions_read_after_it()
    {
        (string bearer, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();
        _host.Raid.Results = [ExtractedResult(store, ticket, TestDatabase.UserId) with { Seconds = 60 }];

        JsonElement listed = await HostHarness.Json(await _host.Get(ProgressionPaths.TimedOfferTransactions, bearer));

        Assert.Equal(Assert.Single(store.Inventory.Scrappy!.Finds).OfferId,
            Assert.Single(listed.EnumerateObject().Single().Value.EnumerateArray()).GetProperty("offerId").GetInt64());
    }

    [Fact]
    public async Task A_confirmation_Raid_did_not_receive_is_repeated_without_saving_twice_and_the_next_raid_can_start()
    {
        (string bearer, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();
        _host.Raid.Results = [ExtractedResult(store, ticket, TestDatabase.UserId)];
        _host.Raid.SettleFailures = 1;

        Assert.Equal(HttpStatusCode.OK, (await _host.Get("/v1/pioneer/inventory", bearer)).StatusCode);
        Assert.Null(store.ReservedTicketId);
        long revision = store.Inventory.Revision;

        await Waiting.Until(() => _host.Raid.Settled.Count > 0);

        Assert.Equal(revision, store.Inventory.Revision);
        Assert.Equal(ticket, _host.Raid.Settled[0].TicketId);
        Assert.NotEqual(ticket, await _host.StartMatch(bearer));
    }

    [Fact]
    public async Task An_invalid_raid_result_is_not_confirmed_and_keeps_the_reservation()
    {
        (string bearer, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();
        RaidResult result = ExtractedResult(store, ticket, TestDatabase.UserId);
        _host.Raid.Results = [result with { Revision = result.Revision - 1 }];
        string saved = _host.Database.InventoryJson;

        Assert.Equal(HttpStatusCode.OK, (await _host.Get("/v1/pioneer/inventory", bearer)).StatusCode);

        Assert.Equal(ticket, store.ReservedTicketId);
        Assert.Equal(saved, _host.Database.InventoryJson);
        Assert.Empty(_host.Raid.Settled);
    }

    [Fact]
    public async Task A_result_for_another_player_is_ignored()
    {
        (string bearer, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();
        _host.Raid.Results = [ExtractedResult(store, ticket, TestDatabase.UserId + 1)];
        string saved = _host.Database.InventoryJson;

        Assert.Equal(HttpStatusCode.OK, (await _host.Get("/v1/pioneer/inventory", bearer)).StatusCode);

        Assert.Equal(ticket, store.ReservedTicketId);
        Assert.Equal(saved, _host.Database.InventoryJson);
        Assert.Empty(_host.Raid.Settled);
    }

    [Fact]
    public async Task The_inventory_read_serves_the_saved_inventory_while_Raid_is_unreachable()
    {
        (string bearer, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();
        _host.Raid.StatusUnavailable = true;

        JsonElement items = await HostHarness.Json(await _host.Get("/v1/pioneer/inventory", bearer));

        Assert.Equal(ticket, store.ReservedTicketId);
        Assert.Equal(store.Snapshot.Items.Count, items.GetProperty("items").GetArrayLength());
    }

    private static RaidResult ExtractedResult(InventoryStore store, string ticket, long userId)
    {
        OwnedItem augment = store.Inventory.Loadout.Augment!;
        CarriedItem carriedAugment = new(CarriedPlaces.Augment, 0,
            new InventoryItem(augment.InstanceId, TestCatalog.Definitions.AssetIds[augment.Type], augment.Quantity, [], augment.Durability, augment.MaxDurability, "", augment.ETag, augment.UpdatedAt));
        CarriedItem looted = new(CarriedPlaces.Backpack, 0,
            new InventoryItem("looted-duck", TestCatalog.Asset(ItemTechnicalNames.RubberDuck), 2, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", "", 0));
        return new RaidResult(ticket, userId, store.Snapshot.Revision, RaidOutcomes.Extracted, [carriedAugment, looted]);
    }
}
