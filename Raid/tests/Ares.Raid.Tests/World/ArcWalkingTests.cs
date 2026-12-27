using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>Where an ARC that walks on its legs goes on made-up ground.</summary>
public sealed class ArcWalkingTests
{
    private const double Step = 1.0 / 30;

    private static readonly ArcPerception s_calm = new(ArcAiState.Idle, 0, null, false, null, double.NegativeInfinity, null, false);

    private static ArcWalkingProfile Profile => (ArcWalkingProfile)ShippedContent.Value.ArcProfiles[Arcs.Leaper].Movement!;

    [Fact]
    public void Idle_it_walks_its_route_to_and_fro_without_stopping()
    {
        ArcHomePoints route = Line(new Vector3D(0, 0, 0), new Vector3D(6000, 0, 0));
        ArcWalking walker = new(Profile, WalkerShape.Walker, new Vector3D(3000, 0, 145), 0, null, null, route, 1);
        List<double> places = [];
        for (int step = 1; step < 30 * 90; step++)
        {
            walker.Advance(step * Step, s_calm, false);
            places.Add(walker.Pose.Location.X);
            Assert.InRange(walker.Pose.Location.Y, -400, 400);
        }

        // It may overshoot the end by less than the distance it looks ahead, before it turns back.
        Assert.InRange(places.Min(), -200, 400);
        Assert.InRange(places.Max(), 5600, 6200);
        Assert.False(walker.Settled);
    }

    [Fact]
    public void A_short_route_it_walks_too_and_on_a_tiny_one_it_stands()
    {
        ArcWalking walker = new(Profile, WalkerShape.Walker, new Vector3D(0, 0, 145), 0, null, null, Line(default, new Vector3D(2000, 0, 0)), 1);
        double farthest = 0;
        for (int step = 1; step < 30 * 30; step++)
        {
            walker.Advance(step * Step, s_calm, false);
            farthest = Math.Max(farthest, walker.Pose.Location.X);
        }

        Assert.InRange(farthest, 1500, 2300);

        ArcWalking stays = new(Profile, WalkerShape.Walker, new Vector3D(0, 0, 145), 0, null, null, Line(default, new Vector3D(500, 0, 0)), 1);
        Advance(stays, 0, 5, s_calm);
        Assert.False(stays.Wants);
        Assert.True(stays.Settled);
    }

    // Its ground ends before a wall, further from the target than it would like to stop.
    [Theory]
    [InlineData(3265, 215, 315)]
    [InlineData(3100, 200, 310)]
    public void A_target_beside_a_wall_it_comes_as_near_as_it_can_and_is_not_stuck_there(double ahead, double least, double most)
    {
        ArcWalking walker = new(Profile, WalkerShape.Walker, new Vector3D(0, 0, 145), 0, null, new Before(3000), null, 1);
        Vector3D target = new(ahead, 0, 0);

        Advance(walker, 0, 15, new ArcPerception(ArcAiState.Combat, 7, target, true, target, 0, null, false));

        Assert.InRange(ArcRoutes.Distance(walker.Pose.Location with { Z = 0 }, target), least, most);
        Assert.False(walker.Wants);
    }

    // From off its ground it comes back; a target far from that ground it goes to the edge for, and it is only stuck where it finds no way back.
    [Theory]
    [InlineData(-250, 1500, 1300, 1700, false)]
    [InlineData(2000, 4900, 3950, 4100, false)]
    [InlineData(-1500, 1500, -1550, -1450, true)]
    public void It_goes_as_near_as_its_ground_allows_from_wherever_it_is(double from, double to, double least, double most, bool stuck)
    {
        GroundNavigation ground = new(new GroundMesh(SyntheticGround.Build([SyntheticGround.Rectangle(0, -2000, 4000, 2000)])));
        ArcWalking walker = new(Profile with { StopDistance = 100 }, WalkerShape.Walker, new Vector3D(from, 0, 145), 0, null, ground, null, 1);
        Vector3D target = new(to, 0, 0);

        Advance(walker, 0, 15, new ArcPerception(ArcAiState.Combat, 7, target, true, target, 0, null, false));

        Assert.InRange(walker.Pose.Location.X, least, most);
        Assert.Equal(stuck, walker.Wants);
    }

