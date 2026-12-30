using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Social;

namespace Ares.Host.Tests;

public sealed class LobbyReadinessGuardTests
{
    private static PartyRoster Trio(bool leaderReady = true, bool m2Ready = true, bool m3Ready = true) => new(
        PartyId: "party-1",
        Leader: 1,
        Members:
        [
            new PartyRosterMember(1, leaderReady),
            new PartyRosterMember(2, m2Ready),
            new PartyRosterMember(3, m3Ready),
        ]);

    [Fact]
    public void CanStart_enforces_leader_squad_size_condition_and_readiness()
    {
        PartyRoster roster = Trio(leaderReady: true, m2Ready: false, m3Ready: false);

        LobbyStartCheck notLeader = LobbyReadinessGuard.CanStart(roster, requesterUserId: 2, 3, 3, false, null);
        Assert.False(notLeader.Allowed);
        Assert.Equal("not_party_leader", notLeader.Error);

        LobbyStartCheck unready = LobbyReadinessGuard.CanStart(roster, requesterUserId: 1, 3, 3, false, null);
        Assert.False(unready.Allowed);
        Assert.Equal("party_members_not_ready", unready.Error);
        Assert.Equal([2L, 3L], unready.UnreadyMemberIds);

        LobbyStartCheck tooBig = LobbyReadinessGuard.CanStart(Trio(), requesterUserId: 1, 2, 2, false, null);
        Assert.False(tooBig.Allowed);
        Assert.Equal("party_exceeds_squad_size", tooBig.Error);

        LobbyStartCheck badSquadSize = LobbyReadinessGuard.CanStart(Trio(), requesterUserId: 1, 4, 3, false, null);
        Assert.False(badSquadSize.Allowed);
        Assert.Equal("invalid_local_squad_size", badSquadSize.Error);

        LobbyStartCheck inactiveCondition = LobbyReadinessGuard.CanStart(Trio(), requesterUserId: 1, 3, 3, true, null);
        Assert.False(inactiveCondition.Allowed);
        Assert.Equal("map_condition_not_active", inactiveCondition.Error);

        LobbyStartCheck allowed = LobbyReadinessGuard.CanStart(Trio(), requesterUserId: 1, 3, 3, true, "Night Raid");
        Assert.True(allowed.Allowed);
        Assert.Empty(allowed.UnreadyMemberIds);
    }

    [Fact]
    public void Queue_transitions_and_member_confirm_guards_reject_illegal_states()
    {
        Assert.True(LobbyReadinessGuard.CanTransition(LobbyQueueState.Idle, LobbyQueueState.Matching));
        Assert.True(LobbyReadinessGuard.CanTransition(LobbyQueueState.Matching, LobbyQueueState.Allocated));
        Assert.True(LobbyReadinessGuard.CanTransition(LobbyQueueState.Allocated, LobbyQueueState.InRaid));
        Assert.True(LobbyReadinessGuard.CanTransition(LobbyQueueState.InRaid, LobbyQueueState.Idle));
        Assert.False(LobbyReadinessGuard.CanTransition(LobbyQueueState.Idle, LobbyQueueState.InRaid));
        Assert.False(LobbyReadinessGuard.CanTransition(LobbyQueueState.Cancelled, LobbyQueueState.Allocated));

        PartyRoster roster = Trio();
        Assert.True(LobbyReadinessGuard.CanMemberConfirm(roster, 2, LobbyQueueState.Matching));
        Assert.False(LobbyReadinessGuard.CanMemberConfirm(roster, 99, LobbyQueueState.Matching));
        Assert.False(LobbyReadinessGuard.CanMemberConfirm(roster, 2, LobbyQueueState.Idle));
    }
}
