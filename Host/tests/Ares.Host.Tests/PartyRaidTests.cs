using System.Net;
using System.Text.Json;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

/// <summary>
/// A party in the menu and on its way through a raid. A game sends a heartbeat every 10 seconds for as long as it runs, but does not poll
/// its notifications while it loads a map.
/// </summary>
public sealed class PartyRaidTests : IAsyncLifetime
{
    private const string Playing = "#Status_Playing";
    private const string MainMenu = "#Status_MainMenu";

    private static readonly TimeSpan s_heartbeatInterval = TimeSpan.FromSeconds(10);

    // More than the time after which a silent game counts as gone.
    private static readonly TimeSpan s_longLoad = TimeSpan.FromSeconds(3 * HostSettings.DefaultOfflineAfterSeconds);

    private readonly TestClock _clock = new();
    private readonly HostHarness _host;

    public PartyRaidTests()
    {
        _host = HostHarness.SyntheticWith([], _clock);
    }

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task A_member_who_loads_for_long_stays_in_the_party_through_the_raid(int size)
    {
        Game[] party = await Party(size);
        string partyId = PartyOf(party[0])!.PartyId;
        await StartRaid(party);

        await Pass(s_longLoad, polling: party[..^1], loading: party[^1..]);
        await ShowAll(party, Playing);
        await Pass(s_longLoad, polling: party);
        await Pass(s_longLoad, polling: party[1..], loading: party[..1]);
        await ShowAll(party, MainMenu);

        foreach (Game game in party)
        {
            JsonElement seen = (await HostHarness.Json(await _host.Get("/v1/shared/social/party/get", game.Bearer))).GetProperty("party");
            Assert.Equal(partyId, seen.GetProperty("party_id").GetString());
            Assert.Equal(size, seen.GetProperty("party_members").GetArrayLength());
        }

        Assert.Equal(party[0].UserId, PartyOf(party[0])!.Leader);
        Assert.DoesNotContain("left_offline", _host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Members_back_in_the_menu_see_the_one_who_is_still_in_the_raid()
    {
        Game[] party = await Party(3);
        await StartRaid(party);
        await ShowAll(party, Playing);

        await Pass(s_longLoad, polling: party[2..], loading: party[..2]);
        await ShowAll(party[..2], MainMenu);
        await Pass(s_longLoad, polling: party[..2], loading: party[2..]);

        foreach (Game back in party[..2])
        {
            JsonElement presence = await Presence(back, party[2]);
            Assert.True(presence.GetProperty("isOnline").GetBoolean());
            Assert.Equal(Playing, presence.GetProperty("richPresence").GetString());
        }

        Assert.Equal(Ids(party), Members(party[0]));
    }

    [Fact]
    public async Task A_member_whose_game_is_gone_leaves_and_the_others_can_start_a_raid()
    {
        Game[] party = await Party(3);
        Game gone = party[2];
        Game[] others = party[..2];
        await Pass(s_heartbeatInterval, polling: party);

        await Pass(TimeSpan.FromSeconds(HostSettings.DefaultOfflineAfterSeconds - 10), polling: others);
        Assert.Equal(Ids(party), Members(others[0]));
        await Pass(TimeSpan.FromSeconds(20), polling: others);
        await Waiting.Until(() => Members(others[0]).Length == 2);

        Assert.Equal(Ids(others), Members(others[1]));
        foreach (Game other in others)
        {
            JsonElement left = Assert.Single(SocialHarness.Named(await _host.Received(other.Bearer), PartyPlayerLeaveNotification.Discriminator));
            Assert.Equal(gone.UserId, left.GetProperty("leavingTenancyUserId").GetInt64());
            Assert.False((await Presence(other, gone)).GetProperty("isOnline").GetBoolean());
        }

        await StartRaid(others);
        Assert.Equal(Ids(others), _host.Raid.LastRequest!.PartyMemberIds);
    }

    [Fact]
    public async Task A_leader_whose_game_is_gone_hands_the_party_to_the_next_member()
    {
        Game[] party = await Party(3);
        await StartRaid(party);
        await Pass(s_heartbeatInterval, polling: party);

        await Pass(s_longLoad, polling: party[1..2], loading: party[2..]);
        await Waiting.Until(() => Members(party[1]).Length == 2);

        Assert.Equal(party[1].UserId, PartyOf(party[2])!.Leader);
        Assert.Equal(Ids(party[1..]), Members(party[2]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task A_player_who_restarts_the_game_leaves_the_party_but_not_the_raid_and_can_be_invited_again(int restarting)
    {
        Game[] party = await Party(3);
        string partyId = PartyOf(party[0])!.PartyId;
        await StartRaid(party);
        await Pass(s_heartbeatInterval, polling: party);
        Game restarted = party[restarting];
        Game[] others = [.. party.Except([restarted])];
        string raid = await RaidOf(restarted);

        await Pass(s_heartbeatInterval, polling: others);
        JsonElement created = await HostHarness.Json(await Post(restarted, "/v1/shared/social/party/v2/create", new { }));

        Assert.NotEqual(partyId, created.GetProperty("party").GetProperty("party_id").GetString());
        Assert.Equal([restarted.UserId], Members(restarted));
        Assert.Equal(Ids(others), Members(others[0]));
        foreach (Game game in party)
        {
            Assert.Equal(raid, await RaidOf(game));
        }

        await Join(others[0], restarted, partyId);
        await Pass(s_longLoad, polling: others, loading: [restarted]);
        Assert.Equal([.. Ids(others), restarted.UserId], Members(restarted));
    }

    [Fact]
    public async Task Members_who_trade_stay_in_the_party_and_can_invite_each_other_again_and_again()
    {
        Game[] party = await Party(2);
        foreach (Game game in party)
        {
            _host.Players.Find(game.UserId)!.Inventory.AddItem(ItemTechnicalNames.Coins, _clock.GetUtcNow(), 30);
        }

        for (int round = 0; round < 3; round++)
        {
            foreach (Game game in party)
            {
                Assert.Equal(HttpStatusCode.OK, await Trade(game, times: 1));
                Assert.Equal(HttpStatusCode.BadRequest, await Trade(game, times: 100));
            }

            await Pass(s_heartbeatInterval, polling: party);
            Assert.Equal(Ids(party), Members(party[0]));

            (Game inviting, Game invited) = (party[1], party[0]);
            Assert.Equal(HttpStatusCode.OK, (await Post(invited, "/v1/shared/social/party/leave", new { })).StatusCode);
            await Join(inviting, invited, PartyOf(inviting)!.PartyId);
            party = [inviting, invited];
            Assert.Equal(Ids(party), Members(invited));
        }
    }

    [Fact]
    public async Task A_member_who_is_ready_long_before_the_others_waits_for_them()
    {
        Game[] party = await Party(3);
        Game early = party[1];
        Game late = party[2];
        await SetReady(late, ready: false);
        await SetReady(party[0], ready: true);

        await Pass(TimeSpan.FromMinutes(10), polling: party);
        HttpResponseMessage byEarly = await Post(early, "/v1/shared/match/start", new { matchmakingScenario = "TheDam" });
        HttpResponseMessage byLeader = await Post(party[0], "/v1/shared/match/start", new { matchmakingScenario = "TheDam" });

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (byEarly.StatusCode, byLeader.StatusCode));
        Assert.Equal(Ids(party), Members(early));
        Assert.Null(_host.Raid.LastRequest);

        await SetReady(late, ready: true);
        await StartRaid(party);
        Assert.Equal(Ids(party), _host.Raid.LastRequest!.PartyMemberIds);
    }

    private async Task<HttpStatusCode> Trade(Game game, int times) =>
        (await Post(game, ProgressionPaths.BatchOperation, new
        {
            requestId = Guid.NewGuid().ToString(),
            operations = new[] { new { discriminator = "acceptOffer", offerId = SyntheticHost.OfferId, times, payment = Array.Empty<object>() } },
        })).StatusCode;

    private async Task SetReady(Game game, bool ready) =>
        Assert.Equal(HttpStatusCode.OK, (await Post(game, "/v1/shared/social/party/set-ready-for-matchmaking", new { is_ready = ready })).StatusCode);

    // A party of that many players, the tester leading it, everyone ready.
    private async Task<Game[]> Party(int size)
    {
        List<Game> party = [new(TestDatabase.UserId, await _host.SignIn())];
        JsonElement created = await HostHarness.Json(await Post(party[0], "/v1/shared/social/party/v2/create", new { }));
        string partyId = created.GetProperty("party").GetProperty("party_id").GetString()!;
        while (party.Count < size)
        {
            (Account account, string bearer) = await _host.CreateAccount($"member{party.Count}");
            Game member = new(account.UserId, bearer);
            await Join(party[0], member, partyId);
            await SetReady(member, ready: true);
            party.Add(member);
        }

        return [.. party];
    }

    private async Task Join(Game leader, Game member, string partyId)
    {
        Assert.Equal(HttpStatusCode.OK, (await Post(leader, "/v1/shared/social/party/invite", new { target_tenancy_user_id = member.UserId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(member, "/v1/shared/social/party/v2/join", new { party_id = partyId })).StatusCode);
    }

    private async Task StartRaid(Game[] party)
    {
        string ticket = await _host.StartMatch(party[0].Bearer);
        foreach (Game member in party[1..])
        {
            Assert.Equal(HttpStatusCode.OK, (await Post(member, "/v1/shared/match/confirmPartyMatch", new { ticketId = ticket })).StatusCode);
        }

        foreach (Game member in party)
        {
            JsonElement status = await HostHarness.Json(await Post(member, "/v1/shared/match/status", new { ticketId = ticket }));
            Assert.Equal("COMPLETED", status.GetProperty("matchState").GetString());
        }
    }

    // The raid a game that starts now is offered to go back to.
    private async Task<string> RaidOf(Game game)
    {
        JsonElement activity = await HostHarness.Json(await Post(game, "/v1/shared/player/activity", new { }));
        Assert.Equal("IN_MATCH", activity.GetProperty("currentState").GetString());
        Assert.True(activity.GetProperty("scenarioMetadata").GetProperty("allowReconnects").GetBoolean());
        string matchId = activity.GetProperty("match_id").GetString()!;
        JsonElement server = await HostHarness.Json(await Post(game, "/v1/shared/gameserver/status", new { matchId }));
        Assert.Equal("AVAILABLE", server.GetProperty("state").GetString());
        return matchId;
    }

    // Lets time pass: every game named sends its heartbeats, and those that are not loading a map poll too. The others are gone.
    private async Task Pass(TimeSpan duration, Game[] polling, Game[]? loading = null)
    {
        for (TimeSpan passed = TimeSpan.Zero; passed < duration; passed += s_heartbeatInterval)
        {
            _clock.Advance(s_heartbeatInterval);
            foreach (Game game in polling.Concat(loading ?? []))
            {
                Assert.Equal(HttpStatusCode.OK, (await Post(game, "/v1/shared/heartbeat", new { })).StatusCode);
            }

            foreach (Game game in polling)
            {
                _ = await _host.Received(game.Bearer);
            }
        }
    }

    private async Task ShowAll(Game[] games, string richPresence)
    {
        foreach (Game game in games)
        {
            Assert.Equal(HttpStatusCode.OK,
                (await Post(game, "/v1/shared/social/presence/set-rich-presence", new { richPresence, platform = "PC" })).StatusCode);
        }
    }

    private async Task<JsonElement> Presence(Game asking, Game about)
    {
        JsonElement reply = await HostHarness.Json(await Post(asking, "/v1/shared/social/presence/get-rich-presence", new { tenancyUserIds = new[] { about.UserId } }));
        return Assert.Single(reply.GetProperty("usersRichPresence").EnumerateArray());
    }

    private Task<HttpResponseMessage> Post(Game game, string path, object body) => _host.Post(path, body, game.Bearer);

    private PartyRoster? PartyOf(Game game) => _host.Players.Find(game.UserId)!.Party.Roster;

    private long[] Members(Game game) => [.. PartyOf(game)!.Members.Select(member => member.UserId)];

    private static long[] Ids(Game[] games) => [.. games.Select(game => game.UserId)];

    // One player's running game.
    private sealed record Game(long UserId, string Bearer);
}
