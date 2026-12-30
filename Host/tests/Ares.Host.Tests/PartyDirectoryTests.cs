using Ares.Common.Logging;
using Ares.Host.Services;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Profiles;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

public sealed class PartyDirectoryTests
{
    private static readonly JsonEventLog s_log = new(TextWriter.Null);

    [Fact]
    public void A_full_party_refuses_invites_and_joins()
    {
        PartyDirectory parties = new(2, s_log);
        PartyIdentity leader = Identity(1);
        PartyIdentity member = Identity(2);
        PartyIdentity third = Identity(3);
        string partyId = parties.Get(leader).Party.PartyId;
        Assert.Equal(200, parties.Invite(leader, member.UserId, member.Notifications).StatusCode);
        Assert.Equal(200, parties.Join(member, JoinRequest(partyId)).StatusCode);
        Assert.Equal(200, parties.UpdatePartyData(leader, new UpdatePartyDataRequest(partyId, null, new PartyPrivacySettings(PartyPrivacies.Open, null))).StatusCode);

        ServiceReply invite = parties.Invite(member, third.UserId, third.Notifications);
        ServiceReply join = parties.Join(third, JoinRequest(partyId));

        Assert.Equal(409, invite.StatusCode);
        Assert.Equal(409, join.StatusCode);
        Assert.Equal(2, parties.RosterOf(leader.UserId)!.Members.Count);
        Assert.Null(parties.RosterOf(third.UserId));
    }

    [Fact]
    public void Members_leave_in_order_and_the_next_one_leads()
    {
        PartyDirectory parties = new(3, s_log);
        PartyIdentity[] players = [Identity(1), Identity(2), Identity(3)];
        string partyId = parties.Get(players[0]).Party.PartyId;
        foreach (PartyIdentity player in players[1..])
        {
            parties.Invite(players[0], player.UserId, player.Notifications);
            parties.Join(player, JoinRequest(partyId));
        }

        parties.Disconnect(players[0].UserId);
        PartyRoster afterLeader = parties.RosterOf(players[2].UserId)!;
        parties.Forget(players[1].UserId);
        PartyRoster afterSecond = parties.RosterOf(players[2].UserId)!;

        Assert.Equal((partyId, 2L), (afterLeader.PartyId, afterLeader.Leader));
        Assert.Equal([2L, 3L], afterLeader.Members.Select(item => item.UserId));
        Assert.Equal([3L], afterSecond.Members.Select(item => item.UserId));
        Assert.Null(parties.RosterOf(players[1].UserId));
        Assert.NotEqual(partyId, parties.RosterOf(players[0].UserId)!.PartyId);
    }

    private static JoinPartyRequest JoinRequest(string partyId) => new(partyId, null, null, null, null, null, null);

    private static PartyIdentity Identity(long userId)
    {
        EmbarkProfile profile = new(userId, userId + 100, 0, new DisplayName("player" + userId, "0001"), 0, "", true, 0, "0", "player" + userId, "3",
            "2000-01-01", "SE", false, true);
        return new PartyIdentity(userId, profile, new NotificationStream(s_log, TimeProvider.System, TimeSpan.FromSeconds(30)));
    }
}
