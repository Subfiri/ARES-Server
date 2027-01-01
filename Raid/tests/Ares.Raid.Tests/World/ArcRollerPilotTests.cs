using System.Diagnostics;
using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using static Ares.Raid.Tests.World.ArcMeetings;
using static Ares.Raid.Tests.World.ArcRollerTests;

namespace Ares.Raid.Tests.World;

/// <summary>What drives a rolling ARC: roaming around its home, searching, chasing, stopping, and what it does when it cannot get on.</summary>
public sealed class ArcRollerPilotTests
{
    private const string PopType = "DA_EnemyType_RollBot_Pop";

    private static readonly ArcRollingProfile s_pop = ArcRollingProfile.Default;
    private static readonly CollisionWorld s_floor = NewWorld();

    [Fact]
    public void Dormant_it_never_moves_and_costs_nothing_once_it_lies()
    {
        ArcRollerPilot pop = Placed(s_floor, null, 1);
        double time = Run(pop, 0, 1, ArcRollerMode.Dormant);
        (Vector3D at, long queries) = (pop.Body.Location, pop.Body.MapQueries);
        Run(pop, time, 60, ArcRollerMode.Dormant, _ => new Vector3D(500, 0, 0));
        Assert.Equal((at, queries), (pop.Body.Location, pop.Body.MapQueries));
        Assert.True(pop.Body.Asleep);
    }

