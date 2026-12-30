using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Social;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="RaidLifecycleService.Disconnect"/> deadline saturation
/// and <see cref="LobbyReadinessGuard.CanMemberConfirm"/> positive user-id validation.
/// </summary>
public sealed class LifecycleAndLobbyGuardTests
{
    [Fact]
    public void RaidLifecycleService_Disconnect_saturates_deadline_instead_of_overflowing()
    {
        RaidPlayerLifecycle disconnected = RaidLifecycleService.Disconnect(
            RaidPlayerLifecycle.Spawned,
            nowUnixSeconds: 1_700_000_000,
            reconnectGraceSeconds: long.MaxValue);

        Assert.Equal(RaidPlayerState.Disconnected, disconnected.State);
        Assert.Equal(long.MaxValue, disconnected.DisconnectDeadlineUnixSeconds);
        Assert.True(RaidLifecycleService.CanRejoin(disconnected, long.MaxValue - 1));
        Assert.False(RaidLifecycleService.CanRejoin(disconnected, long.MaxValue));
    }

    [Fact]
    public void RaidLifecycleService_Disconnect_rejects_negative_grace_and_adds_normal_grace()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RaidLifecycleService.Disconnect(RaidPlayerLifecycle.Spawned, 1_000, -1));

        RaidPlayerLifecycle disconnected = RaidLifecycleService.Disconnect(RaidPlayerLifecycle.Spawned, 1_000, 120);
        Assert.Equal(1_120, disconnected.DisconnectDeadlineUnixSeconds);
        Assert.True(RaidLifecycleService.CanRejoin(disconnected, 1_119));
        Assert.False(RaidLifecycleService.CanRejoin(disconnected, 1_120));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void LobbyReadinessGuard_CanMemberConfirm_rejects_non_positive_user_ids(long invalidUserId)
    {
        PartyRoster roster = new("party-1", invalidUserId, [new PartyRosterMember(invalidUserId, Ready: true)]);

        Assert.False(LobbyReadinessGuard.CanMemberConfirm(roster, invalidUserId, LobbyQueueState.Matching));
    }

    [Fact]
    public void LobbyReadinessGuard_CanMemberConfirm_accepts_positive_member_only_while_matching()
    {
        PartyRoster roster = new("party-1", 42, [new PartyRosterMember(42, Ready: true)]);

        Assert.True(LobbyReadinessGuard.CanMemberConfirm(roster, 42, LobbyQueueState.Matching));
        Assert.False(LobbyReadinessGuard.CanMemberConfirm(roster, 42, LobbyQueueState.Idle));
        Assert.False(LobbyReadinessGuard.CanMemberConfirm(roster, 99, LobbyQueueState.Matching));
    }
}
