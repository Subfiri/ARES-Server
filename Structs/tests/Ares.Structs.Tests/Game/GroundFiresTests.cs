using Ares.Structs.Game.World;

namespace Ares.Structs.Tests.Game;

/// <summary>How several flames share out what an ARC takes of them (<see cref="GroundFires.Shares"/>).</summary>
public sealed class GroundFiresTests
{
    [Fact]
    public void One_flame_shares_its_burn_evenly_among_the_parts_it_touches()
    {
        IReadOnlyDictionary<int, double> shares = GroundFires.Shares([[], [3, 5]]);

        Assert.Equal(2, shares.Count);
        Assert.Equal(0.5, shares[3], 6);
        Assert.Equal(0.5, shares[5], 6);
    }

    [Theory]
    [InlineData(1, 1.0)]
    [InlineData(2, 1.5)]
    [InlineData(3, 2.0)]
    [InlineData(7, 4.0)]
    [InlineData(12, 4.0)]
    public void Each_flame_after_the_first_adds_half_as_much_up_to_four_times(int flames, double total)
    {
        IReadOnlyDictionary<int, double> shares = GroundFires.Shares(Enumerable.Repeat<IReadOnlyCollection<int>>([1], flames));

        Assert.Equal(total, shares[1], 6);
    }
}
