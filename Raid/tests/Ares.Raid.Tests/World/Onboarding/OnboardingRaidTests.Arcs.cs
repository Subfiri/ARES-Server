using Ares.Common.Game;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Raids;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World.Onboarding;

/// <summary>The ARCs that come for a new player: the Wasp in the mire, and the Snitch once the elevator is called.</summary>
public sealed partial class OnboardingRaidTests
{
    private const string WaspTable = "EGT_StaticWorld_WaspSingle";
    private const string SnitchTable = "EGT_StaticWorld_Snitch_Onboarding";
    private const string CalledTable = "EGT_ScoutReinforcements_Onboarding";
    private const double SnitchDelay = 12;

    private static readonly Lazy<RaidGameData> s_withArcs = new(() => Game(RaidSettings.Default, change: raid => raid with
    {
        Spawners =
        [
            new OnboardingSpawner("Spawner_1", [new TriggerBox(Along(1), default, new Vector3D(300, 124, 200))], 0, Along(1.5), WaspTable, null, "None"),
            new OnboardingSpawner(Elevator, [], SnitchDelay, Along(2), SnitchTable, CalledTable, "None"),
        ],
    }));

    private static ArcWaveRules Waves => s_withArcs.Value.Onboarding.Waves;

    [Fact]
    public void One_wasp_comes_for_the_player_who_walks_into_the_mire_and_no_second_one()
    {
        Walker walker = new(Join(s_withArcs.Value));
        RaidWorld raid = walker.Session.Raid;
        walker.StandUntil(walker.At + 10);
        Assert.Empty(raid.Arcs.Arrivals);

        walker.Stand(Along(1));
        WorldArrival arrival = Assert.Single(raid.Arcs.Arrivals);
        Assert.Equal(Arcs.Wasp, arrival.Class);
        Assert.Equal(Along(1.5) with { Z = s_start.Z + Waves.Height }, arrival.Location);
        Assert.Empty(raid.Arcs.All);
        walker.StandUntil(walker.At + Waves.MaxDelaySeconds + 0.5);
        WorldArc wasp = Assert.Single(raid.Arcs.All);
        Assert.Equal(walker.Session.Player.AiTarget, raid.Arcs.Target(wasp));

        // Coming by again brings no other, and this one calls none.
        walker.Stand(Along(1.3));
        walker.Stand(Along(1));
        walker.StandUntil(walker.At + 20);
        Assert.Single(raid.Arcs.All);
        Assert.Empty(raid.Arcs.Arrivals);
    }

    [Fact]
    public void A_snitch_is_sent_twelve_seconds_after_the_call_of_the_elevator_and_calls_one_wasp()
    {
        Walker walker = new(Join(s_withArcs.Value));
        RaidWorld raid = walker.Session.Raid;
        walker.Stand(Along(2.2));
        double called = CallElevator(walker);

        walker.StandUntil(called + SnitchDelay - 0.2);
        Assert.Empty(raid.Arcs.Arrivals);
        walker.StandUntil(called + SnitchDelay + 0.2);
        Assert.Equal(Arcs.Snitch, Assert.Single(raid.Arcs.Arrivals).Class);

        // The player stays below it until its help is there.
        walker.StandUntil(called + 120);
        Assert.Equal([Arcs.Snitch, Arcs.Wasp], raid.Arcs.All.Select(arc => arc.Class));
    }

    [Fact]
    public void Only_in_that_raid_does_a_snitch_call_a_single_wasp()
    {
        ArcCalledGroup there = Assert.Single(s_withArcs.Value.ArcBuilds[Arcs.Snitch].Profile.Reinforcement!.Arrival!.Groups);
        Assert.Equal(Arcs.Wasp, Assert.Single(there.Arcs));
        Assert.True(Assert.Single(TestGameData.Arc(Arcs.Snitch).Profile.Reinforcement!.Arrival!.Groups).Arcs.Count > 1);
        Assert.Null(new ScriptedPlayer().Raid.OnboardingArcs);
    }

