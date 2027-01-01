using System.Net;
using System.Text.Json;
using Ares.Common.Control;
using Ares.Common.Game.Inventory;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

public sealed class PartyMatchmakingTests : IAsyncLifetime
{
    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task A_duo_ticket_waits_for_the_member_and_both_get_one_raid_with_their_own_tokens()
    {
        (Account member, string memberBearer, string leaderBearer) = await Duo(memberReady: true);

        JsonElement started = await HostHarness.Json(await _host.Post("/v1/shared/match/start", new { matchmakingScenario = "TheDam" }, leaderBearer));
        string ticket = started.GetProperty("ticketId").GetString()!;
        JsonElement waiting = await Status(ticket, leaderBearer);
        JsonElement start = Assert.Single(SocialHarness.Named(await _host.Received(memberBearer), "socialMatchmakingStartNotification"));

        Assert.Equal([TestDatabase.UserId, member.UserId], Ids(started, "partyMemberIds"));
        Assert.Equal([TestDatabase.UserId], Ids(started, "confirmedPartyMemberIds"));
        Assert.Equal("MATCHING", waiting.GetProperty("matchState").GetString());
        Assert.Null(_host.Raid.LastRequest);
        Assert.Equal(ticket, start.GetProperty("matchId").GetString());
        Assert.Equal(started.GetProperty("selectedRegion").GetString(), start.GetProperty("region").GetString());

        HttpResponseMessage confirmed = await _host.Post("/v1/shared/match/confirmPartyMatch", new { ticketId = ticket }, memberBearer);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        JsonElement confirmedTicket = await HostHarness.Json(confirmed);
        Assert.Equal(ticket, confirmedTicket.GetProperty("ticketId").GetString());
        Assert.True(confirmedTicket.GetProperty("pollingInterval").GetDouble() > 0);
        JsonElement assigned = await Status(ticket, leaderBearer);
        JsonElement memberTicket = await Status(ticket, memberBearer);
        string matchId = assigned.GetProperty("redirectInfo").GetProperty("matchId").GetString()!;
        JsonElement complete = Assert.Single(SocialHarness.Named(await _host.Received(memberBearer), "socialMatchmakingCompleteNotification"));
        Assert.Equal(matchId, complete.GetProperty("matchId").GetString());
        JsonElement leaderServer = await HostHarness.Json(await _host.Post("/v1/shared/gameserver/status", new { matchId }, leaderBearer));
        JsonElement memberServer = await HostHarness.Json(await _host.Post("/v1/shared/gameserver/status", new { matchId }, memberBearer));
        JsonElement layout = await HostHarness.Json(await _host.Post("/v1/shared/squad/layout", new { ticketId = ticket }, memberBearer));

        Assert.Equal("COMPLETED", assigned.GetProperty("matchState").GetString());
        Assert.Equal([TestDatabase.UserId, member.UserId], Ids(assigned, "confirmedPartyMemberIds"));
        Assert.Equal(matchId, memberTicket.GetProperty("redirectInfo").GetProperty("matchId").GetString());
        AllocationRequest request = _host.Raid.LastRequest!;
        Assert.Equal([TestDatabase.UserId, member.UserId], request.PartyMemberIds);
        Assert.Equal([TestDatabase.UserId, member.UserId], request.Loadouts!.Select(loadout => loadout.UserId));
        Assert.Equal(2, request.Profiles!.Count);
        Assert.Equal(2, request.Appearances!.Count);
        string leaderToken = leaderServer.GetProperty("gameserver").GetProperty("routingToken").GetString()!;
        string memberToken = memberServer.GetProperty("gameserver").GetProperty("routingToken").GetString()!;
        Assert.NotEqual(leaderToken, memberToken);
        Assert.Equal(Convert.ToBase64String([.. BitConverter.GetBytes(member.UserId), .. new byte[8]]), memberToken);
        JsonElement squad = Assert.Single(layout.GetProperty("squads").EnumerateArray());
        Assert.Equal(2, squad.GetProperty("squadMembers").GetArrayLength());
        Assert.Equal(2, layout.GetProperty("currentPlayerCount").GetInt32());
        Assert.Equal(3, layout.GetProperty("maxSquadSize").GetInt32());
        Assert.Single(SocialHarness.Named(await _host.Received(memberBearer), "socialMatchmakingCompleteNotification"));
        Assert.Equal((1, 2), _host.Players.CurrentRaids);

        InventoryStore leaderStore = _host.Players.Find(TestDatabase.UserId)!.Inventory;
        InventoryStore memberStore = _host.Players.Find(member.UserId)!.Inventory;
        Assert.Equal(ticket, leaderStore.ReservedTicketId);
        Assert.Equal(ticket, memberStore.ReservedTicketId);
        Assert.Equal(2, ReservationCount());

        _host.Raid.Results =
        [
            new RaidResult(ticket, TestDatabase.UserId, leaderStore.Snapshot.Revision, RaidOutcomes.Lost, []),
            new RaidResult(ticket, member.UserId, memberStore.Snapshot.Revision, RaidOutcomes.Lost, []),
        ];
        Assert.Equal(HttpStatusCode.OK, (await _host.Get("/v1/pioneer/inventory", leaderBearer)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _host.Get("/v1/pioneer/inventory", memberBearer)).StatusCode);

        Assert.Null(leaderStore.ReservedTicketId);
        Assert.Null(memberStore.ReservedTicketId);
        Assert.Equal(0, ReservationCount());
        Assert.Equal(new[] { TestDatabase.UserId, member.UserId }.Order(), _host.Raid.Settled.SelectMany(settled => settled.UserIds).Order());
    }

