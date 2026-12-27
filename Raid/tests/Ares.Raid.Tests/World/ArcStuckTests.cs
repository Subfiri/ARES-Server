using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;

namespace Ares.Raid.Tests.World;

public sealed class ArcStuckTests
{
    [Fact]
    public void Returns_true_once_sampled_near_average_for_required_seconds_then_resets()
    {
        ArcStuck stuck = new(distance: 50, seconds: 1.0);
        Double3 pos = new(100, 200, 300);

        // Use 0.25s steps (exact in IEEE 754 and >= 0.2s sample interval).
        // First 19 samples (0.0s .. 4.5s) cannot trigger because LeastPlaces is 20.
        for (int i = 0; i < 19; i++)
        {
            Assert.False(stuck.Update(i * 0.25, pos, wants: true));
        }

        // Sample 20 at t = 4.75 starts the stuck timer.
        Assert.False(stuck.Update(4.75, pos, wants: true));
        // Samples before 5.75s are still under the 1.0s threshold.
        Assert.False(stuck.Update(5.0, pos, wants: true));
        Assert.False(stuck.Update(5.5, pos, wants: true));
        // At t = 5.75, elapsed is 1.0s -> stuck, and internal state resets.
        Assert.True(stuck.Update(5.75, pos, wants: true));

        // Immediately after reset, it needs 20 new samples again.
        Assert.False(stuck.Update(6.0, pos, wants: true));
    }

    [Fact]
    public void Not_wanting_to_move_or_having_no_legs_clears_progress()
    {
        ArcStuck stuck = new(distance: 50, seconds: 0.5);
        Double3 pos = new(0, 0, 0);

        for (int i = 0; i < 20; i++)
        {
            Assert.False(stuck.Update(i * 0.25, pos, wants: true));
        }

        Assert.False(stuck.Update(5.0, pos, wants: false));
        // Progress was cleared, so another sample at t = 5.25 does not trigger stuck.
        Assert.False(stuck.Update(5.25, pos, wants: true));

        Assert.False(stuck.Update(5.5, pos, wants: true, legs: 0));
        Assert.False(stuck.Update(5.75, pos, wants: true));
    }

    [Fact]
    public void Moving_away_from_average_resets_the_stuck_timer()
    {
        ArcStuck stuck = new(distance: 50, seconds: 0.5);
        Double3 origin = new(0, 0, 0);

        for (int i = 0; i < 20; i++)
        {
            Assert.False(stuck.Update(i * 0.25, origin, wants: true));
        }

        // Far enough away to clear _since.
        Assert.False(stuck.Update(5.0, new Double3(200, 0, 0), wants: true));
        // Returning to origin restarts _since at t = 5.25, so t = 5.5 (0.25s elapsed) is not yet stuck.
        Assert.False(stuck.Update(5.25, origin, wants: true));
        Assert.False(stuck.Update(5.5, origin, wants: true));
        Assert.True(stuck.Update(5.75, origin, wants: true));
    }
}
