using System.Net;
using System.Text.Json;
using Ares.Host.Services.Inventory;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

public sealed class RaidStartFailureTests : IAsyncLifetime
{
    private const string RaidError = "ARES-Raid: cannot start: broken content";

    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task A_raid_that_keeps_failing_to_start_fails_the_ticket_and_releases_the_loadout()
    {
        string bearer = await _host.SignIn();
        await _host.Post("/v1/shared/social/party/v2/create", new { });
        InventoryStore store = _host.HostInventory();
        int items = store.Inventory.ItemCount;
        string ticket = await _host.StartMatch(bearer);
        _host.Raid.Ready = false;
        Assert.Equal("MATCHING", (await Status(ticket, bearer)).GetProperty("matchState").GetString());

        // Every Raid exits before its raid exists; the third failed start gives up.
        _host.Starter.Exited = true;
        _host.Starter.LastError = RaidError;
        HttpResponseMessage second = await _host.Post("/v1/shared/match/status", new { ticketId = ticket }, bearer);
        JsonElement failed = await Status(ticket, bearer);
        JsonElement polledAgain = await Status(ticket, bearer);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, second.StatusCode);
        Assert.Equal("FAILED", failed.GetProperty("matchState").GetString());
        Assert.Equal(ticket, failed.GetProperty("ticketId").GetString());
        Assert.False(failed.TryGetProperty("redirectInfo", out _));
        Assert.False(failed.TryGetProperty("cancellingPartyMemberId", out _));
        Assert.Equal("FAILED", polledAgain.GetProperty("matchState").GetString());
        Assert.Equal(3, _host.Starter.Started.Count);
        Assert.Null(store.ReservedTicketId);
        Assert.Equal(0, ReservationCount());
        Assert.Equal(items, store.Inventory.ItemCount);
        Assert.Contains("\"raid_start_failed\"", _host.Log, StringComparison.Ordinal);
        Assert.Contains(RaidError, _host.Log, StringComparison.Ordinal);
        Assert.Equal("IDLE", (await HostHarness.Json(await _host.Post("/v1/shared/player/activity", new { }, bearer))).GetProperty("currentState").GetString());

        // Queueing again starts afresh.
        _host.Starter.Exited = false;
        _host.Raid.Ready = true;
        string next = await _host.StartMatch(bearer);
        Assert.NotEqual(ticket, next);
        Assert.Equal("COMPLETED", (await Status(next, bearer)).GetProperty("matchState").GetString());
        Assert.Equal(next, store.ReservedTicketId);
    }

    [Fact]
    public async Task A_loadout_the_database_does_not_take_is_a_database_error_and_the_ticket_goes_on_once_it_does()
    {
        string bearer = await _host.SignIn();
        await _host.Post("/v1/shared/social/party/v2/create", new { });
        string ticket = await _host.StartMatch(bearer);
        ValidateAccounts(new BsonDocument("inventory.raidTicketId", new BsonDocument("$exists", false)));

        HttpResponseMessage refused = await _host.Post("/v1/shared/match/status", new { ticketId = ticket }, bearer);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        Assert.Contains("database_unavailable", await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Contains("\"database_error\"", _host.Log, StringComparison.Ordinal);
        Assert.Null(_host.HostInventory().ReservedTicketId);

        ValidateAccounts([]);
        Assert.Equal("COMPLETED", (await Status(ticket, bearer)).GetProperty("matchState").GetString());
    }

    [Fact]
    public async Task Cancelling_a_solo_ticket_after_a_failed_start_releases_the_inventory_reservation()
    {
        string bearer = await _host.SignIn();
        await _host.Post("/v1/shared/social/party/v2/create", new { });
        InventoryStore store = _host.HostInventory();
        string ticket = await _host.StartMatch(bearer);
        _host.Raid.Ready = false;
        _host.Starter.Exited = true;

        HttpResponseMessage failed = await _host.Post("/v1/shared/match/status", new { ticketId = ticket }, bearer);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.Equal(ticket, store.ReservedTicketId);
        Assert.Equal(1, ReservationCount());

        HttpResponseMessage cancelled = await _host.Post("/v1/shared/match/v2/cancel", new { ticketId = ticket }, bearer);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Null(store.ReservedTicketId);
        Assert.Equal(0, ReservationCount());
    }

    private void ValidateAccounts(BsonDocument validator) => _host.Database.Native.RunCommand<BsonDocument>(
        new BsonDocument { ["collMod"] = "accounts", ["validator"] = validator }, cancellationToken: TestContext.Current.CancellationToken);

    private async Task<JsonElement> Status(string ticket, string bearer) =>
        await HostHarness.Json(await _host.Post("/v1/shared/match/status", new { ticketId = ticket }, bearer));

    private long ReservationCount() => _host.Database.Native.GetCollection<BsonDocument>("raidReservations")
        .CountDocuments(FilterDefinition<BsonDocument>.Empty, cancellationToken: TestContext.Current.CancellationToken);
}
