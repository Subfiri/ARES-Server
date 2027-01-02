using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>When flocks of birds are scared (<see cref="BirdFlockStates"/>).</summary>
public sealed class BirdFlockStatesTests
{
    private static readonly Vector3D s_near = new(900, 0, 0);
    private static readonly Vector3D s_far = new(1100, 0, 0);

    [Fact]
    public void A_flock_is_scared_while_a_raider_is_within_its_radius()
    {
        BirdFlockStates flocks = Flocks(null);
        flocks.Advance(0, [s_far]);
        Assert.Equal((false, false), (flocks.Scared(0), flocks.Known(0)));

        flocks.Advance(1, [s_far, s_near]);
        Assert.Equal((true, true, 1), (flocks.Scared(0), flocks.Known(0), flocks.Disturbed));

        // Clients that have it are told that it can come back.
        flocks.Advance(2, [s_far]);
        Assert.Equal((false, true), (flocks.Scared(0), flocks.Known(0)));
    }

    [Fact]
    public void Who_is_near_is_looked_up_a_few_times_a_second_only()
    {
        BirdFlockStates flocks = Flocks(null);
        flocks.Advance(10, []);
        flocks.Advance(10 + (BirdFlockStates.CheckSeconds / 2), [s_near]);
        Assert.False(flocks.Scared(0));
        flocks.Advance(10 + BirdFlockStates.CheckSeconds, [s_near]);
        Assert.True(flocks.Scared(0));
    }

    [Fact]
    public void A_flock_the_raid_does_not_have_stays_as_it_is()
    {
        BirdFlockStates without = Flocks("Birds");
        without.Advance(0, [s_near]);
        Assert.Equal((false, false), (without.Scared(0), without.Known(0)));

        BirdFlockStates with = Flocks("Birds", "Birds");
        with.Advance(0, [s_near]);
        Assert.True(with.Scared(0));
    }

    [Fact]
    public void A_map_without_birds_has_no_state() => Assert.Null(BirdFlockStates.Of([], []));

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_are_ignored(double badTime)
    {
        BirdFlockStates flocks = Flocks(null);
        flocks.Advance(badTime, [s_near]);
        Assert.Equal((false, false), (flocks.Scared(0), flocks.Known(0)));

        flocks.Advance(10, []);
        flocks.Advance(badTime, [s_near]);
        Assert.False(flocks.Scared(0));

        // Throttling window remains intact after a rejected non-finite call.
        flocks.Advance(10 + (BirdFlockStates.CheckSeconds / 2), [s_near]);
        Assert.False(flocks.Scared(0));
        flocks.Advance(10 + BirdFlockStates.CheckSeconds, [s_near]);
        Assert.True(flocks.Scared(0));
    }

    [Fact]
    public void Disturb_scares_present_flocks_within_impact_radius_and_ignores_invalid_or_far_ones()
    {
        BirdFlockStates inactive = Flocks("Birds");
        Assert.Equal(0, inactive.Disturb(default, 500));
        Assert.Equal((false, false), (inactive.Scared(0), inactive.Known(0)));

        BirdFlockStates flocks = Flocks(null);
        Assert.Equal(0, flocks.Disturb(new Vector3D(double.NaN, 0, 0), 500));
        Assert.Equal(0, flocks.Disturb(default, -1));
        Assert.Equal(0, flocks.Disturb(new Vector3D(2000, 0, 0), 500));
        Assert.Equal((false, false), (flocks.Scared(0), flocks.Known(0)));

        Assert.Equal(1, flocks.Disturb(new Vector3D(1400, 0, 0), 500));
        Assert.Equal((true, true, 1), (flocks.Scared(0), flocks.Known(0), flocks.Disturbed));
    }

    private static BirdFlockStates Flocks(string? layer, params string[] active) => BirdFlockStates.Of([new BirdFlock("Cell", layer, "Birds_1", default, 1000)], active)!;
}
