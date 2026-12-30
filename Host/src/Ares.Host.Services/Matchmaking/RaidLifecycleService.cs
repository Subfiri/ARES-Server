namespace Ares.Host.Services.Matchmaking;

/// <summary>Connection and alive state of a player inside an active raid reservation.</summary>
public enum RaidPlayerState
{
    Connected,
    Downed,
    Disconnected,
    Extracted,
    Dead,
    ServerErrorDropped,
}

/// <summary>Which inventory buckets survive when a raid ends for a player.</summary>
public sealed record RaidInventoryRetention(
    bool KeepBroughtInGear,
    bool KeepLootedItems,
    bool KeepSafePockets);

/// <summary>Immutable snapshot of one player's raid lifecycle.</summary>
public sealed record RaidPlayerLifecycle(
    RaidPlayerState State,
    bool WasDownedAtDisconnect,
    long? DisconnectDeadlineUnixSeconds,
    bool IsSettled)
{
    /// <summary>Initial state when a player spawns into a raid.</summary>
    public static RaidPlayerLifecycle Spawned { get; } = new(RaidPlayerState.Connected, false, null, false);
}

/// <summary>
/// State transitions, rejoin-window checks, and inventory-retention settlement rules
/// matching core raid lifecycle semantics (extraction, death, surrender, disconnect, server error).
/// </summary>
public static class RaidLifecycleService
{
    /// <summary>Transitions a connected player to <see cref="RaidPlayerState.Downed"/>.</summary>
    public static RaidPlayerLifecycle Down(RaidPlayerLifecycle current)
    {
        EnsureNotSettled(current);
        return current.State == RaidPlayerState.Connected
            ? current with { State = RaidPlayerState.Downed }
            : throw new InvalidOperationException($"Cannot down player in state {current.State}.");
    }

    /// <summary>Revives a downed player back to <see cref="RaidPlayerState.Connected"/>.</summary>
    public static RaidPlayerLifecycle Revive(RaidPlayerLifecycle current)
    {
        EnsureNotSettled(current);
        return current.State == RaidPlayerState.Downed
            ? current with { State = RaidPlayerState.Connected }
            : throw new InvalidOperationException($"Cannot revive player in state {current.State}.");
    }

    /// <summary>Marks a player disconnected with a reconnect deadline.</summary>
    public static RaidPlayerLifecycle Disconnect(RaidPlayerLifecycle current, long nowUnixSeconds, long reconnectGraceSeconds)
    {
        EnsureNotSettled(current);
        if (reconnectGraceSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(reconnectGraceSeconds));
        }

        if (current.State is not (RaidPlayerState.Connected or RaidPlayerState.Downed))
        {
            throw new InvalidOperationException($"Cannot disconnect player in state {current.State}.");
        }

        long deadline = nowUnixSeconds > 0 && reconnectGraceSeconds > long.MaxValue - nowUnixSeconds
            ? long.MaxValue
            : nowUnixSeconds + reconnectGraceSeconds;

        return new RaidPlayerLifecycle(
            State: RaidPlayerState.Disconnected,
            WasDownedAtDisconnect: current.State == RaidPlayerState.Downed,
            DisconnectDeadlineUnixSeconds: deadline,
            IsSettled: false);
    }

    /// <summary>Returns whether a disconnected player may rejoin at <paramref name="nowUnixSeconds"/>.</summary>
    public static bool CanRejoin(RaidPlayerLifecycle current, long nowUnixSeconds) =>
        !current.IsSettled
        && current.State == RaidPlayerState.Disconnected
        && current.DisconnectDeadlineUnixSeconds is { } deadline
        && nowUnixSeconds < deadline;

    /// <summary>Rejoins a disconnected player before the grace deadline expires.</summary>
    public static RaidPlayerLifecycle Rejoin(RaidPlayerLifecycle current, long nowUnixSeconds)
    {
        if (!CanRejoin(current, nowUnixSeconds))
        {
            throw new InvalidOperationException("Player is not eligible to rejoin this raid.");
        }

        return new RaidPlayerLifecycle(
            State: current.WasDownedAtDisconnect ? RaidPlayerState.Downed : RaidPlayerState.Connected,
            WasDownedAtDisconnect: false,
            DisconnectDeadlineUnixSeconds: null,
            IsSettled: false);
    }

    /// <summary>Settles a player's raid outcome exactly once and returns inventory retention rules.</summary>
    public static (RaidPlayerLifecycle Settled, RaidInventoryRetention Retention) Settle(
        RaidPlayerLifecycle current,
        RaidPlayerState outcome)
    {
        EnsureNotSettled(current);
        bool wasDowned = current.State == RaidPlayerState.Downed || current.WasDownedAtDisconnect;
        RaidInventoryRetention retention = outcome switch
        {
            RaidPlayerState.Extracted when !wasDowned => new RaidInventoryRetention(true, true, true),
            RaidPlayerState.Extracted => throw new InvalidOperationException("Downed player cannot extract without being revived."),
            RaidPlayerState.Dead => new RaidInventoryRetention(false, false, true),
            RaidPlayerState.ServerErrorDropped => new RaidInventoryRetention(!wasDowned, false, true),
            _ => throw new ArgumentException($"Unsupported settlement outcome: {outcome}.", nameof(outcome)),
        };

        return (current with { State = outcome, DisconnectDeadlineUnixSeconds = null, IsSettled = true }, retention);
    }

    private static void EnsureNotSettled(RaidPlayerLifecycle current)
    {
        if (current.IsSettled)
        {
            throw new InvalidOperationException($"Raid lifecycle is already settled ({current.State}).");
        }
    }
}
