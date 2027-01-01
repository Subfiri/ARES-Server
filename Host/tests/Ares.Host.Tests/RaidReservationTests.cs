using System.Globalization;
using System.Net;
using Ares.Common.Game.Inventory;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Content;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Structs.Backend.Progression;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

public sealed class RaidReservationTests : IAsyncLifetime
{
    private static readonly string s_problem = $"\"problem\":\"Experience must be 0 to {LevelTracks.MaximumAmount}\"";

    private static readonly string s_unreadableTester = $"{{\"player_data\":\"unreadable\",\"player\":{TestDatabase.UserId},{s_problem}}}";

    private readonly HostHarness _host = new();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task The_ready_inventory_swap_releases_a_lost_raid_before_saving_and_freezes_the_new_loadout(bool startFirst, bool restartHost)
    {
        (string bearer, InventoryStore store, string oldTicket, InventoryOperationsRequest swap) = await _host.ReserveLootingAugment();
        _host.Raid.Forget();
        if (restartHost)
        {
            await _host.RestartAsync();
            store = _host.HostInventory();
            await _host.Post("/v1/shared/social/party/v2/create", new { });
        }

        string? ticket = startFirst ? await _host.StartMatch(bearer) : null;

        Assert.Equal(HttpStatusCode.OK, (await _host.Post("/v1/pioneer/v1/batch-operation", swap, bearer)).StatusCode);
        Assert.Null(store.ReservedTicketId);
        Assert.Equal(ItemTechnicalNames.CombatMk1, new InventoryStore(_host.Database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory.Loadout.Augment!.Type);
        ticket ??= await _host.StartMatch(bearer);
        Assert.NotEqual(oldTicket, ticket);
        Assert.Equal(HttpStatusCode.OK, (await _host.Post("/v1/shared/match/status", new { ticketId = ticket }, bearer)).StatusCode);

        PlayerLoadout loadout = Assert.Single(_host.Raid.LastRequest!.Loadouts!);
        Assert.Equal(store.Snapshot.Revision, loadout.Revision);
        Assert.Equal("combat", Assert.Single(loadout.Items, item => item.GameAssetId == TestCatalog.Asset(ItemTechnicalNames.CombatMk1)).InstanceId);
        Assert.Contains(loadout.Items, item => item.GameAssetId == TestCatalog.AugmentFrames[TestCatalog.Asset(ItemTechnicalNames.CombatMk1)]);
        Assert.DoesNotContain(loadout.Items, item => item.GameAssetId == TestCatalog.Asset(ItemTechnicalNames.LootingMk1));
        Assert.Single(loadout.Items, item => item.GameAssetId == TestCatalog.Asset(ItemTechnicalNames.RubberDuck));
        Assert.Equal(ticket, store.ReservedTicketId);
        Assert.Equal(3, store.Inventory.ItemCount);
        Assert.Equal("looting", Assert.Single(store.Inventory.Stash.Items).InstanceId);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Conflict)]
    [InlineData(true, HttpStatusCode.ServiceUnavailable)]
    public async Task A_ready_swap_preserves_a_live_or_unreachable_raid_reservation(bool unavailable, HttpStatusCode expected)
    {
        (string bearer, InventoryStore store, string ticket, InventoryOperationsRequest swap) = await _host.ReserveLootingAugment();
        _host.Raid.StatusUnavailable = unavailable;
        string saved = _host.Database.InventoryJson;

        Assert.Equal(expected, (await _host.Post("/v1/pioneer/v1/batch-operation", swap, bearer)).StatusCode);

        Assert.Equal(saved, _host.Database.InventoryJson);
        Assert.Equal(ticket, store.ReservedTicketId);
        Assert.Equal(ItemTechnicalNames.LootingMk1, store.Inventory.Loadout.Augment!.Type);
        Assert.Equal("looting", Assert.Single(Assert.Single(_host.Raid.LastRequest!.Loadouts!).Items,
            item => item.GameAssetId == TestCatalog.Asset(ItemTechnicalNames.LootingMk1)).InstanceId);
    }

