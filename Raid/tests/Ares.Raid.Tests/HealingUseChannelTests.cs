using Ares.Raid.World.Healing;

namespace Ares.Raid.Tests;

/// <summary>Tests for <see cref="HealingUseChannel"/> interruption without charge consumption.</summary>
public sealed class HealingUseChannelTests
{
    [Theory]
    [InlineData(HealingInterruptReason.HeavyStagger)]
    [InlineData(HealingInterruptReason.WeaponSwap)]
    [InlineData(HealingInterruptReason.DodgeRoll)]
    public void Partial_channel_interruption_never_consumes_item(HealingInterruptReason reason)
    {
        HealingUseChannel channel = new();
        Assert.True(channel.Start(itemId: 42, now: 10.0, durationSeconds: 2.5));

        HealingChannelResult? progress = channel.Advance(11.0);
        Assert.NotNull(progress);
        Assert.Equal(HealingChannelOutcome.InProgress, progress.Outcome);
        Assert.False(progress.ItemConsumed);

        HealingChannelResult? interrupted = channel.Interrupt(reason);
        Assert.NotNull(interrupted);
        Assert.Equal(HealingChannelOutcome.Interrupted, interrupted.Outcome);
        Assert.Equal(42, interrupted.ItemId);
        Assert.Equal(reason, interrupted.InterruptReason);
        Assert.False(interrupted.ItemConsumed);
        Assert.False(channel.IsActive);

        // Advancing after interruption must not complete or consume.
        Assert.Null(channel.Advance(20.0));
    }

    [Fact]
    public void Completed_channel_consumes_item_once()
    {
        HealingUseChannel channel = new();
        Assert.True(channel.Start(itemId: 99, now: 0.0, durationSeconds: 1.5));

        HealingChannelResult? completed = channel.Advance(1.5);
        Assert.NotNull(completed);
        Assert.Equal(HealingChannelOutcome.Completed, completed.Outcome);
        Assert.Equal(99, completed.ItemId);
        Assert.True(completed.ItemConsumed);
        Assert.False(channel.IsActive);

        Assert.Null(channel.Advance(5.0));
    }
}
