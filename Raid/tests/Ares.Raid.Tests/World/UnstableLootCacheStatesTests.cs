using Ares.Raid.World.Actors;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The Uncovered Caches condition tag and the timer-based lifecycle of <c>AExplodingSimpleLootActivity</c> caches.</summary>
public sealed class UnstableLootCacheStatesTests
{
    private static readonly ExplodingSimpleLootActivityDefaults s_defaults = new(
        ExplosionTimeMin: 780,
        ExplosionTimeMax: 1500,
        ExplosionSafezoneRadius: 200);

    [Fact]
    public void Condition_tag_matches_round_configuration_family()
    {
        Assert.Equal("RoundConfiguration.CacheThemAll", RoundConfigurationAssets.CacheThemAllContentTag);
    }

    [Fact]
    public void Caches_start_with_deterministic_timers_and_explode_without_being_searched()
    {
        UnstableLootCacheStates first = new(s_defaults, seed: 42, startServerTime: 100, [[null], [null]]);
        UnstableLootCacheStates second = new(s_defaults, seed: 42, startServerTime: 100, [[null], [null]]);

        UnstableLootCacheView view0 = first.Get(0);
        UnstableLootCacheView view1 = first.Get(1);

        Assert.False(view0.Exploded);
        Assert.True(view0.Searchable);
        Assert.InRange(view0.ServerExplosionTime, 880, 1600);
        Assert.Equal(second.Get(0).ServerExplosionTime, view0.ServerExplosionTime);
        Assert.InRange(view1.ServerExplosionTime, 880, 1600);

        // Before the earliest timer expires, nothing explodes.
        (int firstIndex, double firstTime) = view0.ServerExplosionTime <= view1.ServerExplosionTime
            ? (0, view0.ServerExplosionTime)
            : (1, view1.ServerExplosionTime);
        first.Tick(firstTime - 0.1);
        Assert.False(first.Get(firstIndex).Exploded);
        Assert.Empty(first.TakeDetonations());

        // At the earliest timer, that cache explodes once and refuses further searches.
        first.Tick(firstTime);
        Assert.True(first.Get(firstIndex).Exploded);
        Assert.False(first.Get(firstIndex).Searchable);
        Assert.Equal([firstIndex], first.TakeDetonations());
        Assert.Empty(first.TakeDetonations());
        Assert.False(first.TrySearch(firstIndex, player: 2, holdStartsAt: firstTime + 1, volume: 1));
    }

    [Fact]
    public void Searching_does_not_alter_timer_and_explosion_releases_raider()
    {
        ExplodingSimpleLootActivityDefaults fixedTiming = new(ExplosionTimeMin: 60, ExplosionTimeMax: 60, ExplosionSafezoneRadius: 200);
        UnstableLootCacheStates caches = new(fixedTiming, seed: 7, startServerTime: 10, [[null]]);

        double scheduled = caches.Get(0).ServerExplosionTime;
        Assert.Equal(70, scheduled);

        Assert.True(caches.TrySearch(0, player: 99, holdStartsAt: 20, volume: 1));
        Assert.True(caches.Searches(0, 99));
        Assert.Equal(scheduled, caches.Get(0).ServerExplosionTime);

        caches.Release(0, player: 99);
        Assert.False(caches.Searches(0, 99));
        Assert.Equal(scheduled, caches.Get(0).ServerExplosionTime);

        Assert.True(caches.TrySearch(0, player: 99, holdStartsAt: 65, volume: 1));
        caches.Tick(70);
        Assert.True(caches.Get(0).Exploded);
        Assert.False(caches.Searches(0, 99));
        Assert.Equal([0], caches.TakeDetonations());
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(200, true)]
    [InlineData(200.1, false)]
    public void Safezone_uses_configured_radius(double distanceCm, bool expected)
    {
        UnstableLootCacheStates caches = new(s_defaults, seed: 1, startServerTime: 0, [[null]]);
        Assert.Equal(expected, caches.IsInSafezone(distanceCm));
    }
}