    // It can stand on the top of a rock but not walk around there: it is stuck when that keeps it from its target, and it jumps there
    // from a floor only when there is no ground near that it can walk on from.
    [Fact]
    public void A_piece_of_ground_too_small_for_it_keeps_it_from_its_target_and_is_the_last_place_to_jump_to()
    {
        GroundNavigation ground = new(new GroundMesh(SyntheticGround.Build([SyntheticGround.Rectangle(0, -2000, 4000, 2000), SyntheticGround.Rectangle(4600, -200, 5000, 200)])));
        ArcWalking stuck = new(Profile with { StopDistance = 100 }, WalkerShape.Walker, new Vector3D(4800, 0, 145), 0, null, ground, null, 1);
        Vector3D target = new(1000, 0, 0);
        Advance(stuck, 0, 8, new ArcPerception(ArcAiState.Combat, 7, target, true, target, 0, null, false));
        Assert.InRange(stuck.Pose.Location.X, 4500, 4700);
        Assert.True(stuck.Wants);

        ArcStride free = new ArcWalking(Profile, WalkerShape.Walker, new Vector3D(3000, 0, 145), 0, null, ground, null, 1).Stride;
        Assert.Equal(new Double3(3500, 100, 0), free.Standable(new Double3(3500, 100, 0), 450));
        Assert.Equal(new Double3(4000, 0, 0), free.Standable(new Double3(4300, 0, 0), 450));
        Assert.Equal(new Double3(4000, 0, 0), free.Standable(new Double3(4620, 0, 0), 650));

        // With nothing else near, it takes the small piece: it can jump free from there.
        Assert.Equal(new Double3(4800, 0, 0), free.Standable(new Double3(4800, 0, 0), 450));
        Assert.Null(free.Standable(new Double3(5600, 0, 0), 450));
    }

    [Fact]
    public void Round_a_closed_route_it_goes_on_and_on()
    {
        Vector3D[] round = [new(0, 0, 0), new(4000, 0, 0), new(4000, 4000, 0), new(0, 4000, 0)];
        ArcHomePoints route = ArcRoutes.HomePoints(Spawner(), new Structs.Game.World.SplinePathPlacement("Round", true) { Points = [.. round] }, 300);
        ArcWalking walker = new(Profile, WalkerShape.Walker, new Vector3D(0, 0, 145), 0, null, null, route, 1);
        double turned = 0;
        double before = 0;
        for (int step = 1; step < 30 * 120; step++)
        {
            walker.Advance(step * Step, s_calm, false);
            Vector3D at = walker.Pose.Location;
            double around = Math.Atan2(at.Y - 2000, at.X - 2000);
            turned += step == 1 ? 0 : Math.IEEERemainder(around - before, 2 * Math.PI);
            before = around;
        }

        Assert.InRange(Math.Abs(turned) / (2 * Math.PI), 1.7, 3);
    }

    [Fact]
    public void When_no_player_is_near_it_comes_to_rest_and_walks_on_later()
    {
        ArcWalking walker = new(Profile, WalkerShape.Walker, new Vector3D(3000, 0, 145), 0, null, null, Line(default, new Vector3D(20000, 0, 0)), 1);
        Advance(walker, 0, 10, s_calm);
        Assert.False(walker.Settled);

        walker.Settles = true;
        Advance(walker, 10, 16, s_calm);
        Assert.True(walker.Settled);
        double rested = walker.Pose.Location.X;

        walker.Settles = false;
        walker.Wake(500);
        Advance(walker, 500, 510, s_calm);
        Assert.InRange(Math.Abs(walker.Pose.Location.X - rested), 1500, 3100);
    }

    [Fact]
    public void In_combat_it_runs_to_its_target_and_faces_it_and_holds_still_when_told()
    {
        ArcWalking walker = new(Profile, WalkerShape.Walker, new Vector3D(0, 0, 145), 0, null, null, null, 1);
        Vector3D target = new(6000, 3000, 0);
        ArcPerception fight = new(ArcAiState.Combat, 7, target, true, target, 0, null, false);
        double fastest = 0;
        for (int step = 1; step < 30 * 15; step++)
        {
            walker.Advance(step * Step, fight, false);
            fastest = Math.Max(fastest, ArcRoutes.Distance(default, walker.Pose.Velocity));
        }

        Assert.InRange(fastest, 600, 830);
        Assert.InRange(ArcRoutes.Distance(walker.Pose.Location with { Z = 0 }, target), 150, 300);

        Vector3D moved = new(-6000, 0, 0);
        Vector3D held = walker.Pose.Location;
        for (int step = 30 * 15; step < 30 * 25; step++)
        {
            walker.Advance(step * Step, fight with { TargetLocation = moved, LastKnownLocation = moved }, true);
        }

        Assert.InRange(ArcRoutes.Distance(walker.Pose.Location, held), 0, 250);
        Double3 way = (Double3.From(moved) - Double3.From(walker.Pose.Location)) with { Z = 0 };
        Assert.InRange(Double3.Dot(walker.Stride.Ahead, way.Normalized()), 0.99, 1);
    }

