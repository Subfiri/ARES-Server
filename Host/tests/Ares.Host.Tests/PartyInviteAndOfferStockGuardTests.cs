using Ares.Common.Logging;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Social;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Profiles;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

/// <summary>
/// Synthetic unit tests for <see cref="PartyDirectory"/> invite validation/revocation guards
/// and <see cref="OfferStock.Buy"/> non-positive purchase quantity rejection.
/// </summary>
public sealed class PartyInviteAndOfferStockGuardTests
{
    private static readonly JsonEventLog s_log = new(TextWriter.Null);

    [Theory]
    [InlineData(0)]
    [InlineData(-42)]
    public void Invite_rejects_non_positive_invitee_ids(long invalidId)
    {
        PartyDirectory parties = new(maxPartySize: 3, s_log);
        PartyIdentity leader = Identity(10);

        ServiceReply reply = parties.Invite(leader, invalidId, null);

        Assert.Equal(400, reply.StatusCode);
        Assert.Equal("invalid_local_player_id", Assert.IsType<ErrorResponse>(reply.Body).Error);
    }

    [Fact]
    public void Leaving_member_revokes_pending_invites_they_sent()
    {
        PartyDirectory parties = new(maxPartySize: 3, s_log);
        PartyIdentity leader = Identity(1);
        PartyIdentity member = Identity(2);
        PartyIdentity outsider = Identity(3);
        string partyId = parties.Get(leader).Party.PartyId;
        Assert.Equal(200, parties.Invite(leader, member.UserId, member.Notifications).StatusCode);
        Assert.Equal(200, parties.Join(member, JoinRequest(partyId)).StatusCode);
        Assert.Equal(200, parties.Invite(member, outsider.UserId, outsider.Notifications).StatusCode);

        _ = parties.Leave(member);
        ServiceReply join = parties.Join(outsider, JoinRequest(partyId));

        Assert.Equal(403, join.StatusCode);
        Assert.Equal("local_party_invite_required", Assert.IsType<ErrorResponse>(join.Body).Error);
    }

    [Fact]
    public void Kicked_member_revokes_pending_invites_they_sent()
    {
        PartyDirectory parties = new(maxPartySize: 3, s_log);
        PartyIdentity leader = Identity(1);
        PartyIdentity member = Identity(2);
        PartyIdentity outsider = Identity(3);
        string partyId = parties.Get(leader).Party.PartyId;
        Assert.Equal(200, parties.Invite(leader, member.UserId, member.Notifications).StatusCode);
        Assert.Equal(200, parties.Join(member, JoinRequest(partyId)).StatusCode);
        Assert.Equal(200, parties.Invite(member, outsider.UserId, outsider.Notifications).StatusCode);

        Assert.Equal(200, parties.Kick(leader, member.UserId).StatusCode);
        ServiceReply join = parties.Join(outsider, JoinRequest(partyId));

        Assert.Equal(403, join.StatusCode);
        Assert.Equal("local_party_invite_required", Assert.IsType<ErrorResponse>(join.Body).Error);
    }

    [Fact]
    public void Forgetting_invited_account_clears_pending_invite()
    {
        PartyDirectory parties = new(maxPartySize: 3, s_log);
        PartyIdentity leader = Identity(1);
        PartyIdentity outsider = Identity(3);
        string partyId = parties.Get(leader).Party.PartyId;
        Assert.Equal(200, parties.Invite(leader, outsider.UserId, outsider.Notifications).StatusCode);

        parties.Forget(outsider.UserId);
        ServiceReply join = parties.Join(outsider, JoinRequest(partyId));

        Assert.Equal(403, join.StatusCode);
        Assert.Equal("local_party_invite_required", Assert.IsType<ErrorResponse>(join.Body).Error);
    }

    [Fact]
    public void Leaving_member_does_not_revoke_other_members_pending_invites()
    {
        PartyDirectory parties = new(maxPartySize: 3, s_log);
        PartyIdentity leader = Identity(1);
        PartyIdentity member = Identity(2);
        PartyIdentity outsider = Identity(3);
        string partyId = parties.Get(leader).Party.PartyId;
        Assert.Equal(200, parties.Invite(leader, member.UserId, member.Notifications).StatusCode);
        Assert.Equal(200, parties.Join(member, JoinRequest(partyId)).StatusCode);
        Assert.Equal(200, parties.Invite(leader, outsider.UserId, outsider.Notifications).StatusCode);

        _ = parties.Leave(member);
        ServiceReply join = parties.Join(outsider, JoinRequest(partyId));

        Assert.Equal(200, join.StatusCode);
        Assert.Equal([1L, 3L], parties.RosterOf(outsider.UserId)!.Members.Select(m => m.UserId));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void OfferStock_Buy_rejects_non_positive_times(long invalidTimes)
    {
        OfferDescription offer = LimitedOffer(maxAmount: 5, refreshInterval: 3600);
        PlayerOfferTransaction[] existing = [new PlayerOfferTransaction(offer.OfferId, 0, 2)];

        IReadOnlyList<PlayerOfferTransaction>? result = OfferStock.Buy(existing, offer, invalidTimes, now: 100);

        Assert.Null(result);
    }

    [Fact]
    public void OfferStock_Buy_accepts_up_to_limit_and_refuses_excess()
    {
        OfferDescription offer = LimitedOffer(maxAmount: 3, refreshInterval: 3600);

        IReadOnlyList<PlayerOfferTransaction>? first = OfferStock.Buy([], offer, 2, now: 100);
        Assert.NotNull(first);
        Assert.Equal(2, Assert.Single(first).Amount);
        Assert.Null(OfferStock.Buy(first, offer, 2, now: 100));

        IReadOnlyList<PlayerOfferTransaction>? filled = OfferStock.Buy(first, offer, 1, now: 100);
        Assert.NotNull(filled);
        Assert.Equal(3, Assert.Single(filled).Amount);
    }

    private static JoinPartyRequest JoinRequest(string partyId) => new(partyId, null, null, null, null, null, null);

    private static PartyIdentity Identity(long userId)
    {
        EmbarkProfile profile = new(userId, userId + 100, 0, new DisplayName("player" + userId, "0001"), 0, "", true, 0, "0", "player" + userId, "3",
            "2000-01-01", "SE", false, true);
        return new PartyIdentity(userId, profile, new NotificationStream(s_log, TimeProvider.System, TimeSpan.FromSeconds(30)));
    }

    private static OfferDescription LimitedOffer(long maxAmount, long refreshInterval) =>
        new(999, "NPC", "Limited", "", 1, 0, true, [],
            new OfferCostPackage([]),
            new ItemAmountsOfferCost([]),
            new OfferRewardPackage([]),
            1, OfferDescription.NoDate, OfferDescription.NoDate, new OfferLimit(refreshInterval, maxAmount));
}
