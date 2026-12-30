using System.Diagnostics;
using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.Tests.World.Navigation;

public sealed class AirNavigationTests
{
    // A 64 m cube of 1 m voxels with a wall across it: 2 m thick, 40 m tall, from one side to the other.
    private static readonly AirNavigationOctree s_walled = SyntheticOctree.Build(100, 6, new Vector3D(0, 0, 0), [(new Vector3D(3000, 0, 0), new Vector3D(3200, 6400, 4000))]);

    [Fact]
    public void The_octree_tells_free_from_blocked_space_and_segments_that_cross_the_wall()
    {
        AirOctree octree = new(s_walled);
        Assert.True(octree.IsFree(new Vector3D(1000, 1000, 1000)));
        Assert.False(octree.IsFree(new Vector3D(3100, 1000, 1000)));
        Assert.False(octree.IsFree(new Vector3D(-50, 1000, 1000)));
        Assert.True(octree.IsFree(new Vector3D(3100, 1000, 4050)));

        Assert.True(octree.IsClear(new Vector3D(1000, 100, 1000), new Vector3D(2900, 6300, 3900)));
        Assert.False(octree.IsClear(new Vector3D(1000, 3200, 1000), new Vector3D(5000, 3200, 1000)));
        Assert.True(octree.IsClear(new Vector3D(1000, 3200, 4500), new Vector3D(5000, 3200, 4500)));
        Assert.False(octree.IsClear(new Vector3D(1000, 3200, 3000), new Vector3D(5000, 3200, 4500)));
    }

    [Fact]
    public void A_path_over_the_wall_stays_in_free_space_with_rounded_corners()
    {
        AirPathfinder finder = new(new AirOctree(s_walled), ArcPathingProfile.Default);
        Vector3D from = new(1000, 3200, 1000);
        Vector3D to = new(5000, 3200, 1000);
        AirPath path = finder.Find(from, to, 320)!;

        Assert.Equal(from, path.Points[0]);
        Assert.Equal(to, path.Points[^1]);
        Assert.All(path.Points.Zip(path.Points.Skip(1)), segment => Assert.True(finder.Octree.IsClear(segment.First, segment.Second)));
        Assert.Contains(path.Points, point => point.Z > 4000);
        Assert.InRange(path.Length, 4000, 3 * 4000 + 6000);
        // Corners are arcs: consecutive segments turn by little.
        Vector3D[] points = [.. path.Points];
        for (int index = 1; index < points.Length - 1; index++)
        {
            Assert.InRange(Turn(points[index - 1], points[index], points[index + 1]), 0, 50);
        }
    }

    [Fact]
    public void A_search_runs_a_budget_at_a_time_and_a_blocked_start_sets_off_through_the_nearest_free_air()
    {
        AirPathfinder finder = new(new AirOctree(s_walled), ArcPathingProfile.Default);
        AirPathSearch search = finder.Begin(new Vector3D(1000, 3200, 1000), new Vector3D(5000, 3200, 1000), 320);
        Assert.Equal(AirPathStatus.Searching, search.Continue(5));
        Assert.Equal(5, search.Work);
        int calls = 1;
        while (search.Continue(50) == AirPathStatus.Searching)
        {
            calls++;
        }

        Assert.Equal(AirPathStatus.Found, search.Status);
        Assert.True(calls > 2);

        Vector3D inside = new(3100, 3200, 1000);
        AirPath fromInside = finder.Find(inside, new Vector3D(5000, 3200, 1000), 320)!;
        Assert.Equal(inside, fromInside.Points[0]);
        Assert.True(finder.Octree.IsFree(fromInside.Points[1]));

        AirOctree solid = new(SyntheticOctree.Build(100, 3, default, [(new Vector3D(0, 0, 0), new Vector3D(800, 800, 800))]));
        Assert.Null(new AirPathfinder(solid, ArcPathingProfile.Default).Find(new Vector3D(100, 100, 100), new Vector3D(700, 700, 700), 320));
    }

    [Fact]
    public void A_path_keeps_the_body_clear_of_collision_the_octree_does_not_hold()
    {
        // A thin plane across the middle that the octree misses: a path must not cross it.
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Plane.SM_Plane", boxes: [SyntheticMaps.Box(new System.Numerics.Vector3(3200, 3200, 5))])),
            cell, SyntheticMaps.At(3200, 3200, 3200), CollisionChannelMask.Of(GameCollisionChannels.Minion), PhysicalSurfaceType.Concrete);
        CollisionWorld world = new(builder.Build());
        AirOctree open = new(SyntheticOctree.Build(100, 6, default, []));