    [Fact]
    public async Task A_start_waits_until_the_raid_that_holds_the_loadout_answers_again()
    {
        (string bearer, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();

        // Loaded anew, the player has no ticket, but their loadout is still reserved.
        _host.Players.Forget(TestDatabase.UserId);
        await _host.Post("/v1/shared/social/party/v2/create", new { }, bearer);
        _host.Raid.StatusUnavailable = true;
        HttpResponseMessage refused = await _host.Post("/v1/shared/match/start", new { matchmakingScenario = "TheDam" }, bearer);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        Assert.Equal(ticket, store.ReservedTicketId);

        _host.Raid.StatusUnavailable = false;
        Assert.Equal(ticket, await _host.StartMatch(bearer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Startup_releases_the_reservation_of_a_raid_stopped_with_the_previous_Host(bool unavailable)
    {
        (_, InventoryStore store, _, _) = await _host.ReserveLootingAugment();
        PlayerInventory before = store.Inventory;
        _host.Raid.StatusUnavailable = unavailable;
        await _host.RestartAsync();
        store = _host.HostInventory();

        Assert.Null(store.ReservedTicketId);
        Assert.Equal(before.Revision, store.Inventory.Revision);
        Assert.Equal(before.Loadout.Augment, store.Inventory.Loadout.Augment);
        Assert.Equal(before.Stash.Items, store.Inventory.Stash.Items);
        store.AddItem(ItemTechnicalNames.CombatMk1, DateTimeOffset.UnixEpoch);
        Assert.Contains(store.Inventory.Stash.Items, item => item.Type == ItemTechnicalNames.CombatMk1);
    }

    [Fact]
    public async Task Recovery_releases_the_reservation_once_the_raid_ends_without_waiting_for_client_traffic()
    {
        await _host.ReserveLootingAugment();
        InventoryStore store = _host.HostInventory();
        Assert.NotNull(store.ReservedTicketId);
        _host.Raid.Forget();

        await Waiting.Until(() => store.ReservedTicketId is null);
        store.AddItem(ItemTechnicalNames.CombatMk1, DateTimeOffset.UnixEpoch);
        Assert.Contains(store.Inventory.Stash.Items, item => item.Type == ItemTechnicalNames.CombatMk1);
    }

    [Fact]
    public async Task Startup_skips_a_reserved_player_it_cannot_read_and_keeps_their_reservation()
    {
        (Account friend, _) = await _host.CreateAccount("friend");
        string ticket = Guid.NewGuid().ToString("D");
        await _host.RestartAsync(() =>
        {
            foreach (long userId in (long[])[TestDatabase.UserId, friend.UserId])
            {
                InventoryStore store = new(_host.Database.Store, userId, TestCatalog.Real);
                store.InitializeLayout(DateTimeOffset.UnixEpoch);
                store.Reserve(ticket);
            }

            ChangeTester(Builders<BsonDocument>.Update.Set("inventory.experience", -1L));
        });

        Assert.Null(_host.Players.Find(friend.UserId)!.Inventory.ReservedTicketId);
        Assert.Contains(s_unreadableTester, _host.Log, StringComparison.Ordinal);
        BsonDocument reservation = Assert.Single(await _host.Database.Native.GetCollection<BsonDocument>("raidReservations")
            .Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(TestDatabase.UserId.ToString(CultureInfo.InvariantCulture), reservation["playerId"].AsString);

        HttpResponseMessage refused = await _host.Client.GetAsync("/v1/pioneer/inventory", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        Assert.Equal(2, _host.Log.Split(s_unreadableTester).Length - 1);

        ChangeTester(Builders<BsonDocument>.Update.Set("inventory.experience", 0L));
        HttpResponseMessage served = await _host.Client.GetAsync("/v1/pioneer/inventory", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Null(_host.HostInventory().ReservedTicketId);
    }

    [Fact]
    public async Task A_raid_result_waits_on_Raid_while_the_player_cannot_be_read()
    {
        (_, InventoryStore store, string ticket, _) = await _host.ReserveLootingAugment();
        MatchmakingService matchmaking = _host.Players.Find(TestDatabase.UserId)!.Matchmaking;
        ChangeTester(Builders<BsonDocument>.Update.Set("inventory.experience", -1L));
        _host.Raid.Results = [new RaidResult(ticket, TestDatabase.UserId, Assert.Single(_host.Raid.LastRequest!.Loadouts!).Revision, RaidOutcomes.Lost, []) { Experience = 50 }];

        await matchmaking.ReconcileInventoryAsync(TestContext.Current.CancellationToken);

        Assert.Empty(_host.Raid.Settled);
        Assert.Contains($"\"rejected_raid_result\",\"player\":{TestDatabase.UserId},\"outcome\":\"{RaidOutcomes.Lost}\",{s_problem}",
            _host.Log, StringComparison.Ordinal);

        ChangeTester(Builders<BsonDocument>.Update.Set("inventory.experience", 0L));
        await matchmaking.ReconcileInventoryAsync(TestContext.Current.CancellationToken);

        Assert.Single(_host.Raid.Settled);
        Assert.Equal((null, 50L), (store.ReservedTicketId, store.Inventory.Experience));
    }

    private void ChangeTester(UpdateDefinition<BsonDocument> change) =>
        _host.Database.Accounts.UpdateOne(new BsonDocument("_id", TestDatabase.UserId.ToString(CultureInfo.InvariantCulture)), change);
}
