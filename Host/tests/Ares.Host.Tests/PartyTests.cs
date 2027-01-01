using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Social;

namespace Ares.Host.Tests;

public sealed class PartyTests : IAsyncLifetime
{
    private const string LeaderSecret = "leader-platform-secret-0123";
    private const string MemberSecret = "member-platform-secret-4567";

    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task An_invited_player_joins_and_both_see_a_two_member_party_without_each_others_platform_data()
    {
        (Account member, string memberBearer, string partyId) = await InvitedMember();

        JsonElement joined = await HostHarness.Json(await _host.Post("/v1/shared/social/party/v2/join",
            new { party_id = partyId, can_user_cross_play = true, crossplay = "ALL", platform_session_id = MemberSecret, join_secret = "", language = "en" },
            memberBearer));
        await _host.Post("/v1/shared/social/party/v2/update-party-member-data",
            new { party_id = partyId, updated_member_tenancy_user_id = member.UserId, platform_session_id = MemberSecret, crossplay_enabled = true }, memberBearer);
        await _host.Post("/v1/shared/social/party/update-party-data",
            new { partyId, platformSessions = new[] { LeaderSecret }, privacySettings = new { partyPrivacy = "OPEN", invitePermission = "ANY_MEMBER" } });
        JsonElement leaderView = await _host.GetJson("/v1/shared/social/party/get");
        string leaderReceived = await _host.Received(null);
        string memberReceived = await _host.Received(memberBearer);

        Assert.Equal(partyId, joined.GetProperty("party").GetProperty("party_id").GetString());
        Assert.Equal(TestDatabase.UserId, joined.GetProperty("party").GetProperty("leader_tenancy_user_id").GetInt64());
        Assert.Equal(2, joined.GetProperty("party").GetProperty("party_members").GetArrayLength());
        Assert.Equal(2, joined.GetProperty("members_data").GetArrayLength());
        Assert.Equal(3, joined.GetProperty("max_party_size").GetInt32());
        long[] members = [.. leaderView.GetProperty("party").GetProperty("party_members").EnumerateArray()
            .Select(item => item.GetProperty("profile").GetProperty("tenancyUserId").GetInt64())];
        Assert.Equal([TestDatabase.UserId, member.UserId], members);
        Assert.Equal("OPEN", leaderView.GetProperty("party").GetProperty("party_privacy").GetString());

        JsonElement join = Assert.Single(SocialHarness.Named(leaderReceived, "partyPlayerJoinNotification"));
        Assert.Equal(member.UserId, join.GetProperty("joinedTenancyUserId").GetInt64());
        Assert.Equal("0", join.GetProperty("memberProfile").GetProperty("thirdPartyUserId").GetString());
        Assert.Equal(2, SocialHarness.Named(leaderReceived, "socialPartyArrangeNotification")[^1].GetProperty("party_members_ids").GetArrayLength());
        Assert.Equal(2, SocialHarness.Named(memberReceived, "socialPartyArrangeNotification")[^1].GetProperty("party_members_ids").GetArrayLength());
        JsonElement memberData = Assert.Single(SocialHarness.Named(leaderReceived, "socialUpdatePartyMemberDataNotification"));
        Assert.Equal(member.UserId, memberData.GetProperty("updatedMemberTenancyUserId").GetInt64());
        Assert.Equal("", memberData.GetProperty("platformSessionId").GetString());
        Assert.Single(SocialHarness.Named(memberReceived, "socialUpdatePartyDataNotification"));
        PartyRoster leaderRoster = _host.Players.Find(TestDatabase.UserId)!.Party.Roster!;
        PartyRoster memberRoster = _host.Players.Find(member.UserId)!.Party.Roster!;
        Assert.Equal((partyId, TestDatabase.UserId), (memberRoster.PartyId, memberRoster.Leader));
        Assert.Equal(leaderRoster.Members, memberRoster.Members);
        Assert.Equal([TestDatabase.UserId, member.UserId], memberRoster.Members.Select(item => item.UserId));

        Assert.DoesNotContain(MemberSecret, leaderReceived, StringComparison.Ordinal);
        Assert.DoesNotContain(MemberSecret, leaderView.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(LeaderSecret, memberReceived, StringComparison.Ordinal);
        Assert.DoesNotContain(LeaderSecret, joined.GetRawText(), StringComparison.Ordinal);
        Assert.Contains(MemberSecret, joined.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, 3, false)]
    [InlineData(2, 2, false)]
    [InlineData(3, 3, false)]
    [InlineData(10, 3, true)]
    public async Task A_party_never_holds_more_players_than_a_raid_takes_as_a_squad(int? setting, int expected, bool reported)
    {
        _host.PartyMaxSize = setting;
        await _host.RestartAsync();

        JsonElement created = await HostHarness.Json(await _host.Post("/v1/shared/social/party/v2/create", new { }));

        Assert.Equal(expected, created.GetProperty("max_party_size").GetInt32());
        Assert.Equal(reported, _host.Log.Contains("party-max-size", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_leader_kicks_a_member_who_gets_a_party_of_their_own()
    {
        (Account member, string memberBearer, string partyId) = await InvitedMember();
        await _host.Post("/v1/shared/social/party/v2/join", new { party_id = partyId }, memberBearer);

        HttpResponseMessage refused = await _host.Post("/v1/shared/social/party/kick", new { target_tenancy_user_id = TestDatabase.UserId }, memberBearer);
        HttpResponseMessage kicked = await _host.Post("/v1/shared/social/party/kick", new { target_tenancy_user_id = member.UserId });
        JsonElement memberView = await HostHarness.Json(await _host.Get("/v1/shared/social/party/get", memberBearer));
        JsonElement leaderView = await _host.GetJson("/v1/shared/social/party/get");

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpStatusCode.OK, kicked.StatusCode);
        Assert.Equal(member.UserId, Assert.Single(SocialHarness.Named(await _host.Received(memberBearer), "partyPlayerKickNotification"))
            .GetProperty("kickedTenancyUserId").GetInt64());
        Assert.Single(SocialHarness.Named(await _host.Received(null), "partyPlayerKickNotification"));
        Assert.NotEqual(partyId, memberView.GetProperty("party").GetProperty("party_id").GetString());
        Assert.Equal(member.UserId, memberView.GetProperty("party").GetProperty("leader_tenancy_user_id").GetInt64());
        Assert.Equal(1, leaderView.GetProperty("party").GetProperty("party_members").GetArrayLength());
        Assert.Equal(partyId, leaderView.GetProperty("party").GetProperty("party_id").GetString());
    }

    [Fact]
    public async Task A_leaving_leader_hands_the_party_to_the_next_member()
    {
        (Account member, string memberBearer, string partyId) = await InvitedMember();
        await _host.Post("/v1/shared/social/party/v2/join", new { party_id = partyId }, memberBearer);

        JsonElement left = await HostHarness.Json(await _host.Post("/v1/shared/social/party/leave", new { }));
        JsonElement memberView = await HostHarness.Json(await _host.Get("/v1/shared/social/party/get", memberBearer));
        JsonElement leave = Assert.Single(SocialHarness.Named(await _host.Received(memberBearer), "partyPlayerLeaveNotification"));

        Assert.NotEqual(partyId, left.GetProperty("party").GetProperty("party_id").GetString());
        Assert.Equal(TestDatabase.UserId, left.GetProperty("party").GetProperty("leader_tenancy_user_id").GetInt64());
        Assert.Equal(partyId, memberView.GetProperty("party").GetProperty("party_id").GetString());
        Assert.Equal(member.UserId, memberView.GetProperty("party").GetProperty("leader_tenancy_user_id").GetInt64());
        Assert.Equal(1, memberView.GetProperty("party").GetProperty("party_members").GetArrayLength());
        Assert.Equal(TestDatabase.UserId, leave.GetProperty("leavingTenancyUserId").GetInt64());
        Assert.Equal(member.UserId, leave.GetProperty("partyLeaderTenancyUserId").GetInt64());
        Assert.Contains($"\"left\":{TestDatabase.UserId},\"reason\":\"asked\"", _host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_log_tells_that_a_member_left_for_another_party()
    {
        (Account member, string memberBearer, string partyId) = await InvitedMember();
        await _host.Post("/v1/shared/social/party/v2/join", new { party_id = partyId }, memberBearer);
        (_, string otherBearer) = await _host.CreateAccount("other");
        string otherParty = await CreateParty(otherBearer);
        await _host.Post("/v1/shared/social/party/invite", new { target_tenancy_user_id = member.UserId }, otherBearer);

        HttpResponseMessage joined = await _host.Post("/v1/shared/social/party/v2/join", new { party_id = otherParty }, memberBearer);

        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.Contains($"\"local_party\":\"{partyId}\",\"left\":{member.UserId},\"reason\":\"joined_another\"", _host.Log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task A_player_who_signs_in_again_has_left_the_party_and_either_side_can_invite_the_other(bool leaderReturns, bool returningInvites)
    {
        (Account member, string memberBearer, string partyId) = await InvitedMember();
        await _host.Post("/v1/shared/social/party/v2/join", new { party_id = partyId }, memberBearer);
        (long UserId, string? Bearer) returning = leaderReturns ? (TestDatabase.UserId, null) : (member.UserId, memberBearer);
        (long UserId, string? Bearer) staying = leaderReturns ? (member.UserId, memberBearer) : (TestDatabase.UserId, null);

        string newParty = await CreateParty(returning.Bearer);
        Assert.NotEmpty(SocialHarness.Named(await _host.Received(returning.Bearer), "socialPartyArrangeNotification"));
        PartyRoster left = _host.Players.Find(staying.UserId)!.Party.Roster!;
        JsonElement leave = Assert.Single(SocialHarness.Named(await _host.Received(staying.Bearer), "partyPlayerLeaveNotification"));
        ((long UserId, string? Bearer) inviter, (long UserId, string? Bearer) invitee) = returningInvites ? (returning, staying) : (staying, returning);
        string joinedParty = returningInvites ? newParty : partyId;
        await _host.Post("/v1/shared/social/party/invite", new { target_tenancy_user_id = invitee.UserId }, inviter.Bearer);
        JsonElement[] invitations = SocialHarness.Named(await _host.Received(invitee.Bearer), "socialPartyInvitationNotification");
        HttpResponseMessage joined = await _host.Post("/v1/shared/social/party/v2/join", new { party_id = joinedParty }, invitee.Bearer);

        Assert.NotEqual(partyId, newParty);
        Assert.Equal((partyId, staying.UserId), (left.PartyId, left.Leader));
        Assert.Equal([staying.UserId], left.Members.Select(item => item.UserId));
        Assert.Equal(returning.UserId, leave.GetProperty("leavingTenancyUserId").GetInt64());
        Assert.Contains($"\"left\":{returning.UserId},\"reason\":\"signed_in_again\"", _host.Log, StringComparison.Ordinal);
        Assert.Equal(joinedParty, invitations[^1].GetProperty("partyId").GetString());
        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.Equal([inviter.UserId, invitee.UserId], _host.Players.Find(inviter.UserId)!.Party.Roster!.Members.Select(item => item.UserId));
    }

    [Fact]
    public async Task After_a_Host_restart_party_get_replaces_the_stale_party()
    {
        string partyId = await CreateParty(null);
        await _host.RestartAsync();

        HttpResponseMessage stale = await _host.Post("/v1/shared/social/party/set-ready-for-matchmaking", new { is_ready = true });
        HttpResponseMessage staleAttributes = await Patch("/v1/shared/social/party/v2/update-party-attributes", new { party_id = "stale", attributes = new { } });
        JsonElement current = await _host.GetJson("/v1/shared/social/party/get");
        HttpResponseMessage updated = await Patch("/v1/shared/social/party/v2/update-party-attributes",
            new { party_id = current.GetProperty("party").GetProperty("party_id").GetString(), attributes = new { destination = "dam" } });

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, staleAttributes.StatusCode);
        Assert.NotEqual(partyId, current.GetProperty("party").GetProperty("party_id").GetString());
        Assert.Equal(TestDatabase.UserId, current.GetProperty("party").GetProperty("leader_tenancy_user_id").GetInt64());
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
    }

    [Fact]
    public async Task A_game_that_keeps_running_while_Host_restarts_gets_the_next_invitation()
    {
        (Account member, string memberBearer, string partyId) = await InvitedMember();
        await _host.Post("/v1/shared/social/party/v2/join", new { party_id = partyId }, memberBearer);
        string cursor = (await Poll("0")).GetProperty("nextFromNotificationId").GetString()!;
        await _host.RestartAsync();

        string newParty = (await _host.GetJson("/v1/shared/social/party/get")).GetProperty("party").GetProperty("party_id").GetString()!;
        _ = await _host.Connect(memberBearer, member.UserId);
        HttpResponseMessage invited = await _host.Post("/v1/shared/social/party/invite", new { target_tenancy_user_id = member.UserId });
        JsonElement polled = await Poll(cursor);

        Assert.Equal(HttpStatusCode.OK, invited.StatusCode);
        JsonElement invitation = Assert.Single(SocialHarness.Named(polled.GetRawText(), "socialPartyInvitationNotification"));
        Assert.Equal(newParty, invitation.GetProperty("partyId").GetString());
        return;

        async Task<JsonElement> Poll(string from) =>
            await HostHarness.Json(await _host.Post("/v1/shared/notifications", new { fromNotificationId = from }, memberBearer));
    }

    [Fact]
    public async Task Joining_needs_an_invite_unless_the_party_is_open()
    {
        (Account other, string otherBearer) = await _host.CreateAccount("other");
        string partyId = await CreateParty(null);
        await CreateParty(otherBearer);

        HttpResponseMessage uninvited = await _host.Post("/v1/shared/social/party/v2/join", new { party_id = partyId }, otherBearer);
        HttpResponseMessage unknown = await _host.Post("/v1/shared/social/party/v2/join", new { party_id = "missing" }, otherBearer);
        await _host.Post("/v1/shared/social/party/update-party-data", new { partyId, privacySettings = new { partyPrivacy = "OPEN" } });
        HttpResponseMessage open = await _host.Post("/v1/shared/social/party/v2/join", new { party_id = partyId }, otherBearer);

        Assert.Equal(HttpStatusCode.Forbidden, uninvited.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        PartyRoster roster = _host.Players.Find(other.UserId)!.Party.Roster!;
        Assert.Equal(partyId, roster.PartyId);
        Assert.Equal(TestDatabase.UserId, roster.Leader);
    }

    [Fact]
    public async Task Party_members_get_each_others_inventories_and_hear_about_loadout_changes()
    {
        (Account member, string memberBearer, string partyId) = await InvitedMember();
        await _host.Post("/v1/shared/social/party/v2/join", new { party_id = partyId }, memberBearer);
        (Account stranger, string strangerBearer) = await _host.CreateAccount("stranger");
        await CreateParty(strangerBearer);

        JsonElement listed = await HostHarness.Json(await _host.Post("/v1/pioneer/inventory/list",
            new { embarkUserIds = new[] { member.Record.EmbarkUserId, stranger.Record.EmbarkUserId } }));
        JsonElement memberOwn = await HostHarness.Json(await _host.Get("/v1/pioneer/inventory", memberBearer));
        HttpResponseMessage published = await _host.Post("/v1/pioneer/inventory/party", new { }, memberBearer);
        string leaderReceived = await _host.Received(null);
        string memberReceived = await _host.Received(memberBearer);

        JsonElement inventory = Assert.Single(listed.GetProperty("inventories").EnumerateArray());
        Assert.Equal(member.Record.EmbarkUserId, inventory.GetProperty("embarkUserId").GetInt64());
        Assert.Equal(memberOwn.GetProperty("items").GetRawText(), inventory.GetProperty("items").GetRawText());
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        JsonElement changed = Assert.Single(SocialHarness.Named(leaderReceived, "partyInventoryChangedNotification"));
        Assert.Equal(member.UserId, changed.GetProperty("tenancy_user_id").GetInt64());
        Assert.Empty(SocialHarness.Named(memberReceived, "partyInventoryChangedNotification"));
    }

    [Fact]
    public async Task A_party_id_from_an_earlier_session_is_refused_after_leaving()
    {
        string earlier = await CreateParty(null);
        await _host.RestartAsync();
        string current = (await HostHarness.Json(await _host.Post("/v1/shared/social/party/leave", new { })))
            .GetProperty("party").GetProperty("party_id").GetString()!;

        HttpResponseMessage restored = await Patch("/v1/shared/social/party/v2/update-party-attributes",
            new { party_id = earlier, tenancy_user_id = TestDatabase.UserId, attributes = new { } });

        Assert.NotEqual(earlier, current);
        Assert.Equal(HttpStatusCode.Conflict, restored.StatusCode);
    }

    // A second account invited to the tester's party while connected; returns it with the party id.
    private async Task<(Account Member, string Bearer, string PartyId)> InvitedMember()
    {
        (Account member, string memberBearer) = await _host.CreateAccount("member");
        string partyId = await CreateParty(null);
        await CreateParty(memberBearer);
        Task<HttpResponseMessage> poll = await _host.Connect(memberBearer, member.UserId);

        HttpResponseMessage invited = await _host.Post("/v1/shared/social/party/invite",
            new { target_tenancy_user_id = member.UserId, provider = "steam", platformData = LeaderSecret });
        string received = await (await poll).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        if (SocialHarness.Named(received, "socialPartyInvitationNotification").Length == 0)
        {
            received = await _host.Received(memberBearer);
        }

        Assert.Equal(HttpStatusCode.OK, invited.StatusCode);
        JsonElement invitation = Assert.Single(SocialHarness.Named(received, "socialPartyInvitationNotification"));
        Assert.Equal(partyId, invitation.GetProperty("partyId").GetString());
        Assert.Equal(TestDatabase.UserId, invitation.GetProperty("inviterProfile").GetProperty("tenancyUserId").GetInt64());
        Assert.Equal("", invitation.GetProperty("inviterPlatformData").GetString());
        Assert.DoesNotContain(LeaderSecret, received, StringComparison.Ordinal);
        return (member, memberBearer, partyId);
    }

    private async Task<HttpResponseMessage> Patch(string path, object body)
    {
        using HttpRequestMessage request = new(HttpMethod.Patch, path);
        request.Content = JsonContent.Create(body);
        return await _host.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    // Creates a party for the player (the tester when no bearer is given) and returns its id.
    private async Task<string> CreateParty(string? bearer)
    {
        HttpResponseMessage response = await _host.Post("/v1/shared/social/party/v2/create",
            new { crossplay_enabled = true, platform_session_id = bearer is null ? LeaderSecret : MemberSecret, language = "en" }, bearer);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await HostHarness.Json(response)).GetProperty("party").GetProperty("party_id").GetString()!;
    }
}
