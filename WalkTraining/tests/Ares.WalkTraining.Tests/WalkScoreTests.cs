using Ares.WalkTraining.Measuring;
using Ares.WalkTraining.Scoring;

namespace Ares.WalkTraining.Tests;

/// <summary>How walks are compared with what they should be.</summary>
public sealed class WalkScoreTests
{
    private const string Place = "flat";

    private static readonly WalkMeasure s_speed = new("speed", "cm/s", WalkTopic.Pace, 4);
    private static readonly WalkMeasure s_offset = new("steps after", "cycle", WalkTopic.Rhythm, 0.01) { Cyclic = true, Leg = "back left" };

    [Fact]
    public void What_should_be_is_the_average_of_walks_and_how_far_they_lie_apart()
    {
        WalkTarget speed = Target(Targets(), s_speed);

        Assert.Equal(300, speed.Value, 1e-9);
        Assert.Equal(3, speed.Spread, 1e-9);

        // 3 of spread and 4 that nobody would notice.
        Assert.Equal(5, speed.Unit, 1e-9);
    }

    [Fact]
    public void A_share_of_a_cycle_goes_round()
    {
        WalkTarget offset = Target(Targets(), s_offset);

        Assert.InRange(s_offset.Difference(offset.Value, 0), -1e-9, 1e-9);
        Assert.Equal(0.02, offset.Spread, 1e-3);
        Assert.Equal(-0.1, s_offset.Difference(0.95, 0.05), 1e-9);
    }

    [Theory]
    [InlineData(300, 0)]
    [InlineData(304, 0)]
    [InlineData(315, 2)]
    [InlineData(285, 2)]
    [InlineData(1000, 10)]
    public void A_number_costs_what_it_is_off_beyond_one_unit_and_never_more_than_ten(double value, double points) =>
        Assert.Equal(points, Comparison(WalkScore.Of(Targets(), [Run(1, value, 0)]), s_speed).Points, 1e-9);

    [Fact]
    public void A_number_that_is_missing_costs_as_much_as_one_can()
    {
        WalkScore score = WalkScore.Of(Targets(), [new WalkRun("ours", Place, 1, new Dictionary<WalkMeasure, double> { [s_offset] = 0 })]);

        Assert.Null(Comparison(score, s_speed).Value);
        Assert.Equal(WalkComparison.MostPoints, Comparison(score, s_speed).Points);
        Assert.Equal(WalkComparison.MostPoints / 2, score.Total, 1e-9);
        Assert.Equal(0.5, score.Fitting, 1e-9);
    }

    [Fact]
    public void A_bad_leg_shows_by_itself()
    {
        WalkScore score = WalkScore.Of(Targets(), [Run(1, 300, 0.5)]);

        Assert.Equal(WalkComparison.MostPoints, score.Legs()["back left"]);
        Assert.Equal(0, score.Topics()[WalkTopic.Pace]);
        Assert.Equal(s_offset, score.Worst()[0].Measure);
    }

    [Fact]
    public void Targets_are_the_same_after_they_were_saved()
    {
        string path = Path.GetTempFileName();
        try
        {
            Targets().Save(path);
            WalkTargets loaded = WalkTargets.Load(path);

            Assert.Equal("made up", loaded.Name);
            Assert.Equal(Targets().Places[Place], loaded.Places[Place]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Three walks around 300 that lie 3 apart, and step just before and just after the first leg.
    private static WalkTargets Targets() => WalkTargets.From("made up", [Run(1, 297, 0.98), Run(2, 300, 0), Run(3, 303, 0.02)]);

    private static WalkRun Run(int seed, double speed, double offset) => new("made up", Place, seed, new Dictionary<WalkMeasure, double> { [s_speed] = speed, [s_offset] = offset });

    private static WalkTarget Target(WalkTargets targets, WalkMeasure measure) => targets.Places[Place].Single(target => target.Measure == measure);

    private static WalkComparison Comparison(WalkScore score, WalkMeasure measure) => score.Places[Place].Single(number => number.Target.Measure == measure);
}
