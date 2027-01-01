using System.Collections.Immutable;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The extractors ARCs bring down over time, on a made-up map with two places.</summary>
public sealed class LandedExtractorStatesTests
{
    private const string Layer = "Condition";
    private const long Player = 42;
    private const double Shutdown = 5;

    // The world time the raid starts at, the first extractor starts to come down at, and it is down at.
    private const double Start = 1000;
    private const double Descends = Start + 100;
    private const double Lands = Descends + 20;

    // It works for 15 openings of 28 seconds each: closed for 10, then open for 18.
    private const double Working = 420;

    private static readonly ImmutableArray<ExtractorLandings> s_landings =
    [
        new(Layer, 90, 10, 240,
            new ExtractorDesign(20, false, 18, 10, 15, [0.75, 0.85, 0.97, 0.98, 0.99, 1], [Hatch("A"), Hatch("B"), Hatch("C")], ["Air", "Ground", "Small"]),
            [new ExtractorSpot("Cell", "One", new Vector3D(100, 0, 0)), new ExtractorSpot("Cell", "Two", new Vector3D(200, 0, 0))]),
    ];

    private double _now = Start;

    [Fact]
    public void Only_a_raid_with_the_places_layer_has_extractors()
    {
        Assert.Null(LandedExtractorStates.Of(s_landings, ["Other"], Shutdown, 1, Fill));
        Assert.Null(LandedExtractorStates.Of([], [Layer], Shutdown, 1, Fill));
        Assert.Equal((2, 0), (Raid().Capacity, Raid().Count));
    }

    [Fact]
    public void They_come_one_after_another_each_to_a_place_of_its_own()
    {
        LandedExtractorStates extractors = Raid();
        RunTo(extractors, Descends - 0.5);
        Assert.Equal(0, extractors.Count);
        RunTo(extractors, Descends);
        Assert.Equal((1, Descends, LandedExtractorState.Landing, null), (extractors.Count, extractors.Get(0).DescendsAt, extractors.Get(0).State, extractors.Get(0).WorkingSince));
        RunTo(extractors, Lands - 6);
        Assert.Equal(LandedExtractorState.NearLanding, extractors.Get(0).State);
        RunTo(extractors, Lands);
        Assert.Equal((LandedExtractorState.Closed, Lands), (extractors.Get(0).State, extractors.Get(0).WorkingSince));

        RunTo(extractors, Descends + 249.5);
        Assert.Equal(1, extractors.Count);
        RunTo(extractors, Descends + 1000);
        Assert.Equal((2, Descends + 250), (extractors.Count, extractors.Get(1).DescendsAt));
        Assert.Equal([100, 200], new[] { extractors.Get(0).Location.X, extractors.Get(1).Location.X }.Order());
    }

    [Fact]
    public void The_hatches_open_one_at_a_time_in_turn()
    {
        LandedExtractorStates extractors = Raid();
        foreach (int hatch in (int[])[0, 1, 2, 0])
        {
            RunTo(extractors, Opens(_now) - 0.5);
            Assert.Equal(LandedExtractorState.Closed, extractors.Get(0).State);
            Assert.DoesNotContain(true, extractors.Get(0).Exposed);
            RunTo(extractors, _now + 0.5);
            Assert.Equal(LandedExtractorState.Exposed, extractors.Get(0).State);
            Assert.All(Enumerable.Range(0, 3), index => Assert.Equal(
                (index == hatch, index == hatch, index == hatch ? CurrentInteractionState.Idle : CurrentInteractionState.Disabled),
                (extractors.Get(0).Exposed[index], extractors.Free(new ExtractorTarget(0, index)), extractors.Get(0).Hatches[index].State)));
            RunTo(extractors, _now + 18);
            Assert.False(extractors.Free(new ExtractorTarget(0, hatch)));
        }

        return;

        // When the next opening starts.
        static double Opens(double now) => now < Lands ? Lands + 10 : now + 10;
    }

    [Fact]
    public void Left_alone_it_launches_its_rockets_one_by_one_and_shuts_down()
    {
        LandedExtractorStates extractors = Raid();
        RunTo(extractors, Lands + (0.75 * Working) - 10);
        Assert.Equal([LandedExtractor.Preparing, 0, 0], extractors.Get(0).Launches);
        RunTo(extractors, Lands + (0.75 * Working) + 0.5);
        Assert.Equal(Lands + (0.75 * Working), extractors.Get(0).Launches[0], 6);
        Assert.Equal([0, 0], extractors.Get(0).Launches.Skip(1));
        RunTo(extractors, Lands + (0.97 * Working) + 1);
        Assert.Equal(LandedExtractorState.Disabling, extractors.Get(0).State);
        Assert.Equal(Lands + (0.85 * Working), extractors.Get(0).Launches[1], 6);
        Assert.Equal(Lands + (0.97 * Working), extractors.Get(0).Launches[2], 6);
        Assert.All(Enumerable.Range(0, 3), index => Assert.False(extractors.Free(new ExtractorTarget(0, index))));
        RunTo(extractors, _now + Shutdown);
        Assert.Equal(LandedExtractorState.Disabled, extractors.Get(0).State);
    }