    [Fact]
    public void An_arc_that_was_sent_patrols_the_path_of_its_spawner()
    {
        SplinePathPlacement path = TestGameData.Dam.SplinePaths.First(candidate => candidate.Points.Length > 10 && candidate.Points.Max(point => ArcRoutes.Distance(point, candidate.Points[0])) > 8000);
        Walker walker = new(Join(Game(RaidSettings.Default, change: raid => raid with
        {
            Spawners = [new OnboardingSpawner("Spawner_1", [new TriggerBox(Along(1), default, new Vector3D(300, 124, 200))], 0, path.Points[0], WaspTable, null, path.Name)],
        })));
        WorldArcs arcs = walker.Session.Raid.Arcs;
        arcs.Dormancy = false;
        walker.Stand(Along(1));

        // Nobody is there for it once it arrives, so it goes on patrol.
        Assert.Equal(AdminRefusal.None, walker.Session.Channels.Vanish(true, out _));
        walker.StandUntil(walker.At + Waves.MaxDelaySeconds + 0.5);
        WorldArc wasp = Assert.Single(arcs.All);

        double farthest = 0;
        for (int second = 0; second < 90; second++)
        {
            walker.StandUntil(walker.At + 1);
            Vector3D at = arcs.Pose(wasp).Location;
            farthest = Math.Max(farthest, ArcRoutes.Distance(at with { Z = path.Points[0].Z }, path.Points[0]));
        }

        Assert.True(farthest > 3000, $"it only got {farthest} cm away");
    }

    /// <summary>The whole way of the real map: one Wasp in the mire, which attacks, then the Snitch and the Wasp it calls.</summary>
    [RealDataFact]
    public void The_arcs_of_the_real_map_come_attack_and_are_three_in_all()
    {
        Assert.SkipUnless(File.Exists(Path.Combine(RealGameData.Directory!, MapTables.LevelCopies(GameNames.Maps.Onboarding))), "The game data was extracted without the onboarding raid.");
        GameDataSet data = GameDataSet.Load(RealGameData.Directory!, MapSelection.Only(GameNames.Maps.Onboarding));
        RaidGameData game = new(data, data.Map(GameNames.Maps.Onboarding), ShippedContent.Value);
        MapCollision collision = MapCollisionLoader.Load(RealGameData.Directory!, GameNames.Maps.Onboarding, out string? problem)!;
        Assert.Null(problem);
        Walker walker = new(Join(game, collision: collision));
        RaidWorld raid = walker.Session.Raid;
        OnboardingSpawner mire = game.Map.Onboarding!.Spawners.Single(spawner => spawner.Triggers.Length > 0);
        OnboardingSpawner elevator = game.Map.Onboarding.Spawners.Single(spawner => spawner.Triggers.Length == 0);
        Assert.All([mire, elevator], spawner => Assert.Contains(game.Map.SplinePaths, path => path.Name == spawner.Path));
        Assert.Equal(elevator.Actor, Assert.Single(raid.Extraction.Points).Name);

        Vector3D box = mire.Triggers[0].Center;
        walker.Stand(box with { Z = raid.Collision!.GroundHeight(box.X, box.Y, box.Z, 1000, PlacementFlags.BlocksPawn)!.Value });
        WorldArrival arrival = Assert.Single(raid.Arcs.Arrivals);
        Assert.InRange(ArcRoutes.Distance(arrival.Location with { Z = mire.Location.Z }, mire.Location), 0, 300);
        walker.StandUntil(walker.At + 60);
        WorldArc wasp = Assert.Single(raid.Arcs.All);
        Assert.Equal(Arcs.Wasp, wasp.Class);
        Assert.True(raid.PlayerDamage.Events.Any(line => line.Contains("wasp", StringComparison.OrdinalIgnoreCase)), "the Wasp never hit the player");

        Assert.True(raid.Arcs.Kill(wasp));
        Vector3D before = raid.Extraction.Points[0].Placement.Location;
        walker.Session.Member.Vitals.ReviveFully();
        walker.Stand(before with { X = before.X + 1500, Z = raid.Collision.GroundHeight(before.X + 1500, before.Y, before.Z + 200, 2000, PlacementFlags.BlocksPawn)!.Value });
        double called = CallElevator(walker);
        walker.StandUntil(called + SnitchDelay + Waves.MaxDelaySeconds + 0.5);
        Assert.Equal([Arcs.Wasp, Arcs.Snitch], raid.Arcs.All.Select(arc => arc.Class));
        walker.StandUntil(called + 150);
        Assert.Equal([Arcs.Wasp, Arcs.Snitch, Arcs.Wasp], raid.Arcs.All.Select(arc => arc.Class));
    }

    // The player calls the elevator; the raid clock at which the call is done.
    private static double CallElevator(Walker walker)
    {
        RaidWorld raid = walker.Session.Raid;
        ExtractionPoint point = Assert.Single(raid.Extraction.Points);
        int button = point.Model.Buttons.ToList().FindIndex(candidate => candidate.Role == ExtractionButtonRole.Summon);
        ExtractionCall call = Assert.NotNull(raid.ExtractionStates.Call(point.Index, button, walker.Session.Member.Id, raid.WorldSeconds(walker.At)));
        return walker.At + call.EndsAt(point.Model) - call.PressedAt;
    }
}
