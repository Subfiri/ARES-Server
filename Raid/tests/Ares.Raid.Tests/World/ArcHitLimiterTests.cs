using Ares.Structs.Game.Physics;
using Ares.Raid.World.Enemies.Movement;

namespace Ares.Raid.Tests.World;

public sealed class ArcHitLimiterTests
{
    [Fact]
    public void Unlisted_force_class_is_always_allowed()
    {
        ArcHitLimiter limiter = new();
        Dictionary<ForceMagnitude, int> limits = new() { [ForceMagnitude.Medium] = 1 };

        Assert.True(limiter.Take(ForceMagnitude.Small, limits, 0));
        Assert.True(limiter.Take(ForceMagnitude.Small, limits, 0));
        Assert.True(limiter.Take(ForceMagnitude.Small, limits, 0));
    }

    [Fact]
    public void Enforces_per_second_limit_and_tracks_each_class_independently()
    {
        ArcHitLimiter limiter = new();
        Dictionary<ForceMagnitude, int> limits = new()
        {
            [ForceMagnitude.Small] = 2,
            [ForceMagnitude.Medium] = 1,
        };

        Assert.True(limiter.Take(ForceMagnitude.Small, limits, 10.0));
        Assert.True(limiter.Take(ForceMagnitude.Small, limits, 10.2));
        Assert.False(limiter.Take(ForceMagnitude.Small, limits, 10.5));

        // Medium has its own quota.
        Assert.True(limiter.Take(ForceMagnitude.Medium, limits, 10.5));
        Assert.False(limiter.Take(ForceMagnitude.Medium, limits, 10.9));

        // Once the oldest Small push is at least 1s old, another push is accepted.
        Assert.True(limiter.Take(ForceMagnitude.Small, limits, 11.0));
        Assert.False(limiter.Take(ForceMagnitude.Small, limits, 11.1));
        Assert.True(limiter.Take(ForceMagnitude.Small, limits, 11.2));
    }
}
