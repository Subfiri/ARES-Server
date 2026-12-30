using System.Diagnostics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class ArcEngagedFlightTests
{
    private const double Tick = 0.1;
    private const ulong Player = 0x8318E15B;

    private static ArcMovementProfile Wasp => ShippedContent.Value.ArcProfiles[Arcs.Wasp].Flight!;

    private static ArcEngagementProfile Settings => Wasp.Engagement;

    [Fact]
    public void Noticing_a_player_it_brakes_from_cruise_within_a_second_and_turns_to_face_them()
    {
        Vector3D start = new(0, 0, 600);
        ArcEngagedFlight flight = Engage(new ArcPose(start, new Vector3D(330, 0, 0), 0, 0, true), start, null, 1);
        Vector3D player = new(300, 2000, 100);
        ArcPerception noticing = new(ArcAiState.Alert, Player, player, true, player, 0, null, false);
        double speedAfterASecond = double.NaN;
        for (double time = Tick; time <= 5 + 1e-9; time += Tick)
        {
            flight.Advance(time, noticing);
            if (Math.Abs(time - 0.5) < 1e-6)
            {
                Assert.Equal(ArcEngagedMode.Notice, flight.Mode);
            }

            if (Math.Abs(time - 1.2) < 1e-6)
            {
                speedAfterASecond = Horizontal(flight.Body.Pose.Velocity);
            }

            if (Math.Abs(time - 2.5) < 1e-6)
            {
                // About 80 degrees turned in two and a half seconds, at its engaged yaw response.
                Assert.InRange(YawError(flight.Body.Pose, player), 0, 10);
            }
        }

        // Official Wasps brake from 3.3 m/s to 0.5 m/s within about a second, nose to the player (its braking eases in and out, so a little
        // later).
        Assert.InRange(speedAfterASecond, 0, 80);
        Assert.Equal(ArcEngagedMode.Watch, flight.Mode);
        ArcPose pose = flight.Body.Pose;
        Assert.InRange(YawError(pose, player), 0, 8);
        Assert.InRange(Horizontal(pose.Velocity), 0, 30);
    }

    [Fact]
    public void In_combat_it_holds_its_stand_off_distance_and_height_facing_a_moving_target_and_is_deterministic()
    {
        (List<double> distances, List<double> heights, List<double> yawErrors, double fastest, double fastestClimb, ArcPose end) = Chase(5);
        distances.Sort();
        yawErrors.Sort();
        double median = distances[distances.Count / 2];
        Assert.InRange(median, Settings.StandOffDistance - 350, Settings.StandOffDistance + 250);
        Assert.InRange(distances[distances.Count / 20], 800, Settings.StandOffDistance);
        Assert.InRange(distances[^(distances.Count / 20)], Settings.StandOffDistance - Settings.StandOffSpread, 2200);
        Assert.All(heights, height => Assert.InRange(height, Settings.MinHeight - 150, Settings.MaxHeight + 150));
        Assert.InRange(yawErrors[yawErrors.Count / 2], 0, 10);
        Assert.InRange(yawErrors[yawErrors.Count * 9 / 10], 0, 30);
        Assert.InRange(fastest, 600, Settings.MaxDashSpeed + 150);
        Assert.InRange(fastestClimb, 0, Settings.MaxClimbSpeed + 150);

        Assert.Equal(end, Chase(5).End);
    }

    [Fact]
    public void It_hovers_while_it_winds_up_and_fires_and_moves_on_as_its_gun_cools_down()
    {
        Assert.Equal((true, true), (Settings.StopToShoot, Settings.MovesInCoolDown));
        Vector3D start = new(-1500, -300, 600);
        ArcEngagedFlight flight = Engage(new ArcPose(start, default, 0, 0, true), start, null, 5);
        double time = 0;
        Travel(10);

        // Its target walks on, but it stays where it braked.
        flight.Shooting = true;
        Travel(2);
        Assert.InRange(Travel(3), 0, 60);

        flight.CoolingDown = true;
        Assert.True(Travel(3) > 300);
        return;

        // How far it gets in a while.
        double Travel(double seconds)
        {
            Vector3D from = flight.Body.Pose.Location;
            for (double end = time + seconds; time < end - 1e-9;)
            {
                time += Tick;
                Vector3D target = new(300 * time, 0, 100);
                flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, target, true, target, time, null, false));
            }

            return Distance(from, flight.Body.Pose.Location);
        }
    }

    [Fact]
    public void Behind_a_wall_it_flies_around_it_to_a_stand_off_point_that_sees_its_target()
    {
        // A wall 12 m wide and 20 m tall between the wasp and its target; it blocks movement and AI sight.
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Pioneer/Environment/Wall/SM_Wall.SM_Wall",
            boxes: [SyntheticMaps.Box(new System.Numerics.Vector3(50, 600, 1000))])), cell, SyntheticMaps.At(700, 0, 1000),
            CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiVisibility), PhysicalSurfaceType.Concrete);
        AirNavigationOctree octree = SyntheticOctree.Build(100, 7, new Vector3D(-6400, -6400, -3000), [(new Vector3D(550, -750, -3000), new Vector3D(850, 750, 2100))]);
        CollisionWorld world = new(builder.Build()) { Air = new AirNavigation(new MapAirNavigation(GameBuild.GameDataBuildId, "Test_P", [octree])) };

        Vector3D target = new(0, 0, 100);
        Vector3D start = new(1500, 0, 600);
        Assert.False(Sees(world, start, target));
        ArcEngagedFlight flight = Engage(new ArcPose(start, default, Math.PI, 0, true), start, world, 2);
        ArcPerception fighting = new(ArcAiState.Combat, Player, target, false, target, 0, target, false);
        for (double time = Tick; time <= 40 + 1e-9; time += Tick)
        {
            flight.Advance(time, fighting);
            Vector3D at = flight.Body.Pose.Location;
            Assert.False(Math.Abs(at.X - 700) < 50 + Wasp.BodyRadius && Math.Abs(at.Y) < 600 + Wasp.BodyRadius && at.Z < 2000 + Wasp.BodyRadius, $"inside the wall at {at}");
        }

        ArcPose pose = flight.Body.Pose;
        Assert.True(Sees(world, pose.Location, target), $"no line of sight from {pose.Location}");
        Assert.InRange(Horizontal(Minus(pose.Location, target)), Settings.StandOffDistance - 400, Settings.StandOffDistance + 400);
        Assert.InRange(YawError(pose, target), 0, 15);
    }

    [Fact]
    public void In_air_its_pathing_takes_for_blocked_it_does_not_back_out_while_nothing_is_in_its_way()
    {
        AirNavigationOctree octree = SyntheticOctree.Build(100, 7, new Vector3D(-6400, -6400, -3000), [(new Vector3D(-150, -150, 450), new Vector3D(40, 150, 750))]);
        CollisionWorld world = new(SyntheticMaps.Builder().Build()) { Air = new AirNavigation(new MapAirNavigation(GameBuild.GameDataBuildId, "Test_P", [octree])) };
        Vector3D home = new(0, 0, 600);
        ArcEngagedFlight flight = Engage(new ArcPose(home, default, 0, 0, true), home, world, 6);
        ArcPerception alert = new(ArcAiState.Alert, 0, null, false, null, 0, null, false);
        for (double time = Tick; time <= 20; time += Tick)
        {
            flight.Advance(time, alert);
            Assert.Null(flight.BackingOut);
        }

        Assert.InRange(Distance(flight.Body.Pose.Location, home), 0, 150);
    }

    [Fact]
    public void Idle_again_it_flies_back_to_the_point_of_its_route_it_left_at_cruise_speed()
    {
        Vector3D home = new(0, 0, 600);
        Vector3D player = new(4000, 0, 100);
        ArcEngagedFlight flight = Engage(new ArcPose(home, new Vector3D(320, 0, 0), 0, 0, true), home, null, 6);
        double time = Tick;
        for (; time <= 15 + 1e-9; time += Tick)
        {
            flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, player, true, player, time, null, false));
        }

        Assert.InRange(Distance(flight.Body.Pose.Location, home), 1500, 4000);
        ArcPerception idle = new(ArcAiState.Idle, 0, null, false, null, double.NegativeInfinity, null, false);
        double fastest = 0;
        for (double settled = time + 2; !flight.Returned && time < 60; time += Tick)
        {
            flight.Advance(time, idle);
            Assert.Equal(ArcEngagedMode.Return, flight.Mode);
            if (time >= settled)
            {
                fastest = Math.Max(fastest, Horizontal(flight.Body.Pose.Velocity));
            }
        }

        Assert.True(flight.Returned);
        ArcPose pose = flight.Body.Pose;
        Assert.InRange(Distance(pose.Location, home), 0, Settings.ReturnDistance);
        Assert.InRange(fastest, Wasp.CruiseSpeed * 0.8, Wasp.CruiseSpeed * 1.2);
        // It hands back under way toward its home, at about its idle cruise speed.
        Assert.InRange(Horizontal(pose.Velocity), Wasp.CruiseSpeed * 0.5, Wasp.CruiseSpeed * 1.2);
    }

    [Fact]
    public void A_target_far_beyond_its_leash_draws_it_only_to_the_leash()
    {
        ArcMovementProfile profile = Wasp with { Engagement = Settings with { LeashDistance = 3000 } };
        Vector3D home = new(0, 0, 600);
        Vector3D player = new(10000, 0, 100);
        ArcHitFlight body = new(profile, new ArcPose(home, default, 0, 0, true), home, null, 0, 7);
        ArcEngagedFlight flight = new(profile, body, home, null, 7);
        for (double time = Tick; time <= 30 + 1e-9; time += Tick)
        {
            flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, player, true, player, time, null, false));
            Assert.InRange(Horizontal(Minus(flight.Body.Pose.Location, home)), 0, 3000 + 300);
        }

        Assert.InRange(Horizontal(Minus(flight.Body.Pose.Location, home)), 2500, 3300);
    }

    [Theory]
    [InlineData(4500)]
    [InlineData(20000)]
    public void Searching_for_a_player_lost_beyond_its_leash_it_stays_within_the_leash(double distance)
    {
        // The nearer player leaves some points around them within its leash; around the farther one there are none.
        ArcMovementProfile profile = Wasp with { Engagement = Settings with { LeashDistance = 3000 } };
        Vector3D home = new(0, 0, 600);
        Vector3D player = new(distance, 0, 100);
        ArcHitFlight body = new(profile, new ArcPose(home, default, 0, 0, true), home, null, 0, 7);
        ArcEngagedFlight flight = new(profile, body, home, null, 7);
        for (double time = Tick; time <= 60 + 1e-9; time += Tick)
        {
            flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, null, false, player, 0, null, false));
            Vector3D location = flight.Body.Pose.Location;
            Assert.InRange(Horizontal(Minus(location, home)), 0, 3000 + 300);
            Assert.InRange(location.Z, 0, 2000);
        }
    }

    // With no point within its leash, a search for one is over at once: it must not lay out the next at every physics step.
    [Fact]
    public void Searching_where_its_leash_leaves_no_point_stays_cheap()
    {
        ArcMovementProfile profile = Wasp with { Engagement = Settings with { LeashDistance = 3000 } };
        Vector3D home = new(0, 0, 600);
        Vector3D player = new(20000, 0, 100);
        ArcHitFlight body = new(profile, new ArcPose(home, default, 0, 0, true), home, null, 0, 7);
        ArcEngagedFlight flight = new(profile, body, home, null, 7);
        Fly(0, 30);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Fly(30, 60);

        // Laid out every second step that is about 3400 bytes a step, at every step 5400.
        Assert.InRange((GC.GetAllocatedBytesForCurrentThread() - before) / (30 / Tick), 1, 4400);
        return;

        void Fly(double from, double to)
        {
            for (double time = from + Tick; time <= to + 1e-9; time += Tick)
            {
                flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, null, false, player, 0, null, false));
            }
        }
    }

    [Fact]
    public void A_hit_in_combat_pushes_it_and_it_flies_back_to_its_stand_off_point()
    {
        Vector3D target = new(0, 0, 100);
        Vector3D start = new(-1500, 0, 700);
        ArcEngagedFlight flight = Engage(new ArcPose(start, default, 0, 0, true), start, null, 8);
        ArcPerception fighting = new(ArcAiState.Combat, Player, target, true, target, 0, null, false);
        double time = Tick;
        for (; time <= 10 + 1e-9; time += Tick)
        {
            flight.Advance(time, fighting);
        }

        Vector3D before = flight.Body.Pose.Location;
        Assert.True(flight.Body.Hit(flight.Body.Body.Position, new Vector3D(0, 1, 0), Wasp.Physics.HitImpulse(ForceMagnitude.Small)));
        double pushed = 0;
        for (double end = time + 8; time <= end; time += Tick)
        {
            flight.Advance(time, fighting);
            pushed = Math.Max(pushed, Distance(flight.Body.Pose.Location, before));
        }

        Assert.Equal(1, flight.Body.Hits);
        Assert.InRange(pushed, 150, 2000);
        Assert.Equal(ArcEngagedMode.Combat, flight.Mode);
        ArcPose pose = flight.Body.Pose;
        Assert.InRange(Horizontal(Minus(pose.Location, target)), Settings.StandOffDistance - 250, Settings.StandOffDistance + 250);
        Assert.InRange(YawError(pose, target), 0, 10);
        Assert.InRange(pose.Location.Z - target.Z, Settings.MinHeight - 100, Settings.MaxHeight + 100);
    }

    [RealDataFact]
    public void On_the_dam_a_fighting_wasp_keeps_to_free_air_around_a_walking_player_and_its_pathing_stays_cheap()
    {
        MapData dam = RealGameData.Dam;
        CollisionWorld world = new(SyntheticMaps.Builder().Build()) { Air = new AirNavigation(dam.AirNavigation) };
        AirOctree octree = world.Air!.For(Wasp.BodyRadius)!;
        ArcSpawner[] wasps = [.. ShippedContent.Value.ArcSpawners(RealGameData.Data)[dam.WorldName].Where(spawner => spawner.EnemyTypes.Contains(Arcs.Wasp.EnemyType))];
        (int samples, int free) = (0, 0);
        Stopwatch watch = Stopwatch.StartNew();
        foreach (ArcSpawner spawner in wasps.Take(8))
        {
            SplinePathPlacement route = dam.SplinePaths.First(path => path.Name == spawner.Routes[0]);
            ArcHomePoints homes = ArcRoutes.HomePoints(spawner, route, 6300);
            Vector3D home = homes.Points[homes.Nearest(spawner.Location)];
            ArcEngagedFlight flight = Engage(new ArcPose(home, default, 0, 0, true), home, world, 9);
            for (double time = Tick; time <= 30 + 1e-9; time += Tick)
            {
                // The player walks a 20 m circle 3 m below the route, around a point 15 m off it.
                Vector3D player = new(home.X + 1500 + (1000 * Math.Cos(time * 0.3)), home.Y + (1000 * Math.Sin(time * 0.3)), home.Z - 300);
                flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, player, true, player, time, null, false));
                if (time < 5)
                {
                    continue;
                }

                samples++;
                free += octree.IsFree(flight.Body.Pose.Location) ? 1 : 0;
            }
        }

        // Without the map's collision nothing stops it cutting a corner of its path into a tree canopy.
        Assert.True(free >= samples * 0.9, $"{free} of {samples} samples in free air");
        // 8 wasps x 30 s: well under the time they flew.
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 8);
    }

    [Fact]
    public void Synthetic_fighting_wasp_in_open_air_keeps_finite_pose_around_a_walking_player()
    {
        Vector3D home = new(0, 0, 600);
        CollisionWorld world = new(SyntheticMaps.Builder().Build());
        ArcEngagedFlight flight = Engage(new ArcPose(home, default, 0, 0, true), home, world, 9);

        for (double time = Tick; time <= 10 + 1e-9; time += Tick)
        {
            Vector3D player = new(1500 + (1000 * Math.Cos(time * 0.3)), 1000 * Math.Sin(time * 0.3), 300);
            flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, player, true, player, time, null, false));
        }

        Vector3D end = flight.Body.Pose.Location;
        Assert.True(double.IsFinite(end.X) && double.IsFinite(end.Y) && double.IsFinite(end.Z));
        Assert.True(double.IsFinite(flight.Body.Pose.Yaw));
        Assert.InRange(end.Z, 200, 1500);
    }

    // A wasp fighting a target that walks 15 s east at 3 m/s, then 15 s north at 5 m/s: the samples from the sixth second on.
    private static (List<double> Distances, List<double> Heights, List<double> YawErrors, double Fastest, double FastestClimb, ArcPose End) Chase(int seed)
    {
        Vector3D start = new(-1500, -300, 600);
        ArcEngagedFlight flight = Engage(new ArcPose(start, default, 0, 0, true), start, null, seed);
        (List<double> distances, List<double> heights, List<double> yawErrors) = ([], [], []);
        (double fastest, double fastestClimb) = (0, 0);
        for (double time = Tick; time <= 30 + 1e-9; time += Tick)
        {
            Vector3D target = time <= 15 ? new Vector3D(300 * time, 0, 100) : new Vector3D(4500, 500 * (time - 15), 100);
            flight.Advance(time, new ArcPerception(ArcAiState.Combat, Player, target, true, target, time, null, false));
            if (time < 6)
            {
                continue;
            }

            ArcPose pose = flight.Body.Pose;

            distances.Add(Horizontal(Minus(pose.Location, target)));
            heights.Add(pose.Location.Z - target.Z);
            yawErrors.Add(YawError(pose, target));
            fastest = Math.Max(fastest, Horizontal(pose.Velocity));
            fastestClimb = Math.Max(fastestClimb, Math.Abs(pose.Velocity.Z));
        }

        return (distances, heights, yawErrors, fastest, fastestClimb, flight.Body.Pose);
    }

    private static ArcEngagedFlight Engage(ArcPose pose, Vector3D home, CollisionWorld? world, int seed)
    {
        ArcHitFlight body = new(Wasp, pose, pose.Location, world, 0, seed);
        return new ArcEngagedFlight(Wasp, body, home, world, seed);
    }

    private static bool Sees(CollisionWorld world, Vector3D from, Vector3D to)
    {
        Vector3D way = Minus(to, from);
        double length = Distance(from, to);
        return world.Raycast(from, new System.Numerics.Vector3((float)(way.X / length), (float)(way.Y / length), (float)(way.Z / length)), length,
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
