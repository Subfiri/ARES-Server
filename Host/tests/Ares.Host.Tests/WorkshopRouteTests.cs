using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>The direct offer calls of the workshop screens.</summary>
public sealed class WorkshopRouteTests : IAsyncLifetime
{
    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task The_offer_call_buys_the_offer_and_a_refusal_is_logged()
    {
        Inventory.AddItem(ItemTechnicalNames.Coins, DateTimeOffset.UnixEpoch, 25);

        JsonElement reply = await Post(ProgressionPaths.AcceptOffer, new { offerId = SyntheticHost.OfferId, itemsToConsume = Array.Empty<object>(), amount = 2 }, HttpStatusCode.OK);
        await Post(ProgressionPaths.AcceptOffer, new { offerId = SyntheticHost.OfferId, itemsToConsume = Array.Empty<object>(), amount = 2 }, HttpStatusCode.BadRequest);

        Assert.Equal(1, reply.GetProperty("changeset").GetProperty("items").GetProperty("created").GetArrayLength());
        Assert.Equal(5, Assert.Single(Inventory.Inventory.Wallet).Quantity);
        Assert.Contains("\"refused_offer\"", _host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_offer_call_with_the_same_request_id_does_not_buy_twice()
    {
        Inventory.AddItem(ItemTechnicalNames.Coins, DateTimeOffset.UnixEpoch, 25);
        long before = Inventory.Inventory.Stash.Items.Sum(item => item.Quantity);

        await Post(ProgressionPaths.AcceptOffer, new { offerId = SyntheticHost.OfferId, itemsToConsume = Array.Empty<object>(), amount = 1, requestId = "offer-1" }, HttpStatusCode.OK);
        await Post(ProgressionPaths.AcceptOffer, new { offerId = SyntheticHost.OfferId, itemsToConsume = Array.Empty<object>(), amount = 1, requestId = "offer-1" }, HttpStatusCode.OK);

        Assert.Equal(15, Assert.Single(Inventory.Inventory.Wallet).Quantity);
        Assert.Equal(before + 1, Inventory.Inventory.Stash.Items.Sum(item => item.Quantity));
    }

    [Fact]
    public async Task The_offer_call_with_distinct_request_ids_buys_each_time()
    {
        Inventory.AddItem(ItemTechnicalNames.Coins, DateTimeOffset.UnixEpoch, 25);
        long before = Inventory.Inventory.Stash.Items.Sum(item => item.Quantity);

        await Post(ProgressionPaths.AcceptOffer, new { offerId = SyntheticHost.OfferId, itemsToConsume = Array.Empty<object>(), amount = 1, requestId = "offer-1" }, HttpStatusCode.OK);
        await Post(ProgressionPaths.AcceptOffer, new { offerId = SyntheticHost.OfferId, itemsToConsume = Array.Empty<object>(), amount = 1, requestId = "offer-2" }, HttpStatusCode.OK);

        Assert.Equal(5, Assert.Single(Inventory.Inventory.Wallet).Quantity);
        Assert.Equal(before + 2, Inventory.Inventory.Stash.Items.Sum(item => item.Quantity));
    }

    [Fact]
    public async Task A_refused_upgrade_call_is_logged_with_its_item_and_the_reason()
    {
        Inventory.AddItem(ItemTechnicalNames.RubberDuck, DateTimeOffset.UnixEpoch);
        long duck = SyntheticHost.Asset(ItemTechnicalNames.RubberDuck);
        string id = Inventory.Snapshot.Items.First(item => item.GameAssetId == duck).InstanceId;

        await Post(ProgressionPaths.UpgradeInventoryItem, new { instanceId = id, etag = "", itemsToConsume = Array.Empty<object>(), requestId = "", targetItemGameAssetId = 0 }, HttpStatusCode.BadRequest);

        Assert.Contains($$"""{"refused_upgrade":{{duck}},"target":0,"error":"item_not_upgradable"}""", _host.Log, StringComparison.Ordinal);
        Assert.Contains($$"""{"response":"POST {{ProgressionPaths.UpgradeInventoryItem}}","player":{{TestDatabase.UserId}},"status":400,"error":"item_not_upgradable"}""", _host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_station_call_builds_the_station_in_the_named_slot()
    {
        Inventory.AddItem(ItemTechnicalNames.Coins, DateTimeOffset.UnixEpoch, 10);
        string slot = Inventory.Snapshot.Items.Single(item => item.GameAssetId == _host.Catalog.Workshop.RoomAssetId).Slots[1];

        JsonElement reply = await Post(ProgressionPaths.AcceptBuildOffer,
            new { offerId = SyntheticHost.StationOfferId, itemsToConsume = Array.Empty<object>(), slotInstanceId = slot }, HttpStatusCode.OK);

        string built = reply.GetProperty("builtItem").GetString()!;
        Assert.Equal(SyntheticHost.OfferedStation, Inventory.Snapshot.Items.Single(item => item.InstanceId == built).GameAssetId);
        Assert.Equal([built], Inventory.Snapshot.Items.Single(item => item.InstanceId == slot).Slots);
    }

    [Fact]
    public async Task Scrappys_finds_are_listed_and_collected_and_the_menus_know_his_limits()
    {
        PlayerInventory saved = Inventory.Inventory;
        Inventory.Import(saved with { Scrappy = saved.Scrappy! with { Finds = [new ScrappyFind(SyntheticHost.ScrappyFindId, 1, 0)] } }, saved.Revision);

        TimedOfferTransactionsResponse listed = (await _host.Client.GetFromJsonAsync<TimedOfferTransactionsResponse>(ProgressionPaths.TimedOfferTransactions, TestContext.Current.CancellationToken))!;
        JsonElement collected = await Claim();
        GameSettingsResponse settings = (await _host.Client.GetFromJsonAsync<GameSettingsResponse>(PlatformPaths.GameSettings, TestContext.Current.CancellationToken))!;

        Assert.Equal((SyntheticHost.ScrappyFindId, 1L), (Assert.Single(listed.TimedOfferTransactions).OfferId, listed.TimedOfferTransactions[0].Amount));
        Assert.Equal(5, collected.GetProperty("changeset").GetProperty("items").GetProperty("created")[0].GetProperty("amount").GetInt64());
        Assert.Contains(new GameSetting(GameSettingKeys.ScrappyStoredRounds, "2"), settings.Entries);
        Assert.Contains(new GameSetting(GameSettingKeys.ScrappyFoodQueue, "3"), settings.Entries);
    }

    [Fact]
    public async Task Scrappys_finds_can_be_collected_again_without_getting_them_twice()
    {
        PlayerInventory saved = Inventory.Inventory;
        Inventory.Import(saved with { Scrappy = saved.Scrappy! with { Finds = [new ScrappyFind(SyntheticHost.ScrappyFindId, 1, 0)] } }, saved.Revision);

        await Claim();
        JsonElement again = await Claim();

        Assert.Equal(0, again.GetProperty("changeset").GetProperty("items").GetProperty("created").GetArrayLength());
        Assert.Empty(Inventory.Inventory.Scrappy!.Finds);
    }

    // Collects like the game does: its exact path, no body, and the content type it gives a request without one.
    private async Task<JsonElement> Claim()
    {
        using ByteArrayContent nothing = new([]);
        nothing.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");
        using HttpResponseMessage response = await _host.Client.PostAsync(new Uri("/v1/pioneer/stateful-offers/claim-round-crafting-offers", UriKind.Relative), nothing,
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await HostHarness.Json(response);
    }

    private InventoryStore Inventory => _host.Players.Find(TestDatabase.UserId)!.Inventory;

    private async Task<JsonElement> Post(string path, object body, HttpStatusCode expected)
    {
        using HttpResponseMessage response = await _host.Client.PostAsJsonAsync(path, body, TestContext.Current.CancellationToken);
        Assert.Equal(expected, response.StatusCode);
        return await HostHarness.Json(response);
    }
}
