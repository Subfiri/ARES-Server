using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;

namespace Ares.Raid.Tests.World;

/// <summary>Channel failure handling, copy isolation, and default interaction flags for <see cref="PlayerLadders"/>.</summary>
public sealed class PlayerLaddersTests
{
    [Fact]
    public void New_player_ladders_start_empty_with_no_ready_or_in_progress_ladders()
    {
        PlayerLadders ladders = new(new ChannelRange(100, 4));

        Assert.Equal(0, ladders.Ready);
        Assert.Equal(0, ladders.InProgress);
        Assert.False(ladders.Usable(null!, 1));
        Assert.False(ladders.UsableWhileDowned(null!, 1));
        Assert.False(ladders.ShowsOthersUsing(null!, 1));
    }

    [Fact]
    public void Channel_failed_claims_only_channels_within_its_range()
    {
        PlayerLadders ladders = new(new ChannelRange(100, 3));

        Assert.False(ladders.ChannelFailed(null!, 99));
        Assert.True(ladders.ChannelFailed(null!, 100));
        Assert.True(ladders.ChannelFailed(null!, 102));
        Assert.False(ladders.ChannelFailed(null!, 103));
    }

    [Fact]
    public void Copy_returns_distinct_instance_with_isolated_failure_set()
    {
        PlayerLadders original = new(new ChannelRange(200, 4));
        Assert.True(original.ChannelFailed(null!, 200));

        PlayerLadders copy = Assert.IsType<PlayerLadders>(original.Copy());
        Assert.NotSame(original, copy);
        Assert.Equal(0, copy.Ready);
        Assert.Equal(0, copy.InProgress);
        Assert.True(copy.ChannelFailed(null!, 201));
    }
}
