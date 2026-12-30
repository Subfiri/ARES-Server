using System.Globalization;
using System.Net;
using System.Text.Json;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

public sealed class FriendRequestTests : IAsyncLifetime
{
    private const string FriendName = "friend";

    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private Account Tester => new AccountDirectory(_host.Database.Store, TimeProvider.System).Find(TestDatabase.UserId)!;

    [Fact]
    public async Task A_request_is_pending_until_the_other_player_asks_back()
    {
        (Account friend, string friendBearer) = await _host.CreateAccount(FriendName);
        Task<HttpResponseMessage> friendPoll = await _host.Connect(friendBearer, friend.UserId);
        string testerBearer = await _host.SignIn();
        _ = await _host.Connect(testerBearer, TestDatabase.UserId);

        HttpResponseMessage asked = await _host.Post("/v1/shared/social/friends/request-friendship", new { toTenancyUserExternalId = friend.UserId });
        JsonElement incoming = Assert.Single(SocialHarness.Named(await (await friendPoll).Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            "socialFriendListUpdateNotification"));

        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        JsonElement askedReply = await HostHarness.Json(asked);
        Assert.False(askedReply.GetProperty("is_mutual").GetBoolean());
        Assert.Equal(friend.UserId, askedReply.GetProperty("profile").GetProperty("tenancyUserId").GetInt64());
        Assert.Equal("NON_MUTUAL_INCOMING", incoming.GetProperty("info").GetProperty("type").GetString());
        Assert.Equal(Tester.Record.EmbarkUserId, incoming.GetProperty("friendId").GetInt64());
        Assert.Equal(friend.Record.EmbarkUserId, incoming.GetProperty("embarkId").GetInt64());
        Assert.Equal("NON_MUTUAL_OUTGOING", await FriendshipType(null));
        Assert.Equal("NON_MUTUAL_INCOMING", await FriendshipType(friendBearer));
        Assert.Equal(HttpStatusCode.OK, (await _host.Post("/v1/shared/social/friends/request-friendship", new { toTenancyUserExternalId = friend.UserId })).StatusCode);
        Assert.Equal("NON_MUTUAL_OUTGOING", await FriendshipType(null));

        string[] beforeAccept = await FriendListUpdates(testerBearer, 1);
        HttpResponseMessage accepted = await _host.Post("/v1/shared/social/friends/request-friendship",
            new { target_tenancy_user_id = TestDatabase.UserId }, friendBearer);

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        JsonElement acceptedReply = await HostHarness.Json(accepted);
        Assert.True(acceptedReply.GetProperty("is_mutual").GetBoolean());
        Assert.Equal(TestDatabase.UserId, acceptedReply.GetProperty("profile").GetProperty("tenancyUserId").GetInt64());
        Assert.Equal("MUTUAL", await FriendshipType(null));
        Assert.Equal("MUTUAL", await FriendshipType(friendBearer));
        // Both players hear about every change.
        Assert.Equal(["NON_MUTUAL_OUTGOING"], beforeAccept);
        Assert.Equal(["NON_MUTUAL_OUTGOING", "MUTUAL"], await FriendListUpdates(testerBearer, 2));
        Assert.Equal(["NON_MUTUAL_INCOMING", "MUTUAL"], await FriendListUpdates(friendBearer, 2));
    }