    [Fact]
    public async Task A_Host_restart_releases_every_members_reservation_of_the_lost_raid()
    {
        (Account member, string memberBearer, string leaderBearer) = await Duo(memberReady: true);
        string ticket = await _host.StartMatch(leaderBearer);
        await _host.Post("/v1/shared/match/confirmPartyMatch", new { ticketId = ticket }, memberBearer);
        Assert.Equal("COMPLETED", (await Status(ticket, leaderBearer)).GetProperty("matchState").GetString());
        Assert.Equal(2, ReservationCount());

        await _host.RestartAsync();

        Assert.Null(_host.Players.Find(TestDatabase.UserId)!.Inventory.ReservedTicketId);
        Assert.Null(_host.Players.Find(member.UserId)!.Inventory.ReservedTicketId);
        Assert.Equal(0, ReservationCount());
        Assert.Equal((0, 0), _host.Players.CurrentRaids);
    }

    [Fact]
    public async Task Only_the_leader_starts_and_only_once_every_member_is_ready()
    {
        (_, string memberBearer, string leaderBearer) = await Duo(memberReady: false);

        HttpResponseMessage notReady = await _host.Post("/v1/shared/match/start", new { matchmakingScenario = "TheDam" }, leaderBearer);
        HttpResponseMessage byMember = await _host.Post("/v1/shared/match/start", new { matchmakingScenario = "TheDam" }, memberBearer);

        Assert.Equal(HttpStatusCode.Conflict, notReady.StatusCode);
        Assert.Equal("local_party_not_ready", (await HostHarness.Json(notReady)).GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.Conflict, byMember.StatusCode);
        Assert.Equal("local_party_leader_required", (await HostHarness.Json(byMember)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task A_member_cancelling_ends_the_ticket_for_the_whole_party()
    {
        (Account member, string memberBearer, string leaderBearer) = await Duo(memberReady: true);
        string ticket = await _host.StartMatch(leaderBearer);
        await _host.Post("/v1/shared/match/confirmPartyMatch", new { ticketId = ticket }, memberBearer);

        JsonElement cancelled = await HostHarness.Json(await _host.Post("/v1/shared/match/v2/cancel", new { ticketId = ticket }, memberBearer));
        JsonElement failed = await Status(ticket, leaderBearer);
        JsonElement notice = Assert.Single(SocialHarness.Named(await _host.Received(leaderBearer), "socialMatchmakingCancelNotification"));

        Assert.False(cancelled.GetProperty("hasAssignment").GetBoolean());
        Assert.Equal("FAILED", failed.GetProperty("matchState").GetString());
        Assert.Equal(member.UserId, failed.GetProperty("cancellingPartyMemberId").GetInt64());
        Assert.Equal(ticket, notice.GetProperty("matchId").GetString());
        Assert.Null(_host.Raid.LastRequest);
        Assert.Equal(0, ReservationCount());
        await _host.Post("/v1/shared/social/party/set-ready-for-matchmaking", new { is_ready = true }, memberBearer);
        Assert.NotEqual(ticket, await _host.StartMatch(leaderBearer));
    }

    [Fact]
    public async Task A_member_who_does_not_confirm_in_time_or_leaves_cancels_the_ticket()
    {
        (Account member, string memberBearer, string leaderBearer) = await Duo(memberReady: true);
        string ticket = await _host.StartMatch(leaderBearer);
        PartyMatches matches = _host.Players.Matches;
        PartyMatch match = matches.Find(ticket)!;

        Assert.Null(match.Unconfirmed(DateTimeOffset.UtcNow, matches.ConfirmTimeout));
        long late = match.Unconfirmed(DateTimeOffset.UtcNow + matches.ConfirmTimeout, matches.ConfirmTimeout)!.Value;
        Assert.True(await matches.CancelAsync(match, late));
        JsonElement failed = await Status(ticket, leaderBearer);

        Assert.Equal(member.UserId, late);
        Assert.Equal("FAILED", failed.GetProperty("matchState").GetString());
        Assert.Equal(member.UserId, failed.GetProperty("cancellingPartyMemberId").GetInt64());
        Assert.Equal(HttpStatusCode.NotFound, (await _host.Post("/v1/shared/match/confirmPartyMatch", new { ticketId = ticket }, memberBearer)).StatusCode);

        string next = await _host.StartMatch(leaderBearer);
        await _host.Post("/v1/shared/social/party/leave", new { }, memberBearer);
        await Waiting.Until(() => matches.Find(next) is null);

        Assert.Equal("FAILED", (await Status(next, leaderBearer)).GetProperty("matchState").GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_player_who_signs_in_again_while_the_party_queues_cancels_the_ticket(bool leaderReturns)
    {
        (_, string memberBearer, string leaderBearer) = await Duo(memberReady: true);
        string ticket = await _host.StartMatch(leaderBearer);

        await _host.Post("/v1/shared/social/party/v2/create", new { }, leaderReturns ? leaderBearer : memberBearer);
        await Waiting.Until(() => _host.Players.Matches.Find(ticket) is null);

        Assert.Equal("FAILED", (await Status(ticket, leaderBearer)).GetProperty("matchState").GetString());
        Assert.NotEqual(ticket, await _host.StartMatch(leaderBearer));
        Assert.Null(_host.Raid.LastRequest);
    }

    [Fact]
    public async Task Unregistering_a_member_cancels_their_waiting_party_ticket()
    {
        (Account member, _, string leaderBearer) = await Duo(memberReady: true);
        string ticket = await _host.StartMatch(leaderBearer);
        PartyMatches matches = _host.Players.Matches;

        matches.Unregister(member.UserId);
        await Waiting.Until(() => matches.Find(ticket) is null);

        JsonElement failed = await Status(ticket, leaderBearer);
        JsonElement notice = Assert.Single(SocialHarness.Named(await _host.Received(leaderBearer), "socialMatchmakingCancelNotification"));
        Assert.Equal("FAILED", failed.GetProperty("matchState").GetString());
        Assert.Equal(member.UserId, failed.GetProperty("cancellingPartyMemberId").GetInt64());
        Assert.Equal(ticket, notice.GetProperty("matchId").GetString());
        Assert.Equal(0, ReservationCount());
    }

    [Fact]
    public async Task A_party_raid_that_keeps_failing_to_start_fails_the_ticket_for_every_member()
    {
        (_, string memberBearer, string leaderBearer) = await Duo(memberReady: true);
        string ticket = await _host.StartMatch(leaderBearer);
        await _host.Post("/v1/shared/match/confirmPartyMatch", new { ticketId = ticket }, memberBearer);
        _host.Raid.Ready = false;
        Assert.Equal("MATCHING", (await Status(ticket, leaderBearer)).GetProperty("matchState").GetString());
        _host.Starter.Exited = true;
        _host.Starter.LastError = "ARES-Raid: cannot start: broken content";

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _host.Post("/v1/shared/match/status", new { ticketId = ticket }, memberBearer)).StatusCode);
        JsonElement leader = await Status(ticket, leaderBearer);
        JsonElement member = await Status(ticket, memberBearer);

        Assert.Equal(("FAILED", "FAILED"), (leader.GetProperty("matchState").GetString(), member.GetProperty("matchState").GetString()));
        Assert.False(leader.TryGetProperty("cancellingPartyMemberId", out _));
        Assert.Null(_host.Players.Matches.Find(ticket));
        Assert.Equal(0, ReservationCount());
        Assert.Contains("\"raid_start_failed\"", _host.Log, StringComparison.Ordinal);

        _host.Starter.Exited = false;
        _host.Raid.Ready = true;
        Assert.NotEqual(ticket, await _host.StartMatch(leaderBearer));
    }

    [Fact]
    public async Task A_solo_ticket_is_unchanged_by_party_support()
    {
        string bearer = await _host.SignIn();
        await _host.Post("/v1/shared/social/party/v2/create", new { });

        JsonElement started = await HostHarness.Json(await _host.Post("/v1/shared/match/start", new { matchmakingScenario = "TheDam" }, bearer));
        JsonElement assigned = await Status(started.GetProperty("ticketId").GetString()!, bearer);
        JsonElement layout = await HostHarness.Json(await _host.Post("/v1/shared/squad/layout", new { ticketId = started.GetProperty("ticketId").GetString() }, bearer));

        Assert.Equal([TestDatabase.UserId], Ids(started, "confirmedPartyMemberIds"));
        Assert.False(started.TryGetProperty("cancellingPartyMemberId", out _));
        Assert.Equal("COMPLETED", assigned.GetProperty("matchState").GetString());
        Assert.Equal(1, layout.GetProperty("maxSquadSize").GetInt32());
        Assert.Equal((1, 1), _host.Players.CurrentRaids);
        Assert.Contains($"\"local_matchmaking\":\"started\",\"player\":{TestDatabase.UserId},\"party\":\"", _host.Log, StringComparison.Ordinal);
        Assert.Equal(1, ReservationCount());
    }

    // The tester leads a party the new member joined; returns the member, their bearer and the leader's bearer.
    private async Task<(Account Member, string MemberBearer, string LeaderBearer)> Duo(bool memberReady)
    {
        string leaderBearer = await _host.SignIn();
        (Account member, string memberBearer) = await _host.CreateAccount("member");
        JsonElement party = await HostHarness.Json(await _host.Post("/v1/shared/social/party/v2/create", new { }, leaderBearer));
        await _host.Post("/v1/shared/social/party/v2/create", new { }, memberBearer);
        await _host.Post("/v1/shared/social/party/invite", new { target_tenancy_user_id = member.UserId }, leaderBearer);
        Assert.Equal(HttpStatusCode.OK, (await _host.Post("/v1/shared/social/party/v2/join",
            new { party_id = party.GetProperty("party").GetProperty("party_id").GetString() }, memberBearer)).StatusCode);
        if (memberReady)
        {
            await _host.Post("/v1/shared/social/party/set-ready-for-matchmaking", new { is_ready = true }, memberBearer);
        }

        return (member, memberBearer, leaderBearer);
    }

    private async Task<JsonElement> Status(string ticket, string bearer) =>
        await HostHarness.Json(await _host.Post("/v1/shared/match/status", new { ticketId = ticket }, bearer));

    private static long[] Ids(JsonElement ticket, string member) => [.. ticket.GetProperty(member).EnumerateArray().Select(id => id.GetInt64())];

    private long ReservationCount() => _host.Database.Native.GetCollection<BsonDocument>("raidReservations")
        .CountDocuments(FilterDefinition<BsonDocument>.Empty, cancellationToken: TestContext.Current.CancellationToken);
}