    [Fact]
    public void It_holds_from_the_moment_it_brakes_until_it_sets_off()
    {
        ArcRollerPilot pop = Placed(s_floor, null, 1);
        Assert.True(pop.Holds);
        double time = Run(pop, 0, 1, ArcRollerMode.Stop);
        Assert.True(pop.Holds);

        time = Run(pop, time, Step, ArcRollerMode.Chase, _ => new Vector3D(6000, 0, 0));
        Assert.False(pop.Holds);
        time = Run(pop, time, 3, ArcRollerMode.Chase, _ => new Vector3D(6000, 0, 0), () => Assert.False(pop.Holds));

        Run(pop, time, Step, ArcRollerMode.Stop);
        Assert.True(pop.Holds);
        Assert.InRange(Speed(pop.Body.Pose), 300, 2000);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Roaming_it_stays_around_its_home_and_pauses_between_its_legs(bool mapped)
    {
        for (int seed = 0; seed < 6; seed++)
        {
            ArcRollerPilot pop = Placed(s_floor, mapped ? new FakePaths() : null, seed);
            double farthest = 0;
            double fastest = 0;
            double paused = 0;
            double pause = 0;
            int pauses = 0;
            for (int tick = 1; tick <= 300 / Step; tick++)
            {
                pop.Advance(tick * Step, ArcRollerMode.Roam);
                farthest = Math.Max(farthest, Distance(pop.Body.Location with { Z = 0 }, default));
                fastest = Math.Max(fastest, Speed(pop.Body.Pose));
                if (pop.Body.Stopped)
                {
                    (pause, paused) = (pause + Step, paused + Step);
                    continue;
                }

                if (pause > 0)
                {
                    // The first wait is shorter, so that a group does not set off together.
                    // It rolls back a little before it stops for good.
                    Assert.InRange(pause, pauses == 0 ? 0 : s_pop.Roam.MinPauseSeconds - 1.5, s_pop.Roam.MaxPauseSeconds + 1);
                    pauses++;
                }

                pause = 0;
            }

            Report($"mapped {mapped}, seed {seed}: up to {farthest:0} cm away, {pauses} pauses, still for {paused:0} of 300 s");
            Assert.InRange(farthest, s_pop.Roam.MinDistance, s_pop.Roam.Radius);
            Assert.InRange(fastest, s_pop.Idle.Speed - 5, s_pop.Idle.Speed + 10);
            Assert.InRange(pauses, 12, 35);
        }
    }

    [Fact]
    public void Carried_away_from_its_home_it_rolls_back_there()
    {
        ArcRollerPilot pop = Placed(s_floor, null, 3);
        Vector3D far = new(6000, 0, 0);
        double time = Run(pop, 0, 10, ArcRollerMode.Chase, _ => far);
        Assert.InRange(Distance(pop.Body.Location, far with { Z = pop.Body.Location.Z }), 0, 100);
        Run(pop, time, 60, ArcRollerMode.Roam);
        Assert.InRange(Distance(pop.Body.Location with { Z = 0 }, default), 0, s_pop.Roam.Radius);
        Assert.Equal(0, pop.Home.X);
    }

    [Fact]
    public void Chasing_it_goes_around_a_wall_by_the_paths_it_is_given_and_reaches_a_target_that_moves()
    {
        // A wall across the straight way, open past its end at Y 1500.
        CollisionWorld world = NewGround(Block(1000, 50, 400, 0, 3000));
        FakePaths paths = new((from, to) => (from.X < 1000) == (to.X < 1000) ? [to] : [new Vector3D(from.X < 1000 ? 900 : 1150, 1600, 0), new Vector3D(from.X < 1000 ? 1150 : 900, 1600, 0), to]);
        ArcRollerPilot pop = Placed(world, paths, 5);
        double? reached = null;
        double time = 0;
        while (reached is null && time < 20)
        {
            Vector3D target = new(2000, -500 + (150 * time), 90);
            pop.Advance(time += Step, ArcRollerMode.Chase, target);
            reached = Distance(pop.Body.Location with { Z = 0 }, target with { Z = 0 }) < 100 ? time : null;
        }

        Report($"reached after {reached:0.0} s with {paths.Searches} searches");
        Assert.NotNull(reached);
        Assert.InRange(reached.Value, 3, 9);
        Assert.InRange(paths.Searches, 1, (int)(reached.Value / (s_pop.ReplanSeconds * 0.75)) + 1);
    }

    [Fact]
    public void In_the_open_it_chases_straight_without_asking_for_a_path()
    {
        FakePaths paths = new();
        ArcRollerPilot pop = Placed(s_floor, paths, 5);
        double time = Run(pop, 0, 4, ArcRollerMode.Chase, _ => new Vector3D(1200, 300, 90));
        Assert.Equal(0, paths.Searches);
        Assert.InRange(Distance(pop.Body.Location, new Vector3D(1200, 300, pop.Body.Location.Z)), 0, 100);
        Assert.InRange(Math.Abs(pop.Body.Location.Y - (pop.Body.Location.X / 4)), 0, 60);
        Assert.False(pop.Blocked);

        // It holds there and goes on as the target does.
        Run(pop, time, 3, ArcRollerMode.Chase, now => new Vector3D(1200 + (400 * (now - time)), 300, 90));
        Assert.True(pop.Body.Location.X > 2000);
    }

    [Fact]
    public void It_catches_up_with_a_target_that_runs_away_and_stops_beside_one_that_stands()
    {
        ArcRollerPilot pop = Placed(s_floor, null, 8);
        double time = Run(pop, 0, 6, ArcRollerMode.Chase, now => new Vector3D(1000 + (600 * now), 0, 90));
        Assert.InRange(1000 + (600 * time) - pop.Body.Location.X, 0, 150);

        // Told to stop close to it, it does so within a moment.
        ArcRollerPilot other = Placed(s_floor, null, 8);
        Vector3D target = new(1500, 0, 90);
        time = 0;
        while (target.X - other.Body.Location.X > 200)
        {
            other.Advance(time += Step, ArcRollerMode.Chase, target);
            Assert.True(time < 5);
        }

        Run(other, time, 2, ArcRollerMode.Stop, _ => target);
        Assert.True(other.Body.Stopped);
        Assert.InRange(target.X - other.Body.Location.X, -60, 200);
    }

    [Fact]
    public void Without_any_paths_it_looks_for_a_way_around_what_is_in_the_way()
    {
        CollisionWorld world = NewGround(Block(800, 200, 300, 0, 600));
        for (int seed = 0; seed < 5; seed++)
        {
            ArcRollerPilot pop = Placed(world, null, seed);
            Vector3D target = new(1800, 0, 90);
            Run(pop, 0, 8, ArcRollerMode.Chase, _ => target);
            Assert.InRange(Distance(pop.Body.Location, target with { Z = pop.Body.Location.Z }), 0, 100);
        }
    }

    [Fact]
    public void Without_a_path_it_goes_straight_when_the_way_is_clear_and_else_holds_and_tries_again()
    {
        FakePaths none = new((_, _) => []);
        ArcRollerPilot clear = Placed(s_floor, none, 1);
        Run(clear, 0, 6, ArcRollerMode.Chase, _ => new Vector3D(3000, 0, 90));
        Assert.True(clear.Body.Location.X > 2900);

        FakePaths blocked = new((_, _) => []);
        ArcRollerPilot held = Placed(NewWorld(wallX: 600), blocked, 1);
        Run(held, 0, 10, ArcRollerMode.Chase, _ => new Vector3D(3000, 0, 90));
        Assert.True(held.Blocked);
        Assert.True(held.Body.Stopped);
        Assert.InRange(blocked.Searches, 5, 30);
    }

    [Fact]
    public void Stuck_on_its_way_it_frees_itself_and_looks_again_then_gives_the_place_up()
    {
        // The path leads through a wall it cannot pass.
        CollisionWorld world = NewWorld(wallX: 600);
        FakePaths paths = new((_, to) => [to]);
        ArcRollerPilot pop = Placed(world, paths, 2);
        double? gaveUp = null;
        double back = 0;
        double nearest = double.MaxValue;
        for (double time = Step; time < 20 && gaveUp is null; time += Step)
        {
            pop.Advance(time, ArcRollerMode.Chase, new Vector3D(5000, 0, 90));
            nearest = Math.Min(nearest, 600 - pop.Body.Location.X);
            back = Math.Max(back, 600 - pop.Body.Location.X - nearest);
            gaveUp = pop.Blocked ? time : null;
        }

        Report($"gave up after {gaveUp:0.0} s, {paths.Searches} searches, backed off {back:0} cm");
        Assert.NotNull(gaveUp);
        Assert.InRange(gaveUp.Value, 2 * s_pop.StuckSeconds, 12);
        Assert.InRange(paths.Searches, 2, 4);
    }

    [Fact]
    public void Roaming_in_a_pen_it_gives_places_up_and_never_leaves()
    {
        CollisionWorld pen = NewGround(Block(300, 50, 200), Block(-350, 50, 200), (new Vector3(5000, 25, 100), new Vector3D(0, 325, 100), 0), (new Vector3(5000, 25, 100), new Vector3D(0, -325, 100), 0));
        ArcRollerPilot pop = Placed(pen, null, 4);
        Run(pop, 0, 200, ArcRollerMode.Roam, null, () =>
        {
            Assert.InRange(pop.Body.Location.X, -300, 300);
            Assert.InRange(pop.Body.Location.Y, -300, 300);
        });
    }

    [Fact]
    public void Roaming_it_keeps_off_deep_ledges()
    {
        // A roof 20 m across, 6 m up.
        CollisionWorld roof = NewGround(Block(-1000, 2000, 600, 0, 2000));
        for (int seed = 0; seed < 4; seed++)
        {
            ArcRollerPilot pop = new(s_pop, new Vector3D(0, 0, 640), 0, roof, null, seed, 0);
            Run(pop, 0, 200, ArcRollerMode.Roam, null, () => Assert.True(pop.Body.Location.Z > 600));
        }
    }

    [Fact]
    public void Searching_it_goes_to_the_last_known_place_looks_around_there_and_moves_on()
    {
        ArcRollerPilot pop = Placed(s_floor, null, 6);
        Vector3D known = new(1500, 0, 90);
        double time = 0;
        while (time < 10 && !(time > 1 && pop.Body.Stopped))
        {
            pop.Advance(time += Step, ArcRollerMode.Search, known);
        }

        Vector3D looking = pop.Body.Location;
        Assert.InRange(Distance(looking, known with { Z = looking.Z }), 0, 100);
        double turned = 0;
        double yaw = pop.Body.Heading;
        // It looks around from when it began to brake.
        double until = time + s_pop.Search.LookSeconds - 0.6;
        while (time < until)
        {
            pop.Advance(time += Step, ArcRollerMode.Search, known);
            turned += Math.Abs(Math.IEEERemainder(pop.Body.Heading - yaw, 2 * Math.PI));
            yaw = pop.Body.Heading;
        }

        // It turns in tight curves, so it does not stay quite where it is.
        Assert.True(turned > Math.PI / 2);
        Assert.InRange(Distance(looking, pop.Body.Location), 1, 250);
        double farthest = 0;
        Run(pop, time, 60, ArcRollerMode.Search, _ => known, () => farthest = Math.Max(farthest, Distance(pop.Body.Location, known with { Z = looking.Z })));
        Assert.InRange(farthest, s_pop.Roam.MinDistance / 2, s_pop.Search.Radius + 5);
    }

    [Fact]
    public void Stopping_it_brakes_hard_and_turns_to_its_target()
    {
        ArcRollerPilot pop = Placed(s_floor, null, 7);
        double time = Run(pop, 0, 2, ArcRollerMode.Chase, _ => new Vector3D(9000, 0, 90));
        Vector3D at = pop.Body.Location;
        Assert.True(Speed(pop.Body.Pose) > 1000);
        Vector3D target = new(at.X + 6000, 3000, at.Z);
        Run(pop, time, 3.5, ArcRollerMode.Stop, _ => target);
        Vector3D stopped = pop.Body.Location;
        Assert.True(pop.Body.Stopped);
        Assert.InRange(stopped.X - at.X, 0, 1080);
        double bearing = Math.Atan2(target.Y - stopped.Y, target.X - stopped.X);
        Assert.InRange(pop.Body.Heading, bearing - 0.05, bearing + 0.05);
    }

    [Fact]
    public void The_same_seed_does_the_same_and_another_does_not()
    {
        CollisionWorld world = NewGround(Block(800, 200, 300, 0, 600));
        Vector3D end = End(11);
        Assert.Equal(end, End(11));
        Assert.NotEqual(end, End(12));
        return;

        Vector3D End(int seed)
        {
            ArcRollerPilot pop = Placed(world, null, seed);
            double time = Run(pop, 0, 40, ArcRollerMode.Roam);
            Run(pop, time, 5, ArcRollerMode.Search, _ => new Vector3D(1200, 0, 0));
            return pop.Body.Location;
        }
    }

    [RealDataFact]
    public void On_the_dam_they_roam_around_their_spawners_and_stay_cheap()
    {
        MapData dam = RealGameData.Dam;
        CollisionWorld world = new(RealMaps.Trees(dam.WorldName));
        RoamAround(world, [.. ShippedContent.Value.ArcSpawners(RealGameData.Data)[dam.WorldName].Where(spawner => spawner.EnemyTypes.Contains(PopType))]);
    }

    private static void RoamAround(CollisionWorld world, ArcSpawner[] spawners)
    {
        Assert.NotEmpty(spawners);
        (double busiest, double seconds, long queries, int steps, int moving, int airborne) = (0, 0, 0, 0, 0, 0);
        for (int i = 0; i < spawners.Length; i++)
        {
            Vector3D start = spawners[i].Location;
            ArcRollerPilot pop = new(s_pop, start with { Z = start.Z + 50 }, 0, world, null, i, 0);
            Run(pop, 0, 2, ArcRollerMode.Dormant);
            Vector3D settled = pop.Body.Location;
            (double farthest, double lowest, double rolled, long before) = (0, double.MaxValue, 0, pop.Body.MapQueries);
            Vector3D last = settled;
            Stopwatch watch = Stopwatch.StartNew();
            for (int tick = 1; tick <= 120 / Step; tick++)
            {
                pop.Advance(2 + (tick * Step), ArcRollerMode.Roam);
                Vector3D at = pop.Body.Location;
                (farthest, lowest, rolled) = (Math.Max(farthest, Distance(at with { Z = 0 }, settled with { Z = 0 })), Math.Min(lowest, at.Z - settled.Z), rolled + Distance(at, last));
                last = at;
                steps++;
                moving += pop.Body.Stopped ? 0 : 1;
                airborne += pop.Body.OnGround ? 0 : 1;
            }

            double spent = watch.Elapsed.TotalSeconds;
            (seconds, queries, busiest) = (seconds + spent, queries + pop.Body.MapQueries - before, Math.Max(busiest, spent / (120 / Step)));
            Report($"{spawners[i].Label}: dropped {start.Z + 50 - settled.Z:0}, up to {farthest:0} cm away, lowest {lowest:0}, rolled {rolled / 100:0} m, {(pop.Body.MapQueries - before) / 3600.0:0.0} queries a step");
            Assert.False(pop.Body.Lost);
        }

        Report($"{spawners.Length} of them: moving {100.0 * moving / steps:0} %, in the air {100.0 * airborne / steps:0.0} %, {(double)queries / steps:0.0} queries and {seconds / steps * 1e6:0} us a step (busiest {busiest * 1e6:0})");
        Assert.InRange(seconds / steps, 0, 0.0005);
    }

    [Fact]
    public void Synthetic_roller_pilot_settles_on_flat_floor_and_stays_finite_while_dormant()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        int slab = builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new System.Numerics.Vector3(3000, 3000, 20))]));
        builder.AddPlacement(slab, cell, SyntheticMaps.At(0, 0, -20), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        CollisionWorld world = new(builder.Build());

        ArcRollerPilot pop = Placed(world, new FakePaths(), 1);
        Run(pop, 0, 2, ArcRollerMode.Dormant);

        Assert.False(pop.Body.Lost);
        Assert.True(double.IsFinite(pop.Body.Location.X));
        Assert.True(double.IsFinite(pop.Body.Location.Y));
        Assert.True(double.IsFinite(pop.Body.Location.Z));
        Assert.InRange(pop.Body.Location.Z, 0, s_pop.BodyRadius + 5);
    }

    private static ArcRollerPilot Placed(CollisionWorld world, IGroundPaths? paths, int seed) => new(s_pop, new Vector3D(0, 0, s_pop.BodyRadius + 1), 0, world, paths, seed, 0);

    private static double Run(ArcRollerPilot pop, double from, double seconds, ArcRollerMode mode, Func<double, Vector3D>? target = null, Action? each = null)
    {
        int steps = (int)Math.Round(seconds / Step);
        for (int step = 1; step <= steps; step++)
        {
            double now = from + (step * Step);
            pop.Advance(now, mode, target?.Invoke(now));
            each?.Invoke();
        }

        return from + (steps * Step);
    }

    /// <summary>Ground paths by a rule; straight to the goal by default. All ground is near.</summary>
    private sealed class FakePaths(Func<Vector3D, Vector3D, IReadOnlyList<Vector3D>>? find = null) : IGroundPaths
    {
        public int Searches { get; private set; }

        public IReadOnlyList<Vector3D> Find(Vector3D from, Vector3D to)
        {
            Searches++;
            return find?.Invoke(from, to) ?? [to];
        }

        public Vector3D? Nearest(Vector3D point, double maxDistance) => point with { Z = 0 };

        public Vector3D? Start(Vector3D near, IReadOnlyList<Vector3D> places, double maxDistance) => near with { Z = 0 };

        public GroundSpot? Spot(Vector3D point, double maxDistance, int? piece) => Nearest(point, maxDistance) is { } place ? new GroundSpot(place, 0) : null;
    }
}
