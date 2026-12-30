using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Raid.World.Sight;
using Ares.Structs.Core;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Engaged flight around buildings, trees and cover: vantage points, searching and obstacle safety.</summary>
public sealed class ArcEngagedSeekTests
{
    private const double Tick = 0.1;
    private const ulong Player = 0x8318E15B;
    private const double Standing = 150;
    private const double Crouched = 80;

    // The building: 12 m square, walls 4 m tall and 30 cm thick under a roof, a door 2 m wide and 2.5 m tall in its south
    // wall, a window 1.5 m wide from 1 m to 2 m up in its east wall.
    private const double Half = 600;
    private const double Wall = 30;
    private const double Eaves = 400;
    private const double RoofTop = 430;

    private static ArcMovementProfile Wasp => ShippedContent.Value.ArcProfiles[Arcs.Wasp].Flight!;

    [Theory]
    [InlineData(-2500, -2500, 1)]
    [InlineData(3000, 300, 2)]
    public void Not_seeing_a_target_inside_a_building_it_looks_in_through_an_opening_and_never_hovers_over_the_roof(double x, double y, int seed)
    {
        CollisionWorld world = Building();
        Vector3D target = new(0, 200, 0);
        Vector3D start = new(x, y, 800);
        ArcEngagedFlight flight = Engage(start, world, seed);
        ArcPerception lost = new(ArcAiState.Combat, Player, null, false, target, 0, null, false);
        (double over, double? saw) = (0, null);
        for (double time = Tick; time <= 40 + 1e-9; time += Tick)
        {
            flight.Advance(time, lost);
            Vector3D at = flight.Body.Pose.Location;
            Assert.Empty(flight.Body.Impacts);
            bool above = Math.Abs(at.X) < Half + Wasp.BodyRadius && Math.Abs(at.Y) < Half + Wasp.BodyRadius;
            Assert.False(above && at.Z < RoofTop + Wasp.BodyRadius, $"inside the building at {at} ({time:0.0} s)");
            // It may cross the roof between two openings, but never stays over it.
            over = above ? over + Tick : 0;
            Assert.True(over < 2.5, $"over the roof at {at} ({time:0.0} s)");
            saw ??= !above && at.Z <= RoofTop && Sees(world, at, target with { Z = Standing }) ? time : null;
        }

        Assert.NotNull(saw);
        Assert.InRange(saw.Value, 0, 20);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Losing_sight_of_its_target_round_a_corner_inside_a_building_it_pursues_at_once_and_finds_an_opening_that_sees_it(int seed)
    {
        // The player runs from the south through the door, west along the south wall past the end of a partition, then
        // north into the room behind it, out of sight of the door; only the west window sees in there.
        CollisionWorld world = PartitionedBuilding();
        Vector3D[] path = [new(0, -2000, 0), new(0, -450, 0), new(-400, -450, 0), new(-400, 300, 0)];
        const double Run = 400;
        Vector3D start = new(-500, -3200, 500);
        ArcEngagedFlight flight = Engage(start, world, seed);
        (Vector3D? seenAt, Vector3D seenVelocity, double seenTime) = (null, default, 0);
        (double? lost, double? found, double parked, double mostParked, int goals) = (null, null, 0, 0, 0);
        Vector3D? lastGoal = null;
        for (double time = Tick; time <= 45 + 1e-9; time += Tick)
        {
            (Vector3D feet, Vector3D velocity) = Along(path, Run, time);
            Vector3D at = flight.Body.Pose.Location;
            bool visible = Distance(at, feet) <= 4500 && Sees(world, at, feet with { Z = Standing });
            if (visible)
            {
                (seenAt, seenVelocity, seenTime) = (feet, velocity, time);
                found ??= lost is not null ? time : null;
            }
            else if (seenAt is not null && found is null)
            {
                lost ??= time;
            }

            ArcPerception perception = new(ArcAiState.Combat, Player, visible ? feet : null, visible, seenAt, seenTime, null, false)
            {
                LastSeenVelocity = seenAt is null ? null : seenVelocity,
            };
            flight.Advance(time, perception);
            Assert.Empty(flight.Body.Impacts);
            Assert.Equal(ArcEngagedMode.Combat, flight.Mode);
            if (lost is null || found is not null)
            {
                continue;
            }

            // While it does not see its target it keeps moving from point to point.
            parked = Horizontal(flight.Body.Pose.Velocity) < 50 && Math.Abs(flight.Body.Pose.Velocity.Z) < 50 ? parked + Tick : 0;
            mostParked = Math.Max(mostParked, parked);
            if (flight.Goal is { } goal && (lastGoal is not { } before || Distance(goal, before) > 100))
            {
                (lastGoal, goals) = (goal, goals + 1);
            }
        }

        Assert.NotNull(lost);
        Assert.NotNull(found);
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"lost at {lost:0.0} s, found at {found:0.0} s, {goals} goals, parked at most {mostParked:0.0} s"));
        Assert.InRange(found.Value - lost.Value, 0, 30);
        Assert.InRange(mostParked, 0, 3);
    }

    [Fact]
    public void Chasing_through_trees_it_never_touches_a_trunk_or_a_canopy()
    {
        CollisionWorld world = Forest();
        Vector3D start = new(-2000, 0, 500);
        ArcEngagedFlight flight = Engage(start, world, 3);
        int touches = 0;
        for (double time = Tick; time <= 30 + 1e-9; time += Tick)
        {
            // The player walks east through the trees at 3 m/s.
            Vector3D target = new(Math.Min(4000, -500 + (300 * time)), 100 * Math.Sin(time * 0.5), 0);
            flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, target, true, target, time, null, false));
            touches += flight.Body.Impacts.Count + (flight.Body.Touching ? 1 : 0);
        }

        Assert.Equal(0, touches);
        Assert.InRange(Distance(flight.Body.Pose.Location, new Vector3D(4000, 0, 0)), 0, 3000);
    }

    [Fact]
    public void Told_where_a_player_is_it_searches_there_and_looks_behind_the_wall_that_hides_them()
    {
        // A wall 10 m long and 3 m tall, 3 m north of where the group saw the player.
        CollisionWorld world = World([(new Vector3D(-500, 300, 0), new Vector3D(500, 330, 300))]);
        Vector3D seen = new(0, 0, 0);
        Vector3D behind = new(0, 800, Crouched);
        Vector3D start = new(0, -3000, 600);
        ArcEngagedFlight flight = Engage(start, world, 4);
        // A group alert: alert, a target and where it was seen, but nothing it heard itself.
        ArcPerception told = new(ArcAiState.Alert, Player, null, false, seen, 0, null, false);
        HashSet<Vector3D> goals = [];
        double? lookedBehind = null;
        for (double time = Tick; time <= 45 + 1e-9; time += Tick)
        {
            flight.Advance(time, told);
            Assert.Empty(flight.Body.Impacts);
            if (time > Wasp.Engagement.NoticeSeconds + 0.5)
            {
                Assert.Equal(ArcEngagedMode.Search, flight.Mode);
                if (flight.Goal is { } goal)
                {
                    goals.Add(goal);
                }
            }

            ArcPose pose = flight.Body.Pose;
            if (lookedBehind is null && Sees(world, pose.Location, behind) && YawError(pose, behind) < 60)
            {
                lookedBehind = time;
            }
        }

        Assert.NotNull(lookedBehind);
        Assert.InRange(goals.Count, 3, int.MaxValue);
        Assert.InRange(Distance(flight.Body.Pose.Location, seen), 0, Wasp.Engagement.SearchRadius + 2500);
    }

    [Fact]
    public void Without_any_way_to_its_target_it_waits_clear_of_the_walls_between()
    {
        // A closed room 20 m wide and 8 m tall, and the player outside.
        const double Room = 1000;
        const double Ceiling = 800;
        CollisionWorld world = World(
        [
            (new Vector3D(-Room, -Room - Wall, 0), new Vector3D(Room, -Room, Ceiling)),
            (new Vector3D(-Room, Room, 0), new Vector3D(Room, Room + Wall, Ceiling)),
            (new Vector3D(-Room - Wall, -Room, 0), new Vector3D(-Room, Room, Ceiling)),
            (new Vector3D(Room, -Room, 0), new Vector3D(Room + Wall, Room, Ceiling)),
            (new Vector3D(-Room - Wall, -Room - Wall, Ceiling), new Vector3D(Room + Wall, Room + Wall, Ceiling + Wall)),
        ]);
        ArcEngagedFlight flight = Engage(new Vector3D(0, 0, 400), world, 8);
        ArcPerception lost = new(ArcAiState.Combat, Player, null, false, new Vector3D(3500, 0, 0), 0, null, false);
        for (double time = Tick; time <= 30 + 1e-9; time += Tick)
        {
            flight.Advance(time, lost);
            Assert.Empty(flight.Body.Impacts);
            Assert.False(flight.Body.Touching);
            Assert.Null(flight.BackingOut);
        }

        Vector3D at = flight.Body.Pose.Location;
        Assert.InRange(Math.Max(Math.Abs(at.X), Math.Abs(at.Y)), 0, Room - Wasp.BodyRadius);
    }

    [Fact]
    public void Searching_it_first_looks_where_the_noise_came_from()
    {
        CollisionWorld world = World([]);
        Vector3D lost = new(0, 0, 0);
        Vector3D noise = new(2000, 1500, 0);
        Vector3D start = new(-1500, 0, 600);
        ArcEngagedFlight flight = Engage(start, world, 5);
        double time = Tick;
        for (; time <= 2 + 1e-9; time += Tick)
        {
            flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, lost, true, lost, time, null, false));
        }

        double best = double.PositiveInfinity;
        for (double end = time + 5; time <= end; time += Tick)
        {
            flight.Advance(time, new ArcPerception(ArcAiState.Alert, Player, null, false, lost, 2, noise, false));
            Assert.Equal(ArcEngagedMode.Search, flight.Mode);
            best = Math.Min(best, YawError(flight.Body.Pose, noise));
        }

        Assert.InRange(best, 0, 10);
    }

    [Fact]
    public void Investigating_a_noise_it_flies_fast_to_a_point_that_sees_it_looks_around_then_searches()
    {
        Vector3D start = new(0, 0, 600);
        Vector3D noise = new(4000, 0, 0);
        ArcEngagedFlight flight = Engage(start, World([]), 6);
        ArcPerception heard = new(ArcAiState.Alert, Player, null, false, noise, 0, noise, true);
        double? arrived = null;
        double searched = double.NaN;
        double fastest = 0;
        for (double time = Tick; time <= 30 + 1e-9; time += Tick)
        {
            flight.Advance(time, heard);
            fastest = Math.Max(fastest, Horizontal(flight.Body.Pose.Velocity));
            if (arrived is null && flight is { Mode: ArcEngagedMode.Investigate, Goal: { } vantage } && Distance(flight.Body.Pose.Location, vantage) < 150)
            {
                arrived = time;
                Assert.InRange(Horizontal(Minus(vantage, noise)), Wasp.Engagement.VantageRadii[0] - 1, Wasp.Engagement.VantageRadii[^1] + 1);
            }

            if (double.IsNaN(searched) && flight.Mode == ArcEngagedMode.Search)
            {
                searched = time;
            }
        }

        Assert.NotNull(arrived);
        Assert.InRange(arrived.Value, Wasp.Engagement.NoticeSeconds, 9);
        Assert.InRange(fastest, Wasp.Engagement.TransitSpeed * 0.7, Wasp.Engagement.TransitSpeed * 1.15);
        Assert.InRange(searched - arrived.Value, Wasp.Engagement.LookAroundSeconds - 1, Wasp.Engagement.LookAroundSeconds + 3);
    }

    [RealDataFact]
    public void On_the_dam_wasps_chasing_and_searching_around_their_routes_keep_clear_of_everything_and_stay_cheap()
    {
        // Eight wasps fight a player who walks a 20 m circle on the ground around a point 15 m off their route, then lose
        // them and search: through the Dam's whole collision, trees and shrubs included, with its air navigation and bushes.
        MapData dam = RealGameData.Dam;
        CollisionWorld world = new(RealMaps.Trees(dam.WorldName))
        {
            Air = new AirNavigation(dam.AirNavigation),
            Blockers = new VisibilityBlockerIndex(dam.VisibilityBlockers, ShippedContent.Value.VisibilityBlockers(RealGameData.Data)),
        };
        SightLines lines = new(world, world.Blockers);
        ArcSpawner[] wasps = [.. ShippedContent.Value.ArcSpawners(RealGameData.Data)[dam.WorldName].Where(spawner => spawner.EnemyTypes.Contains(Arcs.Wasp.EnemyType))];
        // Built once per raid on first use.
        Assert.NotNull(world.WithoutFoliage);
        (int impacts, double hardest, double seconds) = (0, 0, 0);
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (ArcSpawner spawner in wasps.Take(8))
        {
            SplinePathPlacement route = dam.SplinePaths.First(path => path.Name == spawner.Routes[0]);
            ArcHomePoints homes = ArcRoutes.HomePoints(spawner, route, 6300);
            Vector3D home = homes.Points[homes.Nearest(spawner.Location)];
            ArcHitFlight body = new(Wasp, new ArcPose(home, default, 0, 0, true), home, world, 0, 9);
            ArcEngagedFlight flight = new(Wasp, body, home, world, 9, new ArcEngagedSight(lines, Standing, 200, Crouched));
            Vector3D player = home;
            for (double time = Tick; time <= 40 + 1e-9; time += Tick)
            {
                if (time <= 20)
                {
                    (double x, double y) = (home.X + 1500 + (1000 * Math.Cos(time * 0.3)), home.Y + (1000 * Math.Sin(time * 0.3)));
                    player = new Vector3D(x, y, world.GroundHeight(x, y, home.Z + 2000, 6000, CollisionChannelMask.Of(GameCollisionChannels.Minion)) ?? home.Z - 300);
                }

                ArcPerception perception = time <= 20
                    ? new ArcPerception(ArcAiState.Combat, Player, player, true, player, time, null, false)
                    : new ArcPerception(ArcAiState.Alert, Player, null, false, player, 20, null, false);
                flight.Advance(time, perception);
                impacts += flight.Body.Impacts.Count;
                hardest = Math.Max(hardest, flight.Body.Impacts.Select(impact => impact.Speed).DefaultIfEmpty(0).Max());
                seconds += Tick;
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant($"{impacts} impacts, hardest {hardest:0} cm/s, {watch.Elapsed.TotalMilliseconds / (seconds * 30):0.000} ms per wasp step"));
        Assert.InRange(impacts, 0, 3);
        Assert.InRange(hardest, 0, 150);
        // 8 wasps x 40 s: well under the time they flew.
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 20);
    }

    [Fact]
    public void Synthetic_wasp_chasing_and_losing_a_player_in_open_air_stays_clear_of_impacts()
    {
        Vector3D start = new(0, 0, 600);
        ArcEngagedFlight flight = Engage(start, World([]), 9);
        Vector3D player = new(1500, 0, 0);
        int impacts = 0;

        for (double time = Tick; time <= 10 + 1e-9; time += Tick)
        {
            if (time <= 5)
            {
                player = new Vector3D(1500 + (800 * Math.Cos(time * 0.6)), 800 * Math.Sin(time * 0.6), 0);
            }

            ArcPerception perception = time <= 5
                ? new ArcPerception(ArcAiState.Combat, Player, player, true, player, time, null, false)
                : new ArcPerception(ArcAiState.Alert, Player, null, false, player, 5, null, false);
            flight.Advance(time, perception);
            impacts += flight.Body.Impacts.Count;
        }

        Assert.Equal(0, impacts);
        Assert.True(double.IsFinite(flight.Body.Pose.Location.X));
        Assert.True(double.IsFinite(flight.Body.Pose.Location.Y));
        Assert.True(double.IsFinite(flight.Body.Pose.Location.Z));
    }

    // The building on flat ground.
    private static CollisionWorld Building()
    {
        (double door, double doorTop) = (100, 250);
        (double window, double sill, double lintel) = (75, 100, 200);
        return World(
        [
            // South wall around its door, west, north and east walls around the window, roof.
            (new Vector3D(-Half, -Half, 0), new Vector3D(-door, -Half + Wall, Eaves)),
            (new Vector3D(door, -Half, 0), new Vector3D(Half, -Half + Wall, Eaves)),
            (new Vector3D(-door, -Half, doorTop), new Vector3D(door, -Half + Wall, Eaves)),
            (new Vector3D(-Half, -Half, 0), new Vector3D(-Half + Wall, Half, Eaves)),
            (new Vector3D(-Half, Half - Wall, 0), new Vector3D(Half, Half, Eaves)),
            (new Vector3D(Half - Wall, -Half, 0), new Vector3D(Half, -window, Eaves)),
            (new Vector3D(Half - Wall, window, 0), new Vector3D(Half, Half, Eaves)),
            (new Vector3D(Half - Wall, -window, 0), new Vector3D(Half, window, sill)),
            (new Vector3D(Half - Wall, -window, lintel), new Vector3D(Half, window, Eaves)),
            (new Vector3D(-Half, -Half, Eaves), new Vector3D(Half, Half, RoofTop)),
        ]);
    }

    // The building with its door, but no east window: a west window 3 m wide from 1 m to 2 m up instead, and inside a
    // partition from the north wall to 3 m short of the south wall, 1.5 m west of the door, closing off a west room.
    private static CollisionWorld PartitionedBuilding()
    {
        (double door, double doorTop) = (100, 250);
        (double window, double windowY, double sill, double lintel) = (150, 300, 100, 200);
        const double Partition = -150;
        return World(
        [
            (new Vector3D(-Half, -Half, 0), new Vector3D(-door, -Half + Wall, Eaves)),
            (new Vector3D(door, -Half, 0), new Vector3D(Half, -Half + Wall, Eaves)),
            (new Vector3D(-door, -Half, doorTop), new Vector3D(door, -Half + Wall, Eaves)),
            (new Vector3D(-Half, -Half, 0), new Vector3D(-Half + Wall, windowY - window, Eaves)),
            (new Vector3D(-Half, windowY + window, 0), new Vector3D(-Half + Wall, Half, Eaves)),
            (new Vector3D(-Half, windowY - window, 0), new Vector3D(-Half + Wall, windowY + window, sill)),
            (new Vector3D(-Half, windowY - window, lintel), new Vector3D(-Half + Wall, windowY + window, Eaves)),
            (new Vector3D(-Half, Half - Wall, 0), new Vector3D(Half, Half, Eaves)),
            (new Vector3D(Half - Wall, -Half, 0), new Vector3D(Half, Half, Eaves)),
            (new Vector3D(Partition - (Wall / 2), -300, 0), new Vector3D(Partition + (Wall / 2), Half, Eaves)),
            (new Vector3D(-Half, -Half, Eaves), new Vector3D(Half, Half, RoofTop)),
        ]);
    }

    // Where a walker along a path of points at a speed is after some seconds, and its velocity there (none once at its end).
    private static (Vector3D Feet, Vector3D Velocity) Along(Vector3D[] path, double speed, double seconds)
    {
        double distance = speed * seconds;
        for (int index = 1; index < path.Length; index++)
        {
            Vector3D leg = Minus(path[index], path[index - 1]);
            double length = Distance(path[index], path[index - 1]);
            if (distance <= length)
            {
                double share = distance / length;
                Vector3D direction = new(leg.X / length, leg.Y / length, leg.Z / length);
                return (new Vector3D(path[index - 1].X + (leg.X * share), path[index - 1].Y + (leg.Y * share), path[index - 1].Z + (leg.Z * share)),
                    new Vector3D(direction.X * speed, direction.Y * speed, 0));
            }

            distance -= length;
        }

        return (path[^1], default);
    }

    // Six rows of six trees 5 m apart: trunks 50 cm thick and 6 m tall under canopies 4 m across. Foliage: neither the air
    // navigation nor the AI visibility channel knows them.
    private static CollisionWorld Forest()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        Ground(builder, cell);
        for (int row = 0; row < 6; row++)
        {
            for (int column = 0; column < 6; column++)
            {
                int body = builder.AddBody(SyntheticMaps.Body($"/Game/Environment/Trees/Tree_{row}_{column}.Tree",
                    boxes: [new CollisionBox(new System.Numerics.Vector3(0, 0, 300), System.Numerics.Quaternion.Identity, new System.Numerics.Vector3(25, 25, 300))],
                    spheres: [new CollisionSphere(new System.Numerics.Vector3(0, 0, 650), 200)]));
                builder.AddPlacement(body, cell, SyntheticMaps.At(column * 500, (row * 500) - 1250, 0), CollisionChannelMask.Of(GameCollisionChannels.Minion),
                    PhysicalSurfaceType.TreeLog);
            }
        }

        return WithAir(builder, []);
    }

    // Flat ground with walls (solid to movement and sight) that the air navigation knows too.
    private static CollisionWorld World(IReadOnlyList<(Vector3D Minimum, Vector3D Maximum)> walls)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        Ground(builder, cell);
        for (int index = 0; index < walls.Count; index++)
        {
            (Vector3D minimum, Vector3D maximum) = walls[index];
            Solid(builder, cell, $"/Game/Environment/Building/Wall_{index}.Wall", minimum, maximum);
        }

        return WithAir(builder, walls);
    }

    private static void Ground(MapCollisionBuilder builder, int cell) =>
        Solid(builder, cell, "/Game/Environment/Ground.Ground", new Vector3D(-6000, -6000, -200), new Vector3D(6000, 6000, 0));

    private static void Solid(MapCollisionBuilder builder, int cell, string name, Vector3D minimum, Vector3D maximum)
    {
        System.Numerics.Vector3 half = new((float)((maximum.X - minimum.X) / 2), (float)((maximum.Y - minimum.Y) / 2), (float)((maximum.Z - minimum.Z) / 2));
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body(name, boxes: [SyntheticMaps.Box(half)])), cell,
            SyntheticMaps.At((minimum.X + maximum.X) / 2, (minimum.Y + maximum.Y) / 2, (minimum.Z + maximum.Z) / 2),
            CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiVisibility), PhysicalSurfaceType.Concrete);
    }

    private static CollisionWorld WithAir(MapCollisionBuilder builder, IEnumerable<(Vector3D Minimum, Vector3D Maximum)> blocked)
    {
        AirNavigationOctree octree = SyntheticOctree.Build(100, 7, new Vector3D(-6400, -6400, -3000),
            [(new Vector3D(-6400, -6400, -3000), new Vector3D(6400, 6400, 0)), .. blocked]);
        return new CollisionWorld(builder.Build()) { Air = new AirNavigation(new MapAirNavigation(GameBuild.GameDataBuildId, "Test_P", [octree])) };
    }

    private static ArcEngagedFlight Engage(Vector3D start, CollisionWorld world, int seed)
    {
        ArcHitFlight body = new(Wasp, new ArcPose(start, default, 0, 0, true), start, world, 0, seed);
        return new ArcEngagedFlight(Wasp, body, start, world, seed, new ArcEngagedSight(new SightLines(world, null), Standing, 0, Crouched));
    }

    private static bool Sees(CollisionWorld world, Vector3D from, Vector3D to)
    {
        Vector3D way = Minus(to, from);
        double length = Distance(from, to);
        return world.Raycast(from, new System.Numerics.Vector3((float)(way.X / length), (float)(way.Y / length), (float)(way.Z / length)), length - 5,
            GameCollisionChannels.AiVisibility, CollisionComplexity.Simple) is null;
    }

    // How far its heading is from the way to a point, in degrees.
    private static double YawError(ArcPose pose, Vector3D point)
    {
        double wanted = Math.Atan2(point.Y - pose.Location.Y, point.X - pose.Location.X);
        return Math.Abs(Math.IEEERemainder(pose.Yaw - wanted, 2 * Math.PI)) * 180 / Math.PI;
    }

    private static Vector3D Minus(Vector3D a, Vector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static double Horizontal(Vector3D value) => Math.Sqrt((value.X * value.X) + (value.Y * value.Y));

    private static double Distance(Vector3D a, Vector3D b)
    {
        Vector3D way = Minus(a, b);
        return Math.Sqrt((way.X * way.X) + (way.Y * way.Y) + (way.Z * way.Z));
    }
}
