using Ares.Host.Services.Matchmaking;

namespace Ares.Host.Tests;

public sealed class RaidLifecycleServiceTests
{
    private const long T0 = 1_700_000_000;

    [Fact]
    public void Disconnect_and_rejoin_preserve_downed_state_within_grace_window()
    {
        RaidPlayerLifecycle downed = RaidLifecycleService.Down(RaidPlayerLifecycle.Spawned);
        RaidPlayerLifecycle disconnected = RaidLifecycleService.Disconnect(downed, T0, reconnectGraceSeconds: 60);

        Assert.True(RaidLifecycleService.CanRejoin(disconnected, T0 + 59));
        Assert.False(RaidLifecycleService.CanRejoin(disconnected, T0 + 60));

        RaidPlayerLifecycle rejoined = RaidLifecycleService.Rejoin(disconnected, T0 + 30);
        Assert.Equal(RaidPlayerState.Downed, rejoined.State);
        Assert.False(rejoined.WasDownedAtDisconnect);

        RaidPlayerLifecycle revived = RaidLifecycleService.Revive(rejoined);
        Assert.Equal(RaidPlayerState.Connected, revived.State);
    }

    [Fact]
    public void Settlement_applies_core_inventory_retention_rules_and_prevents_double_settle()
    {
        (RaidPlayerLifecycle extracted, RaidInventoryRetention extKeep) =
            RaidLifecycleService.Settle(RaidPlayerLifecycle.Spawned, RaidPlayerState.Extracted);
        Assert.True(extracted.IsSettled);
        Assert.Equal(new RaidInventoryRetention(true, true, true), extKeep);
        Assert.Throws<InvalidOperationException>(() => RaidLifecycleService.Settle(extracted, RaidPlayerState.Dead));

        (_, RaidInventoryRetention deadKeep) =
            RaidLifecycleService.Settle(RaidPlayerLifecycle.Spawned, RaidPlayerState.Dead);
        Assert.Equal(new RaidInventoryRetention(false, false, true), deadKeep);

        // Server error drop: non-downed keeps brought-in gear + safe pockets; downed keeps safe pockets only.
        (_, RaidInventoryRetention serverErrAlive) =
            RaidLifecycleService.Settle(RaidPlayerLifecycle.Spawned, RaidPlayerState.ServerErrorDropped);
        Assert.Equal(new RaidInventoryRetention(true, false, true), serverErrAlive);

        RaidPlayerLifecycle downed = RaidLifecycleService.Down(RaidPlayerLifecycle.Spawned);
        (_, RaidInventoryRetention serverErrDowned) =
            RaidLifecycleService.Settle(downed, RaidPlayerState.ServerErrorDropped);
        Assert.Equal(new RaidInventoryRetention(false, false, true), serverErrDowned);
        Assert.Throws<InvalidOperationException>(() => RaidLifecycleService.Settle(downed, RaidPlayerState.Extracted));
    }
}
