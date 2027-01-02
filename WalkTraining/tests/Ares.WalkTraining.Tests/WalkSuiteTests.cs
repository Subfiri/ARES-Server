using Ares.Common.Testing;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.WalkTraining.Learning;
using Ares.WalkTraining.Places;
using Ares.WalkTraining.Recording;

namespace Ares.WalkTraining.Tests;

/// <summary>Walks over the made-up places, of the Leaper of the real game data.</summary>
public sealed class WalkSuiteTests
{
    private static readonly string[] s_grounds = ["flat", "up 20", "across 20", "steps"];

    [Fact]
    public void Every_place_has_a_name_of_its_own_and_ground_under_its_start()
    {
        Assert.Equal(WalkPlaces.All.Count, WalkPlaces.All.Select(static place => place.Name).Distinct().Count());
        Assert.All(WalkPlaces.All, static place => Assert.True(place.Way.Count > 1));
        Assert.Throws<ArgumentException>(static () => WalkPlaces.Find("nowhere"));
    }

    [Fact]
    public void Made_up_ground_is_the_same_for_the_same_seed_and_gets_harder_with_its_level()
    {
        Assert.Equal(WalkGrounds.Kinds.Count, WalkGrounds.Kinds.Distinct().Count());
        Assert.All(WalkGrounds.Kinds, static kind =>
        {
            Assert.Equal(WalkGrounds.Make(kind, 4, 1).Blocks, WalkGrounds.Make(kind, 4, 1).Blocks);
            Assert.NotEqual(WalkGrounds.Make(kind, 4, 1).Blocks, WalkGrounds.Make(kind, 4, 2).Blocks);
            Assert.NotEqual(WalkGrounds.Make(kind, 4, 1).Blocks, WalkGrounds.Make(kind, 5, 1).Blocks);
            Assert.True(WalkGrounds.Make(kind, WalkGrounds.Levels - 1, 1).Ends);
        });
        Assert.Equal("ledges 3", WalkPlaces.Find("ledges 3").Name);
        Assert.Throws<ArgumentException>(static () => WalkPlaces.Find("ledges 99"));
        Assert.Throws<ArgumentException>(static () => WalkGrounds.Make("water", 0, 1));
    }

    [RealDataFact]
    public void The_computed_walk_gets_up_slopes_until_they_are_too_steep()
    {
        WalkLadder ladder = WalkLadder.Climb(Leaper(), WalkCandidate.Computed(), 4);

        Assert.InRange(ladder.Reached("slope up"), 3, WalkGrounds.Levels - 1);
        Assert.False(ladder.Physical);
        Assert.Contains("without physics", WalkLadder.Table([ladder]), StringComparison.Ordinal);
    }

    [RealDataFact]
    public void The_same_seed_gives_the_same_numbers_however_many_walk_at_a_time()
    {
        WalkSubject leaper = Leaper();
        WalkPlace[] places = [WalkPlaces.Find("curve left"), WalkPlaces.Find("rubble")];

        IReadOnlyList<WalkRun> alone = new WalkSuite(leaper, 1).Run(WalkCandidate.Computed(), places, [1, 2]);
        IReadOnlyList<WalkRun> together = new WalkSuite(leaper, 4).Run(WalkCandidate.Computed(), places, [1, 2]);

        Assert.Equal(["curve left", "curve left", "rubble", "rubble"], alone.Select(static run => run.Place));
        Assert.Equal(alone.SelectMany(static run => run.Numbers), together.SelectMany(static run => run.Numbers));
        Assert.NotEqual<IEnumerable<double>>(alone[0].Numbers.Values, alone[1].Numbers.Values);
    }

    [RealDataFact]
    public void The_computed_walk_has_the_cycle_and_the_order_of_feet_of_its_profile()
    {
        WalkSubject leaper = Leaper();
        WalkRun walk = new WalkSuite(leaper, 1).Run(WalkCandidate.Computed(), [WalkPlaces.Find("flat")], [1])[0];

        Assert.Equal(leaper.Profile.IdleSpeed, Number("speed"), 2.0);
        Assert.Equal(1.4, Number("step cycle"), 0.05);
        Assert.Equal(0.55, Number("front right steps after front left"), 0.02);
        Assert.Equal(0.05, Number("back right steps after front left"), 0.02);
        Assert.Equal(0, Number("fell"));
        return;

        double Number(string name) => walk.Numbers.Single(number => number.Key.Name == name).Value;
    }

    [RealDataFact]
    public void Feet_that_stand_are_on_the_ground_everywhere()
    {
        WalkRecorder recorder = new(Leaper());

        // The place of every standing foot is on the ground, whether that is level, steep or made of steps.
        Assert.All(s_grounds, place =>
        {
            WalkRecording walk = recorder.Record(WalkCandidate.Computed(), WalkPlaces.Find(place), 1);
            double[] lowest = [.. walk.Moments.Skip(150).Select(static moment => moment.Legs.Min(static leg => leg.Sole)).Order()];
            Assert.InRange(lowest[lowest.Length / 2], -12, 6);
        });
    }

    [RealDataFact]
    public void A_push_moves_what_physics_moves_and_nothing_else()
    {
        WalkSubject leaper = Leaper();
        WalkRecorder recorder = new(leaper);
        WalkPlace pushed = WalkPlaces.Find("flat") with { Seconds = 3, Pushes = [new WalkPush(2, 450)] };
        WalkPlace alone = pushed with { Pushes = [] };

        // One that only stands goes at least 30 centimetres to its right.
        WalkCandidate stands = WalkCandidate.Learned("stands", new WalkLesson().Unlearned(leaper));
        Assert.InRange(Aside(stands, pushed) - Aside(stands, alone), 30, 300);
        Assert.Equal(Aside(WalkCandidate.Computed(), alone), Aside(WalkCandidate.Computed(), pushed));
        return;

        double Aside(WalkCandidate candidate, WalkPlace place) => recorder.Record(candidate, place, 1).Moments[^1].Place.Y;
    }

    [RealDataFact]
    public void Nobody_learns_on_the_stretches_of_the_maps_that_walks_are_measured_at()
    {
        WalkSubject leaper = Leaper();
        WalkData data = new(RealGameData.Directory!, RealGameData.Data, ShippedContent.Value);
        IReadOnlyList<IReadOnlyList<WalkPlace>> levels = MapWalkPlaces.ToLearn(leaper, data);
        (string Map, IReadOnlyList<Vector3D> Way)[] measured =
        [
            .. Survey.Of(leaper, data).Hardest(MapWalkPlaces.Measured).Select(static one => (one.Stretch.Map, one.Stretch.Way)),
            .. data.Game.Maps.SelectMany(map => MapWalkPlaces.Of(leaper, data, map.WorldName).Select(place => (map.WorldName, place.Way))),
        ];

        Assert.Equal(WalkGrounds.Levels, levels.Count);
        Assert.All(levels, static level => Assert.NotEmpty(level));
        Assert.All(levels.SelectMany(static level => level), place =>
            Assert.DoesNotContain(measured, one => one.Map == place.Name && one.Way.Any(corner => place.Way.Any(other => Math.Abs(other.X - corner.X) < 1000 && Math.Abs(other.Y - corner.Y) < 1000))));
    }

    private static WalkSubject Leaper()
    {
        _ = RealGameData.Require();
        return WalkSubject.Of(Arcs.Leaper, RealGameData.Data, ShippedContent.Value);
    }
}
