using Ares.Common.Game.Enemies;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using static Ares.Raid.Tests.World.ArcPopulationRaid;

namespace Ares.Raid.Tests.World;

public sealed class ArcPopulationRespawnTests
{
    [Fact]
    public void A_dead_group_comes_back_whole_after_its_last_death_near_it_away_from_the_player()
    {
        ArcPopulationRaid raid = Filled(Profile with { AirStrike = Strike }, 3);
        raid.Kill(raid.Arcs.All[0]);
        raid.Run(100);
        raid.Kill(raid.Arcs.All[1]);
        raid.Kill(raid.Arcs.All[2]);
        Vector3D died = raid.Arcs.All[1].Location;
        // The player is before the place along the route, so the group arrives beyond it.
        raid.Stand(died.X - 15000);
        raid.Run(149);
        Assert.Equal((3, 0, 0), (raid.Arcs.All.Count, raid.Population.LivingArcs, raid.Population.BudgetUsed));
        raid.Run(6 + ArrivalSeconds);
        WorldArc[] back = [.. raid.Living];
        Assert.Equal(3, back.Length);
        Assert.All(back, arc => Assert.InRange(arc.Location.X, died.X + 5000 - 1500, died.X + 5000 + 1500));
        Assert.Same(raid.Arcs.All[0].Spawner, back[0].Spawner);
    }

    [Fact]
    public void The_log_tells_new_arcs_from_those_that_came_back_and_how_long_they_were_gone()
    {
        ArcPopulationRaid raid = Filled(Profile with { AirStrike = Strike }, 1);
        raid.KillAll();
        raid.Run(156 + ArrivalSeconds);

        string[] spawned = [.. raid.Arcs.DamageEvents.Where(entry => entry.Name == ArcPopulation.SpawnedEventName).Select(entry => entry.Entry)];
        Assert.Equal(2, spawned.Length);
        Assert.StartsWith($"arc #0 {raid.Arcs.All[0].Class.Name} new at ", spawned[0], StringComparison.Ordinal);
        Assert.Matches($@"^arc #1 {raid.Arcs.All[0].Class.Name} back after 15\d\.\d s at ", spawned[1]);
    }

    [Fact]
    public void Members_of_a_group_that_comes_back_arrive_one_after_the_other()
    {
        ArcPopulationRaid raid = Filled(Profile with { AirStrike = Strike with { MemberMinSeconds = 2, MemberMaxSeconds = 2 } }, 3);
        raid.KillAll();
        raid.Run(150);
        List<double> arrivals = [];
        for (int known = raid.Arcs.All.Count; arrivals.Count < 3 && raid.Now < 2000;)
        {
            raid.Run(Step);
            if (raid.Arcs.All.Count <= known)
            {
                continue;
            }

            known = raid.Arcs.All.Count;
            arrivals.Add(raid.Now);
        }

        Assert.InRange(arrivals[1] - arrivals[0], 1.9, 2.1);
        Assert.InRange(arrivals[2] - arrivals[1], 1.9, 2.1);
    }

    [Fact]
    public void A_group_drops_in_in_plain_sight_each_arc_where_its_trail_hits()
    {
        ArcPopulationRaid raid = Filled(Profile with { AirStrike = Strike }, 3);
        raid.Sees = (_, _) => true;
        raid.KillAll();
        while (raid.Arcs.Arrivals.Count < 3 && raid.Now < 2000)
        {
            raid.Run(Step);
        }

        // On their way they are no ARCs yet, but have their share of the budget.
        Assert.Equal((3, 0, 3, 3 * Cost), (raid.Arcs.All.Count, raid.Population.LivingArcs, raid.Population.QueuedArcs, raid.Population.BudgetUsed));
        WorldArrival[] arrivals = [.. raid.Arcs.Arrivals];
        Assert.Equal(3, arrivals.Select(arrival => arrival.Location).Distinct().Count());
        foreach (WorldArrival arrival in arrivals)
        {
            raid.Run(arrival.LandsAt - raid.Now - Step);
            Assert.Equal(3 + arrival.Number, raid.Arcs.All.Count);
            raid.Run(3 * Step);
            Assert.Equal((4 + arrival.Number, arrival.Location, arrival.Class), (raid.Arcs.All.Count, raid.Arcs.All[^1].Location, raid.Arcs.All[^1].Class));
        }

        Assert.Equal((3, 0, 3 * Cost), (raid.Population.LivingArcs, raid.Population.QueuedArcs, raid.Population.BudgetUsed));
    }

