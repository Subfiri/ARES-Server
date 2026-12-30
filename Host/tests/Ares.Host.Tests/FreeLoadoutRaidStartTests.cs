using System.Net;
using System.Text.Json;
using Ares.Common.Game.Inventory;
using Ares.Host.Services.Accounts;
using Ares.Structs.Backend.Accounts;

namespace Ares.Host.Tests;

/// <summary>Real-data tier: raids that players start with a free loadout.</summary>
public sealed class FreeLoadoutRaidStartTests : IAsyncLifetime
{
    private readonly HostHarness _host = new();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    /// <summary>
    /// A server that takes longer than Host waits still has the ticket with the loadout of the first request, and refuses any other.
    /// </summary>
    [Fact]
    public async Task A_free_loadout_stays_the_same_until_a_slow_server_has_the_raid()
    {
        string bearer = await _host.SignIn();
        await _host.Post("/v1/shared/social/party/v2/create", new { }, bearer);
        await ChooseFreeLoadout(bearer);
        _host.Raid.LateAnswers = 1;

        string ticket = await _host.StartMatch(bearer);
        string first = await Poll(ticket, bearer);
        string[] asked = Brought();
        string second = await Poll(ticket, bearer);

        Assert.Equal(("MATCHING", "COMPLETED"), (first, second));
        Assert.NotEmpty(asked);
        Assert.Equal(asked, Brought());
        Assert.Equal(ticket, _host.Players.Find(TestDatabase.UserId)!.Inventory.ReservedTicketId);
    }

    [Fact]
    public async Task Each_raid_gives_a_new_free_loadout()
    {
        string bearer = await _host.SignIn();
        await _host.Post("/v1/shared/social/party/v2/create", new { }, bearer);
        await ChooseFreeLoadout(bearer);
        _host.Raid.Ready = false;
        string cancelled = await _host.StartMatch(bearer);
        await Poll(cancelled, bearer);
        string[] before = Brought();
        await _host.Post("/v1/shared/match/v2/cancel", new { ticketId = cancelled }, bearer);
        _host.Raid.Ready = true;

        string ticket = await _host.StartMatch(bearer);
        Assert.Equal("COMPLETED", await Poll(ticket, bearer));

        Assert.NotEqual(before, Brought());
    }

    [Fact]
    public async Task The_free_loadouts_of_a_party_stay_the_same_until_a_slow_server_has_the_raid()
    {
        string leader = await _host.SignIn();
        (Account account, string member) = await _host.CreateAccount("member");
        JsonElement party = (await HostHarness.Json(await _host.Post("/v1/shared/social/party/v2/create", new { }, leader))).GetProperty("party");
        await _host.Post("/v1/shared/social/party/v2/create", new { }, member);
        await _host.Post("/v1/shared/social/party/invite", new { target_tenancy_user_id = account.UserId }, leader);
        await _host.Post("/v1/shared/social/party/v2/join", new { party_id = party.GetProperty("party_id").GetString() }, member);
        await ChooseFreeLoadout(leader);
        await ChooseFreeLoadout(member);
        await _host.Post("/v1/shared/social/party/set-ready-for-matchmaking", new { is_ready = true }, member);
        _host.Raid.LateAnswers = 1;

        string ticket = await _host.StartMatch(leader);
        await _host.Post("/v1/shared/match/confirmPartyMatch", new { ticketId = ticket }, member);
        string first = await Poll(ticket, leader);
        string[] asked = Brought();
        string second = await Poll(ticket, leader);

        Assert.Equal(("MATCHING", "COMPLETED"), (first, second));
        Assert.Equal(2, _host.Raid.LastRequest!.Loadouts!.Count(loadout => loadout.Items.Count > 0));
        Assert.Equal(asked, Brought());
    }

    private async Task ChooseFreeLoadout(string bearer) =>
        Assert.Equal(HttpStatusCode.OK, (await _host.Post("/v1/shared/set-persistent-player-keys",
            new { persistentPlayerKeys = new[] { new { key = MatchmakingPreferenceKeys.SearchSettings, value = "{\"generatedLoadout\":true}" } } }, bearer)).StatusCode);

    private async Task<string> Poll(string ticket, string bearer)
    {
        HttpResponseMessage reply = await _host.Post("/v1/shared/match/status", new { ticketId = ticket }, bearer);
        return reply.StatusCode == HttpStatusCode.OK
            ? (await HostHarness.Json(reply)).GetProperty("matchState").GetString()!
            : $"{(int)reply.StatusCode} {await reply.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}";
    }

    // The items of the last request to the Raid server.
    private string[] Brought()
    {
        IReadOnlyList<PlayerLoadout> loadouts = _host.Raid.LastRequest!.Loadouts!;
        return [.. loadouts.SelectMany(loadout => loadout.Items).Select(item => item.InstanceId)];
    }
}
