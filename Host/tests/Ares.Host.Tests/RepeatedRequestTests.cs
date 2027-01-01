using System.Net;
using System.Text.Json;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>A request the game sends again, with the same id, because its answer got lost.</summary>
public sealed class RepeatedRequestTests : IAsyncLifetime
{
    private static readonly DateTimeOffset s_now = DateTimeOffset.UnixEpoch;

    private readonly HostHarness _host = HostHarness.Synthetic();

    public async ValueTask InitializeAsync()
    {
        await _host.InitializeAsync();
        Inventory.AddItem(ItemTechnicalNames.Coins, s_now, 100);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private InventoryStore Inventory => _host.HostInventory();

    [Fact]
    public async Task A_trade_sent_again_is_paid_once_and_answered_the_same()
    {
        JsonElement first = await Trade("a");
        JsonElement second = await Trade("a");

        Assert.Equal(90, Coins(Inventory));
        Assert.Equal(1, first.GetProperty("changeset").GetProperty("items").GetProperty("created").GetArrayLength());
        Assert.Equal(first.GetRawText(), second.GetRawText());
        Assert.Contains("""{"repeated_request":"a",""", _host.Log, StringComparison.Ordinal);
        Assert.Contains("\"request_id\":\"a\"", _host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_trades_on_purpose_are_both_paid()
    {
        await Trade("a");
        await Trade("b");

        // Without an id there is no telling.
        await Trade(null);
        await Trade(null);

        Assert.Equal(60, Coins(Inventory));
    }

    [Fact]
    public async Task A_trade_sent_twice_at_once_is_paid_once()
    {
        JsonElement[] replies = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Trade("a")));

        Assert.Equal(90, Coins(Inventory));
        Assert.Single(replies.Select(reply => reply.GetRawText()).Distinct());
    }

    [Fact]
    public async Task A_trade_sent_again_after_the_Host_restarted_is_paid_once()
    {
        JsonElement first = await Trade("a");
        await _host.RestartAsync();

        Assert.Equal(first.GetRawText(), (await Trade("a")).GetRawText());
        Assert.Equal(90, Coins(Inventory));
    }

    [Fact]
    public async Task Another_players_request_with_the_same_id_is_their_own()
    {
        (Account other, string bearer) = await _host.CreateAccount("other");
        InventoryStore theirs = _host.Players.Find(other.UserId)!.Inventory;
        theirs.AddItem(ItemTechnicalNames.Coins, s_now, 100);

        await Trade("a");
        await Trade("a", bearer: bearer);

        Assert.Equal((90, 90), (Coins(Inventory), Coins(theirs)));
    }

    [Fact]
    public async Task An_id_that_comes_back_with_another_request_is_refused()
    {
        await Trade("a");

        JsonElement reply = await Trade("a", times: 2, expected: HttpStatusCode.Conflict);

        Assert.Equal("inventory_request_id_conflict", reply.GetProperty("error").GetString());
        Assert.Equal(90, Coins(Inventory));
    }

    [Fact]
    public async Task A_refused_trade_can_be_tried_again_with_its_id()
    {
        await Trade("a", times: 11, expected: HttpStatusCode.BadRequest);
        Inventory.AddItem(ItemTechnicalNames.Coins, s_now, 10);

        await Trade("a", times: 11);

        Assert.Equal(0, Coins(Inventory));
    }

    [Fact]
    public async Task A_station_built_again_is_answered_the_same()
    {
        string slot = Inventory.Snapshot.Items.Single(item => item.GameAssetId == _host.Catalog.Workshop.RoomAssetId).Slots[1];
        object build = new { offerId = SyntheticHost.StationOfferId, itemsToConsume = Array.Empty<object>(), slotInstanceId = slot };
        JsonElement built = await Post(ProgressionPaths.AcceptBuildOffer, build, "a");

        Assert.NotEqual("", built.GetProperty("builtItem").GetString());
        Assert.Equal(built.GetRawText(), (await Post(ProgressionPaths.AcceptBuildOffer, build, "a")).GetRawText());
    }

    [Fact]
    public async Task A_reply_survives_another_change_made_before_the_request_comes_again()
    {
        JsonElement first = await Trade("a");
        await Trade("b");

        Assert.Equal(first.GetRawText(), (await Trade("a")).GetRawText());
        Assert.Equal(80, Coins(Inventory));
    }

    [Fact]
    public void A_request_sent_again_a_day_later_is_carried_out_once()
    {
        InventoryStore store = Inventory;
        RequestKey key = Key("a");

        ServiceReply first = store.Once(key, () => Buy(store, s_now));
        ServiceReply again = store.Once(key, () => Buy(store, s_now.AddDays(1)));

        Assert.Equal((200, 200, 90), (first.StatusCode, again.StatusCode, Coins(store)));
    }

    [Fact]
    public void A_request_that_fails_half_way_changes_nothing()
    {
        InventoryStore store = Inventory;
        long revision = store.Inventory.Revision;

        Assert.Throws<InvalidOperationException>(() => store.Once(Key("a"), () =>
        {
            _ = Buy(store, s_now);
            throw new InvalidOperationException();
        }));
        ServiceReply refused = store.Once(Key("b"), () =>
        {
            _ = Buy(store, s_now);
            return ServiceReply.Error(400, "no");
        });

        Assert.Equal(400, refused.StatusCode);
        Assert.Equal((revision, 100), (store.Inventory.Revision, Coins(store)));
        Assert.Equal(200, store.Once(Key("a"), () => Buy(store, s_now)).StatusCode);
        Assert.Equal(90, Coins(store));
    }

    [Fact]
    public void A_change_and_its_receipt_are_saved_together()
    {
        InventoryStore store = Inventory;
        InventoryStore database = new(_host.Database.Store, TestDatabase.UserId, _host.Catalog);

        _ = store.Once(Key("a"), () =>
        {
            ServiceReply reply = Buy(store, s_now);
            Assert.Equal(100, Coins(database));
            return reply;
        });

        Assert.Equal(90, Coins(database));
        Assert.Equal("a", Assert.Single(database.Inventory.OperationReceipts).RequestId);
    }

    [Fact]
    public void Old_replies_make_room_but_their_requests_are_still_not_carried_out_again()
    {
        InventoryStore store = Inventory;
        string big = new('x', 120_000);
        for (int request = 0; request < 40; request++)
        {
            Assert.Equal(200, store.Once(Key($"r{request}"), () =>
            {
                store.AddItem(ItemTechnicalNames.Coins, s_now);
                return ServiceReply.Ok(new ErrorResponse(big));
            }).StatusCode);
        }

        Assert.Equal(32, store.Inventory.OperationReceipts.Count);
        ServiceReply old = store.Once(Key("r36"), () => throw new InvalidOperationException());
        Assert.Equal((409, "request_already_carried_out"), (old.StatusCode, Assert.IsType<ErrorResponse>(old.Body).Error));
        Assert.Equal(200, store.Once(Key("r37"), () => throw new InvalidOperationException()).StatusCode);
        Assert.Equal(200, store.Once(Key("r39"), () => throw new InvalidOperationException()).StatusCode);
    }

    private static RequestKey Key(string id) => new(id, new string('0', 64));

    private static ServiceReply Buy(InventoryStore store, DateTimeOffset now) =>
        store.Commit(store.OfferOperations(new AcceptOfferRequest(SyntheticHost.OfferId, [], 1)), now);

    private static long Coins(InventoryStore store) => store.Inventory.Wallet.Sum(item => item.Quantity);

    private Task<JsonElement> Trade(string? id, int times = 1, string? bearer = null, HttpStatusCode expected = HttpStatusCode.OK) =>
        Post(ProgressionPaths.AcceptOffer, new { offerId = SyntheticHost.OfferId, itemsToConsume = Array.Empty<object>(), amount = times }, id, bearer, expected);

    private async Task<JsonElement> Post(string path, object body, string? id, string? bearer = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using HttpResponseMessage response = await _host.Post(path, body, bearer, id);
        Assert.Equal(expected, response.StatusCode);
        return await HostHarness.Json(response);
    }
}