    [Fact]
    public void It_shows_both_parts_of_each_leg_where_they_are()
    {
        ArcWalking walker = new(Profile, WalkerShape.Walker, new Vector3D(0, 0, 145), 0.5, null, null, null, 1);

        ArcPartPose[] shown = Shown(walker);

        Assert.Equal([20, 23, 31, 34, 42, 45, 53, 56], shown.Select(part => part.PartId));
        for (int leg = 0; leg < 4; leg++)
        {
            Assert.InRange(ArcRoutes.Distance(shown[2 * leg].Location, walker.Stride.Poses[leg].Hip.ToVector3D()), 0, 1);
            Assert.InRange(ArcRoutes.Distance(shown[(2 * leg) + 1].Location, walker.Stride.Poses[leg].Knee.ToVector3D()), 0, 1);
        }
    }

    [Fact]
    public void A_leg_that_breaks_falls_off_and_lies_on_the_ground_while_it_limps_on_until_it_dies()
    {
        ArcWalking walker = new(Profile, WalkerShape.Walker, new Vector3D(0, 0, 145), 0, null, null, Line(default, new Vector3D(20000, 0, 0)), 1);
        Advance(walker, 0, 5, s_calm);
        walker.Broke(part => part != 23, part => part == 23);
        Assert.False(walker.Settled);
        Advance(walker, 5, 15, s_calm);

        ArcPartPose[] legs = Shown(walker);
        Assert.Equal([20, 23, 31, 34, 42, 45, 53, 56], legs.Select(part => part.PartId));
        Vector3D dropped = legs[1].Location;
        Assert.InRange(dropped.Z, 0, 40);
        Assert.InRange(ArcRoutes.Distance(walker.Pose.Location, dropped), 800, 3000);
        Assert.InRange(ArcRoutes.Distance(legs[0].Location, walker.Stride.Poses[0].Hip.ToVector3D()), 0, 1);

        walker.Broke(part => part is not (20 or 23), part => part is 20 or 23);
        walker.Die(100);
        Assert.False(walker.AtRest);
        Advance(walker, 100, 110, s_calm);

        Assert.True(walker.AtRest);
        Assert.True(walker.Settled);
        legs = Shown(walker);
        Assert.Equal(dropped, legs[1].Location);
        Assert.InRange(legs[0].Location.Z, 0, 40);
        Assert.InRange(walker.Pose.Location.Z, 55, 65);
        Assert.Equal(default, walker.Pose.Velocity);
    }

    // The parts of its legs as clients read them.
    private static ArcPartPose[] Shown(ArcWalking walker) =>
        [.. ArcPartPoses.FromValue(PendulumCodec.Default.Value(ArcPartPoses.DescriptorId, walker.PartPoses([]).Values())).Parts];

    private static void Advance(ArcWalking walker, double from, double to, ArcPerception perception)
    {
        for (int step = (int)(from / Step) + 1; step <= to / Step; step++)
        {
            walker.Advance(step * Step, perception, false);
        }
    }

    private static ArcSpawner Spawner() => new("1", "Spawner", "", default, 0, "", [], [], 0, 0);

    private static ArcHomePoints Line(Vector3D from, Vector3D to) =>
        ArcRoutes.HomePoints(Spawner(), new Structs.Game.World.SplinePathPlacement("Line", false) { Points = [from, to] }, 300);

    // Ground that ends at a line across X.
    private sealed class Before(double end) : IGroundPaths
    {
        public IReadOnlyList<Vector3D> Find(Vector3D from, Vector3D to) => [Clamp(to)];

        public Vector3D? Nearest(Vector3D point, double maxDistance) => Clamp(point);

        public Vector3D? Start(Vector3D near, IReadOnlyList<Vector3D> places, double maxDistance) => near;

        public GroundSpot? Spot(Vector3D point, double maxDistance, int? piece) => new(Clamp(point), 0);

        private Vector3D Clamp(Vector3D point) => point with { X = Math.Min(point.X, end) };
    }
}