    [Fact]
    public void A_group_does_not_drop_in_too_near_a_player()
    {
        ArcPopulationRaid raid = Filled(Profile with { AirStrike = Strike with { Distance = 0 } }, 1);
        raid.KillAll();
        Vector3D died = raid.Arcs.All[0].Location;
        raid.Stand(died.X + 1000);
        raid.Run(300);
        Assert.Empty(raid.Arcs.Arrivals);

        // It tries again a few seconds later.
        raid.Stand(died.X + 10000);
        raid.Run(3 + ArrivalSeconds);
        Assert.Equal(1, raid.Population.LivingArcs);
    }

    [Fact]
    public void Despawning_the_arcs_calls_off_a_group_on_its_way_down()
    {
        ArcPopulationRaid raid = Filled(Profile with { AirStrike = Strike }, 2);
        raid.KillAll();
        while (raid.Arcs.Arrivals.Count < 2 && raid.Now < 2000)
        {
            raid.Run(Step);
        }

        raid.Arcs.DespawnAll();
        raid.Run(148);
        Assert.Equal((2, 0, 0), (raid.Arcs.All.Count, raid.Population.QueuedArcs, raid.Population.BudgetUsed));
        raid.Run(8 + ArrivalSeconds);
        Assert.Equal(2, raid.Population.LivingArcs);
    }

    [Fact]
    public void A_dead_member_comes_back_alone_while_the_others_live()
    {
        ArcPopulationRaid raid = Filled(Profile with { AirStrike = Strike, Sneak = Sneak }, 3);
        raid.Kill(raid.Arcs.All[0]);
        raid.Kill(raid.Arcs.All[1]);
        raid.Run(239);
        Assert.Equal(1, raid.Population.LivingArcs);
        raid.Run(30);
        Assert.Equal((5, 3), (raid.Arcs.All.Count, raid.Population.LivingArcs));
        // Never near the player.
        Assert.All(raid.Arcs.All.Skip(3), arc => Assert.True(ArcRoutes.Distance(arc.Location, raid.Players[0].Location) >= Sneak.MinDistanceToPlayer));
    }

    [Fact]
    public void A_member_comes_back_alone_only_out_of_sight_of_the_players_near_enough_to_count()
    {
        ArcPopulationRaid raid = Filled(Profile with { Sneak = Sneak with { SightDistance = 1e6 } }, 2);
        raid.Sees = (_, _) => true;
        raid.Kill(raid.Arcs.All[0]);
        raid.Run(400);
        Assert.Equal(1, raid.Population.LivingArcs);
        // It tried every ten seconds, not at every look.
        Assert.InRange(raid.Looks.Count, 5, 20);
        raid.Sees = (_, _) => false;
        raid.Run(30);
        Assert.Equal(2, raid.Population.LivingArcs);

        ArcPopulationRaid far = Filled(Profile with { Sneak = Sneak with { SightDistance = 0 } }, 2);
        far.Sees = (_, _) => true;
        far.Kill(far.Arcs.All[0]);
        far.Run(280);
        Assert.Equal(2, far.Population.LivingArcs);
    }

    [Fact]
    public void Dead_arcs_stay_dead_at_a_spawner_without_respawns()
    {
        ArcPopulationRaid raid = Filled(Profile, 2);
        raid.KillAll();
        raid.Run(2000);
        raid.Stand(500000);
        raid.Run(5);
        raid.Stand(RouteLength / 2, 10000);
        raid.Run(100);
        Assert.Equal((2, 0), (raid.Arcs.All.Count, raid.Population.LivingArcs));
    }

    [Fact]
    public void A_restocking_spawner_draws_a_new_group_in_place_once_no_player_is_too_near()
    {
        ArcPopulationRaid raid = new(Settings(Profile with { RestockSeconds = 900 }), [Spawner("a")], [Wasps(2)]);
        raid.Stand(20000);
        raid.Run(1);
        raid.Kill(raid.Arcs.All[0]);
        raid.Run(1000);
        Assert.Equal(2, raid.Arcs.All.Count);
        raid.Kill(raid.Arcs.All[1]);
        raid.Run(895);
        Assert.Equal(2, raid.Arcs.All.Count);
        raid.Stand(2000);
        raid.Run(20);
        Assert.Equal(2, raid.Arcs.All.Count);
        raid.Stand(20000);
        raid.Run(12);
        Assert.Equal((4, 2, 1), (raid.Arcs.All.Count, raid.Population.LivingArcs, raid.Population.ActiveSpawners));
        Assert.All(raid.Living, arc => Assert.Equal(raid.Arcs.All[0].Spawner!.Location, arc.Location));
    }