    [Fact]
    public void A_breach_stops_the_work_and_goes_on_where_it_was_cut_short()
    {
        LandedExtractorStates extractors = Raid();
        ExtractorTarget hatch = new(0, 0);
        RunTo(extractors, Lands + 12);
        Assert.False(extractors.TryHold(new ExtractorTarget(0, 1), Player, _now + 0.5, 1, _now));
        Assert.True(extractors.TryHold(hatch, Player, _now + 0.5, 1, _now));
        Assert.False(extractors.TryHold(hatch, Player + 1, _now + 0.5, 1, _now));
        Assert.Equal((LandedExtractorState.Breaching, CurrentInteractionState.Ongoing), (extractors.Get(0).State, extractors.Get(0).Hatches[0].State));
        RunTo(extractors, _now + 3.5);
        extractors.Release(hatch, Player + 1, _now);
        Assert.Equal(LandedExtractorState.Breaching, extractors.Get(0).State);
        extractors.Release(hatch, Player, _now);
        Assert.Equal((LandedExtractorState.Exposed, 3.0, Lands + 3.5), (extractors.Get(0).State, extractors.Get(0).Hatches[0].KeptSeconds, extractors.Get(0).WorkingSince));

        // Long after the hatch would have closed, it is still open: the work stood still.
        Assert.True(extractors.TryHold(hatch, Player, _now + 0.5, 1, _now));
        RunTo(extractors, _now + 30);
        Assert.Equal(LandedExtractorState.Breaching, extractors.Get(0).State);
        extractors.Open(hatch, _now);
        Assert.Equal((true, _now), (extractors.Get(0).Disabled[0], extractors.Get(0).Hatches[0].OpenedAt));
        Assert.Equal(Lands + 33.5, extractors.Get(0).WorkingSince);
    }

    [Fact]
    public void A_breached_hatch_stays_open_and_the_other_rockets_launch_later()
    {
        LandedExtractorStates extractors = Raid();
        ExtractorTarget hatch = new(0, 0);
        RunTo(extractors, Lands + 12);
        Assert.True(extractors.TryHold(hatch, Player, _now, 1, _now));
        extractors.Open(hatch, _now);
        Assert.False(extractors.Free(hatch));
        ContainerItem?[] left = [null, null];
        extractors.Store(hatch, left);
        extractors.Release(hatch, Player, _now);

        RunTo(extractors, Lands + (0.85 * Working) + 1);
        Assert.Equal([0, 0, 0], extractors.Get(0).Launches);
        RunTo(extractors, Lands + (0.98 * Working) + Shutdown + 1);
        Assert.Equal(LandedExtractorState.Disabled, extractors.Get(0).State);
        Assert.Equal(Lands + (0.97 * Working), extractors.Get(0).Launches[1], 6);
        Assert.Equal(Lands + (0.98 * Working), extractors.Get(0).Launches[2], 6);

        // What was left inside is still there for whoever comes.
        Assert.Equal((true, CurrentInteractionState.SuccessIdle), (extractors.Free(hatch), extractors.Get(0).Hatches[0].State));
        Assert.True(extractors.TryHold(hatch, Player + 1, _now, 1, _now));
        Assert.Same(left, extractors.Items(hatch));
        Assert.Equal(LandedExtractorState.Disabled, extractors.Get(0).State);
    }

