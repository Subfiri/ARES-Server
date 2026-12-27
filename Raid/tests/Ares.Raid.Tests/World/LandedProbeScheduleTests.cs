using System.Collections.Immutable;
using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>When and where ARC Probes come down in a raid, and what one does until it is gone.</summary>
public sealed class LandedProbeScheduleTests
{
    private const string Condition = "ProbeHeist";
    private const double Tick = 0.1;
    private const long Raider = 7;

    // The probe of these tests comes down this many seconds into the raid.
    private const double StartsAt = 10;

    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.Spaceport)]
    [InlineData(GameNames.Maps.BlueGate)]
    [InlineData(GameNames.Maps.BuriedCity)]
    public void Prospecting_Probes_brings_one_probe_after_another_until_the_places_run_out(string name)
    {
        MapData map = Map(name);
        RoundConfiguration round = RealGameData.Data.MapConditions[Condition];
        ImmutableArray<ProbeLanding> landings = Plan(map, round, 1);

        Assert.Equal(landings.AsEnumerable(), Plan(map, round, 1));
        Assert.NotEqual(landings.AsEnumerable(), Plan(map, round, 2));
        Assert.InRange(landings[0].StartsAt, 30, 90.2);
        Assert.Equal(landings.Length, landings.Select(landing => landing.Place.Location).Distinct().Count());
        Assert.InRange(landings.Length, 15, map.ProbeLandings.Max(activity => activity.Spots.Length));

        // Those with better loot are rarer, and both come one at a time.
        double[] common = Times(landings, LandedProbeClasses.Common);
        double[] better = Times(landings, LandedProbeClasses.HighTier);
        Assert.True(better.Length > 2 && common.Length > better.Length);
        Assert.All(common.Zip(common.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 30, 60));
        Assert.All(better.Zip(better.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 90, 120));
    }

    [Fact]
    public void A_regular_raid_has_a_few_and_some_maps_none()
    {
        MapData dam = Map(GameNames.Maps.Dam);
        RoundConfiguration round = dam.Rounds[0];
        ImmutableArray<ProbeLanding> landings = Plan(dam, round, 1);

        Assert.All(landings, landing => Assert.StartsWith(LandedProbeClasses.Common, landing.Place.Class, StringComparison.Ordinal));
        Assert.InRange(landings[0].StartsAt, 220, 270);
        Assert.InRange(landings.Length, 5, 10);
        Assert.All(landings, landing => Assert.InRange(landing.StartsAt, 0, round.MaxSessionLength));
        Assert.All(RealGameData.Data.Maps.Where(map => map.ProbeLandings.IsDefaultOrEmpty), map => Assert.Null(Of(map, round, RealGameData.Data.LandedProbes)));
    }

    /// <summary>Ceasefire has some that only start to come at a random moment about the middle of the raid.</summary>
    [Fact]
    public void Some_come_only_from_the_middle_of_the_raid_on()
    {
        MapData dam = Map(GameNames.Maps.Dam);
        RoundConfiguration round = RealGameData.Data.MapConditions["Ceasefire"];
        double end = round.MaxSessionLength - round.GracePeriod;

        double[] first = [.. Enumerable.Range(1, 10).Select(seed => Times(Plan(dam, round, seed), LandedProbeClasses.HighTier)[0])];

        Assert.All(first, time => Assert.InRange(time, end - LandedProbeClasses.MidpointMaxSecondsBeforeEnd + 90, end - LandedProbeClasses.MidpointMinSecondsBeforeEnd + 120.2));
        Assert.Equal(first.Length, first.Distinct().Count());
    }

    [Fact]
    public void A_probe_nobody_breaches_takes_off_again()
    {
        LandedProbes probes = Single(LandedProbeClasses.Common);
        LandedProbe kind = Kind(LandedProbeClasses.Common);

        // The session clock and the raid's do not start together.
        const double WorldStart = 100;
        List<(LandedProbeState? State, double At)> states = [];
        for (double elapsed = 0; elapsed < 600; elapsed += Tick)
        {
            probes.Advance(WorldStart + elapsed, elapsed);
            LandedProbeState? state = probes.Get(0)?.State;
            if (states.Count == 0 || states[^1].State != state)
            {
                states.Add((state, elapsed));
            }

            Assert.Equal(state is LandedProbeState.Active or LandedProbeState.Finalizing or LandedProbeState.Leaving, probes.Stands(0));
            Assert.Equal(!probes.Stands(0), probes.States.Get(0).Locked);
        }

        Assert.Equal([null, LandedProbeState.Landing, LandedProbeState.Active, LandedProbeState.Finalizing, LandedProbeState.Leaving, LandedProbeState.Launched, null], states.Select(entry => entry.State));
        double[] took = [.. states.Zip(states.Skip(1), (state, next) => next.At - state.At)];
        double[] expected = [StartsAt, kind.LandingSeconds, 360, 60, 20, kind.LiftoffSeconds];
        Assert.All(took.Zip(expected), pair => Assert.InRange(pair.First, pair.Second - 0.11, pair.Second + 0.11));
    }

    [Fact]
    public void Its_time_stands_still_while_someone_breaches_it_and_an_open_one_stays()
    {
        LandedProbes probes = Single(LandedProbeClasses.Common);
        double landed = StartsAt + Kind(LandedProbeClasses.Common).LandingSeconds;
        double now = 0;
        Assert.False(probes.States.TryBreach(0, Raider, 0, 15));
        RunTo(landed - 1);
        Assert.Equal(LandedProbeState.Landing, probes.Get(0)?.State);
        Assert.False(probes.States.TryBreach(0, Raider, now, 15));

        RunTo(landed + 350);
        Assert.True(probes.States.TryBreach(0, Raider, now, 15));
        RunTo(now + 5);
        Assert.Equal(LandedProbeState.Breaching, probes.Get(0)?.State);
        probes.States.ReleaseBreach(0, Raider, now);
        RunTo(now + 9);
        Assert.Equal(LandedProbeState.Active, probes.Get(0)?.State);
        RunTo(now + 2);
        Assert.Equal(LandedProbeState.Finalizing, probes.Get(0)?.State);

        Assert.True(probes.States.TryBreach(0, Raider, now, 15));
        RunTo(now + 11);
        Assert.Equal(LandedProbeState.Breached, probes.Get(0)?.State);
        RunTo(now + 1000);
        Assert.Equal((LandedProbeState.Breached, true, true), (probes.Get(0)!.Value.State, probes.Stands(0), probes.States.Get(0).Searchable));
        return;

        void RunTo(double time)
        {
            for (; now < time; now += Tick)
            {
                probes.Advance(now, now);
            }
        }
    }

    [Fact]
    public void A_landed_probe_is_loud_once_and_the_better_one_calls_two_waves()
    {
        LandedProbes probes = Single(LandedProbeClasses.HighTier);
        ProbeAlarm alarm = Kind(LandedProbeClasses.HighTier).Probe.Alarm!;
        double landed = StartsAt + Kind(LandedProbeClasses.HighTier).LandingSeconds + 1;
        Assert.Equal((0, 0), Listen(probes, 0, landed));

        // It goes on after the raider lets go, and does not start over when they come back.
        Assert.True(probes.States.TryBreach(0, Raider, landed, 15));
        Assert.Equal((5, 1), Listen(probes, landed, landed + 4.95));
        probes.States.ReleaseBreach(0, Raider, landed + 5);
        (int noises, int calls) = Listen(probes, landed + 5, landed + 100);
        Assert.InRange(noises, 24, 25);
        Assert.Equal(0, calls);
        Assert.True(probes.States.TryBreach(0, Raider, landed + 100, 15));
        Assert.Equal((0, 0), Listen(probes, landed + 100, landed + 150));
        Assert.Equal((30, 1, 2, 30), (alarm.NoiseSeconds, alarm.CallChance, alarm.Waves, alarm.WaveSeconds));
    }

    [Fact]
    public void A_probe_falls_silent_once_it_is_open()
    {
        LandedProbes probes = Single(LandedProbeClasses.HighTier);
        double landed = StartsAt + Kind(LandedProbeClasses.HighTier).LandingSeconds + 1;
        Listen(probes, 0, landed);
        Assert.True(probes.States.TryBreach(0, Raider, landed, 15));

        Assert.InRange(Listen(probes, landed, landed + 60).Noises, 15, 16);
    }

    [Fact]
    public void A_probe_falls_silent_once_it_takes_off()
    {
        LandedProbes probes = Single(LandedProbeClasses.HighTier);
        double leaves = StartsAt + Kind(LandedProbeClasses.HighTier).LandingSeconds + LandedProbeClasses.ActiveSeconds + LandedProbeClasses.FinalizingSeconds + LandedProbeClasses.LeavingSeconds;
        Listen(probes, 0, leaves - 3);
        Assert.True(probes.States.TryBreach(0, Raider, leaves - 3, 15));
        Listen(probes, leaves - 3, leaves - 2);
        probes.States.ReleaseBreach(0, Raider, leaves - 2);

        // The second of the breach did not count, so it has three left.
        Assert.InRange(Listen(probes, leaves - 2, leaves + 60).Noises, 2, 4);
        Assert.Null(probes.Get(0));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    public void A_crashed_probe_is_loud_at_every_breach_and_calls_again_only_after_a_while(double chance, int calls)
    {
        MapData map = Map(GameNames.Maps.Dam);
        string probe = Class(RealGameData.Data.CrashedArcs.Keys, CrashedArcClasses.Probe);
        Dictionary<string, CrashedArc> kinds = RealGameData.Data.CrashedArcs.ToDictionary(kind => kind.Key,
            kind => kind.Value with { Alarm = kind.Value.Alarm is { } alarm ? alarm with { CallChance = chance } : null });
        CrashedArcs wrecks = CrashedArcs.Of(kinds, map, map.Rounds[0].ContentQuery, [], 1, (_, _, _, _) => [])!;
        int wreck = Enumerable.Range(0, wrecks.States.Count).First(index => wrecks.Place(index).Class == probe);
        ProbeAlarm own = kinds[probe].Alarm!;
        Assert.Equal((45, 120, 1), (own.NoiseSeconds, own.CallCooldownSeconds, own.Waves));

        int called = 0;
        foreach (double start in (double[])[0, 100, 130])
        {
            Assert.True(wrecks.States.TryBreach(wreck, Raider, start, 15));
            (int noises, int came) = Listen(wrecks, start, start + 1);
            wrecks.States.ReleaseBreach(wreck, Raider, start + 1);
            Assert.InRange(noises + Listen(wrecks, start + 1, start + 1.5).Noises, 1, 2);
            called += came;
        }

        Assert.Equal(calls, called);
    }

    [Fact]
    public void About_a_third_of_the_crashed_probes_and_no_courier_call_ARCs()
    {
        IReadOnlyDictionary<string, CrashedArc> kinds = Kinds().Crashed;
        Assert.Null(kinds[Class(kinds.Keys, CrashedArcClasses.Courier)].Alarm);
        Assert.Equal(0.33, kinds[Class(kinds.Keys, CrashedArcClasses.Probe)].Alarm!.CallChance, 2);
        Assert.All(Kinds().Landed.Values.Select(kind => kind.Probe.Alarm!), alarm => Assert.Contains(alarm.EnemyTable, RealGameData.Data.EnemyTables.Keys));
    }

    /// <summary>The prompts are computed from the probe's place, so a mistake there would leave them in the air or in the ground.</summary>
    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.BlueGate)]
    public void Raiders_can_stand_at_a_probe_at_every_place(string name)
    {
        MapData map = Map(name);
        CollisionTrees trees = new(RealMaps.Collision(name), MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out _));
        CollisionWorld bare = new(trees);
        string type = Class(Kinds().Landed.Keys, LandedProbeClasses.Common);
        ProbeSpot[] spots = [.. map.ProbeLandings[0].Spots];
        CollisionWorld world = new(trees, arrivals: [.. spots.Select(spot => new Arrival(type[..type.LastIndexOf('.')], spot.Location, default, () => true))]);
        Assert.Empty(world.TakeGone());
        Assert.All(spots, spot =>
        {
            Assert.True(Top(world, spot.Location) > Top(bare, spot.Location) + 50, $"nothing stands at {spot.Location}");
            Assert.True(Enumerable.Range(0, 16).Any(step => Fits(world, spot.Location, step * Math.PI / 8)), $"nobody reaches the probe at {spot.Location}");
        });
        return;

        static double Top(CollisionWorld world, Vector3D place) =>
            world.Raycast(place with { Z = place.Z + 400 }, -Vector3.UnitZ, 700, CollisionChannel.Pawn, CollisionComplexity.Simple)?.Point.Z ?? place.Z - 300;

        // A character's capsule has 30 cm of radius; the prompts are about 1 m above the ground.
        static bool Fits(CollisionWorld world, Vector3D place, double angle)
        {
            (double sine, double cosine) = Math.SinCos(angle);
            Vector3D above = new(place.X + (150 * cosine), place.Y + (150 * sine), place.Z + 200);
            return world.SweepSphere(above, above with { Z = above.Z - 400 }, 30, CollisionChannel.Pawn, CollisionComplexity.Simple) is { StartPenetrating: false } ground
                && Math.Abs(ground.Distance - 170) < 120;
        }
    }

    private static (int Noises, int Calls) Listen(LandedProbes probes, double from, double to) => Listen(probes.Alarms, now => probes.Advance(now, now), from, to);

    private static (int Noises, int Calls) Listen(CrashedArcs wrecks, double from, double to) => Listen(wrecks.Alarms, wrecks.Advance, from, to);

    // What the probes did until a time.
    private static (int Noises, int Calls) Listen(ProbeAlarms alarms, Action<double> advance, double from, double to)
    {
        (int noises, int calls) = (0, 0);
        for (double now = from; now < to; now += Tick)
        {
            advance(now);
            while (alarms.TryTakeNoise(out _))
            {
                noises++;
            }

            while (alarms.TryTakeCall(out ProbeCall call))
            {
                Assert.Equal((Raider, calls), (call.Player, calls));
                calls++;
            }
        }

        return (noises, calls);
    }

    // A raid with a single probe.
    private static LandedProbes Single(string package)
    {
        MapData dam = Map(GameNames.Maps.Dam);
        string type = Class(Kinds().Landed.Keys, package);
        ProbeLandings landings = new("Test/0", ["Standard"], null, type, StartsAt, StartsAt, 0, [new ProbeSpot("Cell", null, "Spot", new Vector3D(100, 200, 300))]);
        MapData map = new SyntheticGameData().WithMap(content => content with { Rounds = dam.Rounds, ProbeLandings = [landings] }).Build().Maps[0];
        return Assert.IsType<LandedProbes>(Of(map, map.Rounds[0], Kinds().Landed));
    }

    private static LandedProbes? Of(MapData map, RoundConfiguration round, IReadOnlyDictionary<string, LandedProbe> kinds) =>
        LandedProbes.Of(kinds, map, round.ContentQuery, new RaidTimer(round), [], 1, (_, _, _, _) => []);

    private static ImmutableArray<ProbeLanding> Plan(MapData map, RoundConfiguration round, int seed) =>
        LandedProbes.Plan(map.ProbeLandings, round.ContentQuery, new RaidTimer(round), [.. map.DataLayers.Select(layer => layer.Name)], seed);

    private static double[] Times(ImmutableArray<ProbeLanding> landings, string package) =>
        [.. landings.Where(landing => landing.Place.Class.StartsWith($"{package}.", StringComparison.Ordinal)).Select(landing => landing.StartsAt)];

    private static LandedProbe Kind(string package) => Kinds().Landed[Class(Kinds().Landed.Keys, package)];

    private static string Class(IEnumerable<string> classes, string package) => Assert.Single(classes, type => type.StartsWith($"{package}.", StringComparison.Ordinal));

    private static (IReadOnlyDictionary<string, LandedProbe> Landed, IReadOnlyDictionary<string, CrashedArc> Crashed) Kinds()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.LandedProbes.Count == 0, "the game data is older than the landed ARC Probes");
        return (data.LandedProbes, data.CrashedArcs);
    }

    private static MapData Map(string name)
    {
        _ = Kinds();
        return RealGameData.Data.Map(name);
    }
}