        Assert.NotNull(new AirPathfinder(open, ArcPathingProfile.Default).Find(new Vector3D(3200, 3200, 1000), new Vector3D(3200, 3200, 5000), 320));
        Assert.Null(new AirPathfinder(open, ArcPathingProfile.Default, world, 60).Find(new Vector3D(3200, 3200, 1000), new Vector3D(3200, 3200, 5000), 320));
    }

    [Fact]
    public void A_map_picks_the_octree_for_an_agent_s_radius()
    {
        AirNavigation navigation = new(new MapAirNavigation(GameBuild.GameDataBuildId, "Test_P",
            [SyntheticOctree.Build(250, 3, default, [], "Large"), SyntheticOctree.Build(100, 3, default, [], "Medium")]));
        Assert.Equal(["Medium", "Large"], navigation.Octrees.Select(octree => octree.Name));
        Assert.Equal("Medium", navigation.For(60)!.Name);
        Assert.Equal("Large", navigation.For(150)!.Name);
        Assert.Equal("Large", navigation.For(400)!.Name);
        Assert.Null(new AirNavigation(new MapAirNavigation(GameBuild.GameDataBuildId, "Test_P", [])).For(60));
    }

    [Fact]
    public void A_direct_segment_above_the_wall_returns_clear_path_with_two_points()
    {
        AirPathfinder finder = new(new AirOctree(s_walled), ArcPathingProfile.Default);
        Vector3D from = new(1000, 3200, 5000);
        Vector3D to = new(5000, 3200, 5000);
        AirPath? path = finder.Find(from, to, 320);

        Assert.NotNull(path);
        Assert.Equal([from, to], path.Points);
        Assert.Equal(4000, path.Length, 1e-3);
    }

    [RealDataFact]
    public void On_the_dam_a_path_through_the_trees_is_found_quickly_and_open_air_high_up_is_free()
    {
        Common.GameData.MapData dam = RealGameData.Dam;
        AirOctree octree = new AirNavigation(dam.AirNavigation).For(60)!;
        ArcSpawner[] wasps = [.. ShippedContent.Value.ArcSpawners(RealGameData.Data)[dam.WorldName].Where(spawner => spawner.EnemyTypes.Contains(Structs.Game.Enemies.Arcs.Wasp.EnemyType))];
        Assert.All(wasps, spawner => Assert.True(octree.IsFree(spawner.Location with { Z = spawner.Location.Z + 15000 })));

        // Every 10 m along the routes, a path 30 m on wherever the straight way is blocked.
        AirPathfinder finder = new(octree, ArcPathingProfile.Default);
        const double SlowSearch = 250; // milliseconds
        int searched = 0;
        int found = 0;
        double slowest = 0;
        foreach (ArcSpawner spawner in wasps.Take(20))
        {
            Structs.Game.World.SplinePathPlacement route = dam.SplinePaths.First(path => path.Name == spawner.Routes[0]);
            ArcHomePoints homes = ArcRoutes.HomePoints(spawner, route, 6300);
            for (double along = 0; along + 3000 < homes.Length; along += 1000)
            {
                (Vector3D from, Vector3D to) = (homes.PointAt(along), homes.PointAt(along + 3000));
                if (!octree.IsFree(from) || !octree.IsFree(to) || octree.IsClear(from, to))
                {
                    continue;
                }

                AirPath? path = null;
                double fastest = double.MaxValue;
                // Other programs can hold up one try, so a search only counts as slow when every try is.
                for (int attempt = 0; attempt < 5 && fastest >= SlowSearch; attempt++)
                {
                    long started = Stopwatch.GetTimestamp();
                    path = finder.Find(from, to, 320);
                    fastest = Math.Min(fastest, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                }

                slowest = Math.Max(slowest, fastest);
                searched++;
                if (path is null)
                {
                    continue;
                }

                found++;
                Assert.All(path.Points, point => Assert.True(octree.IsFree(point)));
            }
        }

        Assert.True(searched > 10, $"only {searched} blocked stretches");
        Assert.True(found >= searched * 0.9, $"{found} of {searched} paths found");
        Assert.True(slowest < SlowSearch, $"slowest search {slowest:0} ms");
    }

    // The angle between two consecutive segments, in degrees.
    private static double Turn(Vector3D a, Vector3D b, Vector3D c)
    {
        (double x1, double y1, double z1) = (b.X - a.X, b.Y - a.Y, b.Z - a.Z);
        (double x2, double y2, double z2) = (c.X - b.X, c.Y - b.Y, c.Z - b.Z);
        double lengths = Math.Sqrt((x1 * x1) + (y1 * y1) + (z1 * z1)) * Math.Sqrt((x2 * x2) + (y2 * y2) + (z2 * z2));
        return lengths <= 0 ? 0 : Math.Acos(Math.Clamp(((x1 * x2) + (y1 * y2) + (z1 * z2)) / lengths, -1, 1)) * 180 / Math.PI;
    }
}