    [Fact]
    public void Each_breach_calls_a_group_of_another_table_until_none_is_left()
    {
        LandedExtractorStates extractors = Raid();
        ExtractorTarget hatch = new(0, 0);
        RunTo(extractors, Lands + 12);
        List<ExtractorCall> calls = [];
        for (int breach = 0; breach < 4; breach++)
        {
            Assert.True(extractors.TryHold(hatch, Player, _now, 1, _now));
            extractors.ReleaseAll(Player, _now);
            Assert.True(extractors.TryTakeCall(out ExtractorCall call));
            calls.Add(call);
        }

        Assert.False(extractors.TryTakeCall(out _));
        Assert.Equal([0, 1, 2, 3], calls.Select(call => call.Group));
        Assert.All(calls, call => Assert.Equal((0, Player), (call.Extractor, call.Player)));
        Assert.Equal(["Air", "Ground", "Small"], calls.Take(3).Select(call => call.EnemyTable).Order(StringComparer.Ordinal));
        Assert.Null(calls[3].EnemyTable);

        // Searching a breached hatch calls nobody.
        Assert.True(extractors.TryHold(hatch, Player, _now, 1, _now));
        Assert.True(extractors.TryTakeCall(out _));
        extractors.Open(hatch, _now);
        extractors.Release(hatch, Player, _now);
        Assert.True(extractors.TryHold(hatch, Player, _now, 1, _now));
        Assert.False(extractors.TryTakeCall(out _));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_inputs_are_ignored(double badValue)
    {
        LandedExtractorStates extractors = Raid();
        extractors.Advance(badValue, 0);
        extractors.Advance(Start, badValue);
        Assert.Equal(0, extractors.Count);

        RunTo(extractors, Lands + 12);
        Assert.False(extractors.Near(extractors.Get(0).Location, badValue));
        Assert.False(extractors.Near(extractors.Get(0).Location, -1));
        Assert.True(extractors.Near(extractors.Get(0).Location, 1));

        ExtractorTarget hatch = new(0, 0);
        Assert.False(extractors.TryHold(hatch, Player, badValue, 1, _now));
        Assert.False(extractors.TryHold(hatch, Player, _now, badValue, _now));
        Assert.False(extractors.TryHold(hatch, Player, _now, 1, badValue));
        Assert.True(extractors.Free(hatch));

        Assert.True(extractors.TryHold(hatch, Player, _now, 1, _now));
        extractors.Open(hatch, badValue);
        Assert.False(extractors.Get(0).Disabled[0]);
        extractors.Release(hatch, Player, badValue);
        extractors.ReleaseAll(Player, badValue);
        Assert.Equal(LandedExtractorState.Breaching, extractors.Get(0).State);
    }

    [Fact]
    public void Touchdown_is_reported_once_and_landing_impact_hurts_below_and_at_edge_but_not_outside()
    {
        LandedExtractorStates extractors = Raid();
        RunTo(extractors, Lands - 0.5);
        Assert.False(extractors.TryTakeLanding(out _));

        RunTo(extractors, Lands + 12);
        Assert.True(extractors.TryTakeLanding(out LandedExtractor? landed));
        Assert.False(landed.Descending);
        Assert.False(extractors.TryTakeLanding(out _));

        BeaconImpact impact = extractors.Design.Landing ?? ExtractorClasses.DefaultLandingImpact;
        double radius = impact.Area.Radius;
        Assert.True(radius > 0);
        Assert.True(impact.Damage.Amount > 0);
        Assert.NotNull(impact.Push);

        // Raider below (0 cm), at edge (radius - 10 cm), and outside (radius + 200 cm).
        Ares.Raid.World.Enemies.Abilities.ArcBlast blast = new(collision: null, PlayerStartCapsule.Group);
        Vector3D origin = landed.Location with { Z = landed.Location.Z + 5 };
        Ares.Raid.World.Enemies.ArcSensedPlayer[] targets =
        [
            new(1, origin, default, default, false, Ares.Structs.Game.Movement.LocoMode.Walking, null),
            new(2, origin with { X = origin.X + radius - 10 }, default, default, false, Ares.Structs.Game.Movement.LocoMode.Walking, null),
            new(3, origin with { X = origin.X + radius + 200 }, default, default, false, Ares.Structs.Game.Movement.LocoMode.Walking, null),
        ];
        Ares.Common.GameData.ArcExplosion explosion = new(0, "landed extractor", [], 0, false, "", 0, 0, "", 0, "", [impact.Damage], impact.Area, []);
        Ares.Raid.World.Enemies.Abilities.ArcBlastHits hits = blast.Resolve(explosion, origin, targets, []);

        Assert.Contains(hits.Players, hit => hit.Target == 1 && hit.Hit.Damage.Any(part => part.Amount > 0));
        Assert.Contains(hits.Players, hit => hit.Target == 2 && hit.Hit.Damage.Any(part => part.Amount > 0));
        Assert.DoesNotContain(hits.Players, hit => hit.Target == 3);
    }

    private static LandedExtractorStates Raid() => LandedExtractorStates.Of(s_landings, [Layer], Shutdown, 1, Fill)!;

    private static IReadOnlyList<ContainerItem?> Fill(ExtractorHatch hatch, Vector3D place, Random random) => new ContainerItem?[hatch.SlotCount];

    private static ExtractorHatch Hatch(string name) => new(name, name + "Container", new Vector3D(0, 0, 500), 0.5, 8, true, true, null, "Loot", 2, []);

    // Moves the extractors on in half seconds.
    private void RunTo(LandedExtractorStates extractors, double world)
    {
        while (_now < world)
        {
            _now = Math.Min(_now + 0.5, world);
            extractors.Advance(_now, _now - Start);
        }
    }
}