    [Fact]
    public async Task Deleting_a_friendship_ends_it_for_both_players()
    {
        (Account friend, string friendBearer) = await _host.CreateAccount(FriendName);
        await _host.Post("/v1/shared/social/friends/request-friendship", new { toTenancyUserExternalId = friend.UserId });

        HttpResponseMessage declined = await _host.Post("/v1/shared/social/friends/delete-friendship",
            new { tenancyUserId = TestDatabase.UserId.ToString(CultureInfo.InvariantCulture) }, friendBearer);

        Assert.Equal(HttpStatusCode.OK, declined.StatusCode);
        Assert.Empty((await _host.GetJson("/v1/shared/social/friends/get-friends")).GetProperty("friends").EnumerateArray());

        Assert.True(_host.Social.AddFriends(Tester, friend));
        Assert.Equal(HttpStatusCode.OK, (await _host.Post("/v1/shared/social/friends/delete-friendship", new { otherTenancyUserId = friend.UserId })).StatusCode);
        Assert.Empty((await HostHarness.Json(await _host.Get("/v1/shared/social/friends/get-friends", friendBearer))).GetProperty("friends").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await _host.Post("/v1/shared/social/friends/delete-friendship", new { note = "none" })).StatusCode);
    }

    [Fact]
    public async Task Blocking_ends_the_friendship_and_refuses_requests_until_unblocked()
    {
        (Account friend, string friendBearer) = await _host.CreateAccount(FriendName);
        await _host.Post("/v1/shared/social/friends/request-friendship", new { toTenancyUserExternalId = TestDatabase.UserId }, friendBearer);
        await _host.Post("/v1/shared/social/friends/request-friendship", new { toTenancyUserExternalId = friend.UserId });

        HttpResponseMessage blocked = await _host.Post("/v1/shared/social/block-players/block-player",
            new { embarkUserId = friend.Record.EmbarkUserId, playerId = friend.UserId });
        JsonElement list = await _host.GetJson("/v1/shared/social/block-players/blocked-players");

        Assert.Equal(HttpStatusCode.OK, blocked.StatusCode);
        Assert.Empty((await _host.GetJson("/v1/shared/social/friends/get-friends")).GetProperty("friends").EnumerateArray());
        Assert.Equal(friend.UserId, Assert.Single(list.GetProperty("playerIds").EnumerateArray()).GetInt64());
        Assert.Equal(FriendName, Assert.Single(list.GetProperty("profiles").EnumerateArray()).GetProperty("displayName").GetProperty("name").GetString());
        Assert.True(list.GetProperty("maxNumBlockedUsers").GetInt32() > 0);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _host.Post("/v1/shared/social/friends/request-friendship", new { toTenancyUserExternalId = TestDatabase.UserId }, friendBearer)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await _host.Post("/v1/shared/social/party/invite", new { target_tenancy_user_id = TestDatabase.UserId }, friendBearer)).StatusCode);

        HttpResponseMessage unblocked = await _host.Post("/v1/shared/social/block-players/unblock-player", new { embarkUserId = friend.Record.EmbarkUserId });

        Assert.Equal(HttpStatusCode.OK, unblocked.StatusCode);
        Assert.Empty((await _host.GetJson("/v1/shared/social/block-players/blocked-players")).GetProperty("playerIds").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK,
            (await _host.Post("/v1/shared/social/friends/request-friendship", new { toTenancyUserExternalId = TestDatabase.UserId }, friendBearer)).StatusCode);
    }

    [Fact]
    public async Task A_display_name_finds_the_account_profile()
    {
        (Account friend, _) = await _host.CreateAccount(FriendName);

        JsonElement byTag = await HostHarness.Json(await _host.Post("/v1/shared/profile/by-displayname", new { displayName = "FRIEND#0001" }));
        JsonElement byParts = await HostHarness.Json(await _host.Post("/v1/shared/profile/by-displayname", new { name = FriendName, discriminator = "0001" }));

        Assert.Equal(friend.UserId, byTag.GetProperty("tenancyUserId").GetInt64());
        Assert.Equal(friend.UserId, byTag.GetProperty("profile").GetProperty("tenancyUserId").GetInt64());
        Assert.Equal("0", byTag.GetProperty("thirdPartyUserId").GetString());
        Assert.Equal(friend.UserId, byParts.GetProperty("tenancyUserId").GetInt64());
        Assert.Equal(HttpStatusCode.NotFound, (await _host.Post("/v1/shared/profile/by-displayname", new { displayName = "friend#0002" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _host.Post("/v1/shared/profile/by-displayname", new { displayName = "nobody#0001" })).StatusCode);
    }

    [Fact]
    public async Task A_decline_notifies_both_players_about_each_other()
    {
        (Account friend, string friendBearer) = await _host.CreateAccount(FriendName);
        _ = await _host.Connect(friendBearer, friend.UserId);
        string testerBearer = await _host.SignIn();
        _ = await _host.Connect(testerBearer, TestDatabase.UserId);
        _ = _host.Social.RequestFriends(Tester, friend);

        ServiceReply reply = _host.Social.DeleteFriendship(friend, new DeleteFriendshipRequest(JsonSerializer.SerializeToElement(Tester.UserId)));
        JsonElement requesterSees = (await FriendListPayloads(testerBearer, 2))[^1];
        JsonElement declinerSees = (await FriendListPayloads(friendBearer, 2))[^1];

        Assert.Equal(200, reply.StatusCode);
        Assert.Equal("FriendListUpdate_REMOVED", requesterSees.GetProperty("type").GetString());
        Assert.Equal("NON_MUTUAL_OUTGOING", requesterSees.GetProperty("info").GetProperty("type").GetString());
        Assert.Equal(friend.Record.EmbarkUserId, requesterSees.GetProperty("friendId").GetInt64());
        Assert.Equal(Tester.Record.EmbarkUserId, requesterSees.GetProperty("embarkId").GetInt64());
        Assert.Equal("FriendListUpdate_REMOVED", declinerSees.GetProperty("type").GetString());
        Assert.Equal("NON_MUTUAL_INCOMING", declinerSees.GetProperty("info").GetProperty("type").GetString());
        Assert.Equal(Tester.Record.EmbarkUserId, declinerSees.GetProperty("friendId").GetInt64());
    }

    // The friendship types of the player's friend-list notifications, once there are at least <paramref name="count"/>.
    private async Task<string[]> FriendListUpdates(string bearer, int count) =>
        [.. (await FriendListPayloads(bearer, count)).Select(update => update.GetProperty("info").GetProperty("type").GetString()!)];

    // The player's friend-list notifications, once there are at least <paramref name="count"/>.
    private async Task<JsonElement[]> FriendListPayloads(string bearer, int count)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Waiting.Limit);
        while (true)
        {
            JsonElement[] updates = [.. SocialHarness.Named(await _host.Received(bearer), "socialFriendListUpdateNotification")];
            if (updates.Length >= count)
            {
                return updates;
            }

            await Task.Delay(50, timeout.Token);
        }
    }

    // The type of the single friendship the player lists; the tester when no bearer is given.
    private async Task<string> FriendshipType(string? bearer)
    {
        JsonElement friends = bearer is null
            ? await _host.GetJson("/v1/shared/social/friends/get-friends")
            : await HostHarness.Json(await _host.Get("/v1/shared/social/friends/get-friends", bearer));
        return Assert.Single(friends.GetProperty("friends").EnumerateArray()).GetProperty("friendship_type").GetString()!;
    }
}