    [Fact]
    public void A_spawner_with_posts_takes_them_by_turns()
    {
        ArcPost[] posts = [.. Enumerable.Range(1, 3).Select(index => new ArcPost(new Vector3D(index * 1000, 0, 5000), new Rotator(0, index * 10, 0), [], false))];
        ArcPopulationRaid raid = new(Settings(Profile with { RestockSeconds = 100 }), [Spawner("a") with { Posts = posts }], [Table((Arcs.Turret.EnemyType, 1, 1))]);
        raid.Stand(20000);
        for (int round = 0; round < 4; round++)
        {
            raid.Run(130);
            Assert.Equal(round + 1, raid.Arcs.All.Count);
            raid.KillAll();
        }

        WorldArc[] turrets = [.. raid.Arcs.All];
        Assert.All(turrets, turret => Assert.Contains(posts, post => post.Location == turret.Location && post.Rotation == turret.Rotation));
        Assert.Equal(3, turrets.Take(3).Select(turret => turret.Location).Distinct().Count());
        Assert.Equal(turrets[0].Location, turrets[3].Location);
    }

    [Fact]
    public void A_group_that_first_arrives_as_a_respawned_one_drops_in_at_once()
    {
        ArcSpawnerProfile profile = Profile with { FirstSpawn = ArcFirstSpawn.AirStrike, AirStrike = Strike with { Seconds = 9999 } };
        ArcPopulationRaid raid = new(Settings(profile), [Spawner("a", RouteLength / 2, route: true)], [Wasps(2)]) { Sees = (_, _) => true };
        raid.Stand((RouteLength / 2) - 20000);
        while (raid.Arcs.Arrivals.Count < 2 && raid.Now < 1025)
        {
            raid.Run(Step);
        }

        Assert.Equal((0, 2), (raid.Arcs.All.Count, raid.Arcs.Arrivals.Count));
        raid.Run(ArrivalSeconds + 0.5);
        Assert.Equal(2, raid.Arcs.All.Count);
        // Near the spawner, pushed away from the player, not at the moving spawn point.
        Assert.All(raid.Arcs.All, arc => Assert.InRange(arc.Location.X, (RouteLength / 2) + 5000 - 1500, (RouteLength / 2) + 5000 + 1500));

        raid.KillAll();
        raid.Run(1000);
        Assert.Equal(0, raid.Population.LivingArcs);
    }

    [Fact]
    public void After_the_operator_cleared_the_map_groups_come_back_no_sooner_than_after_a_death()
    {
        ArcSpawnerProfile profile = Profile with { AirStrike = Strike };
        ArcPopulationSettings settings = Settings(profile, 3 * Cost);
        ArcPopulationRaid raid = new(settings with { Budget = settings.Budget with { SpawnsPerSecond = 0.5 } }, [Spawner("a"), Spawner("b", 500)], [Wasps(2)]);
        raid.Stand(20000);
        raid.Run(1);
        // One has spawned, one is queued, and the other spawner's group waits for room.
        Assert.Equal((1, 1), (raid.Population.LivingArcs, raid.Population.QueuedArcs));
        Assert.Equal(1, raid.Arcs.DespawnAll());
        raid.Run(148);
        Assert.Equal((0, 0, 0), (raid.Population.LivingArcs, raid.Population.QueuedArcs, raid.Population.BudgetUsed));
        raid.Run(15 + ArrivalSeconds);
        Assert.Equal(2, raid.Population.LivingArcs);
    }

    [Fact]
    public void Members_left_out_for_the_budget_come_later_when_there_is_room()
    {
        ArcPopulationRaid raid = new(Settings(Profile with { Sneak = Sneak }, 100 * Cost), [Spawner("a", route: true)], [Wasps(4)]);
        for (int index = 0; index < 90; index++)
        {
            Assert.NotNull(raid.Arcs.Spawn(Arcs.Wasp, new Vector3D(index * 1000, 80000, 5000), default));
        }

        raid.Stand(RouteLength / 2, 10000);
        raid.Run(400);
        Assert.Equal(92, raid.Population.LivingArcs);
        foreach (WorldArc arc in raid.Arcs.All.Take(50).ToArray())
        {
            raid.Kill(arc);
        }

        raid.Run(60);
        Assert.Equal(44, raid.Population.LivingArcs);
    }

    // A raid whose one spawner, on the route, has spawned its Wasps, with a player 100 m beside the route's middle.
    private static ArcPopulationRaid Filled(ArcSpawnerProfile profile, int wasps)
    {
        ArcPopulationRaid raid = new(Settings(profile), [Spawner("a", route: true)], [Wasps(wasps)]);
        raid.Stand(RouteLength / 2, 10000);
        raid.Run(1);
        Assert.Equal(wasps, raid.Arcs.All.Count);
        return raid;
    }
}
