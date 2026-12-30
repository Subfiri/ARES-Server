namespace Ares.Raid.World.Healing;

/// <summary>Actions or events that cancel an active healing channel without consuming the item.</summary>
public enum HealingInterruptReason
{
    /// <summary>A heavy stagger or knockback hit interrupted the channel.</summary>
    HeavyStagger,

    /// <summary>The player swapped weapons mid-channel.</summary>
    WeaponSwap,

    /// <summary>The player started a dodge roll mid-channel.</summary>
    DodgeRoll,
}

/// <summary>Status returned when advancing or interrupting a <see cref="HealingUseChannel"/>.</summary>
public enum HealingChannelOutcome
{
    /// <summary>Channel is still running; no charge has been consumed.</summary>
    InProgress,

    /// <summary>Channel finished; the healing item charge should now be consumed.</summary>
    Completed,

    /// <summary>Channel was interrupted before completion; no charge is consumed.</summary>
    Interrupted,
}

/// <summary>Result of updating or interrupting a healing item channel.</summary>
/// <param name="Outcome">Whether the channel is still running, completed, or interrupted.</param>
/// <param name="ItemId">Identifier of the healing item being channeled.</param>
/// <param name="ItemConsumed">True only when <paramref name="Outcome"/> is <see cref="HealingChannelOutcome.Completed"/>.</param>
/// <param name="InterruptReason">Reason for interruption when <paramref name="Outcome"/> is <see cref="HealingChannelOutcome.Interrupted"/>.</param>
public sealed record HealingChannelResult(
    HealingChannelOutcome Outcome,
    long ItemId,
    bool ItemConsumed,
    HealingInterruptReason? InterruptReason = null);

/// <summary>
/// Tracks an in-progress healing item channel so partial channels interrupted by heavy stagger, weapon swap,
/// or dodge roll never deduct an item charge.
/// </summary>
public sealed class HealingUseChannel
{
    private long _activeItemId;
    private double _completesAt;

    /// <summary>Whether a healing channel is currently running.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Identifier of the active healing item, or null when idle.</summary>
    public long? ActiveItemId => IsActive ? _activeItemId : null;

    /// <summary>Raid world time when the active channel completes, or null when idle.</summary>
    public double? CompletesAt => IsActive ? _completesAt : null;

    /// <summary>Begins channeling <paramref name="itemId"/> for <paramref name="durationSeconds"/>.</summary>
    /// <returns>True when the channel started; false if another channel is already active.</returns>
    public bool Start(long itemId, double now, double durationSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationSeconds);
        if (IsActive)
        {
            return false;
        }

        _activeItemId = itemId;
        _completesAt = now + durationSeconds;
        IsActive = true;
        return true;
    }

    /// <summary>
    /// Interrupts the active channel due to <paramref name="reason"/> without consuming the item.
    /// Returns <see langword="null"/> when no channel is active.
    /// </summary>
    public HealingChannelResult? Interrupt(HealingInterruptReason reason)
    {
        if (!IsActive)
        {
            return null;
        }

        long itemId = _activeItemId;
        Clear();
        return new HealingChannelResult(HealingChannelOutcome.Interrupted, itemId, ItemConsumed: false, reason);
    }

    /// <summary>
    /// Advances the active channel to <paramref name="now"/>. Consumes the item only when the full
    /// channel duration has elapsed. Returns <see langword="null"/> when idle.
    /// </summary>
    public HealingChannelResult? Advance(double now)
    {
        if (!IsActive)
        {
            return null;
        }

        if (now < _completesAt)
        {
            return new HealingChannelResult(HealingChannelOutcome.InProgress, _activeItemId, ItemConsumed: false);
        }

        long itemId = _activeItemId;
        Clear();
        return new HealingChannelResult(HealingChannelOutcome.Completed, itemId, ItemConsumed: true);
    }

    private void Clear()
    {
        IsActive = false;
        _activeItemId = 0;
        _completesAt = 0;
    }
}
