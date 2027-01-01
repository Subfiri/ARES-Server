using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>The body of an ARC that walks on its legs, on made-up ground.</summary>
public sealed class ArcStrideTests
{
    private const double Step = ArcWalking.StepSeconds;

    // A foot on the ground is this near to it, in centimetres.
    private const double FootRoom = 15;

    // At rest a foot is this near to where it belongs, in centimetres.
    private const double Astray = 30;

    // Half the size of what lands in its way, in centimetres.
    private const int LandedHalfLength = 300;
    private const int LandedHalfWidth = 1500;

    private static ArcWalkingProfile Profile => (ArcWalkingProfile)ShippedContent.Value.ArcProfiles[Arcs.Leaper].Movement!;

    [Fact]
    public void It_does_not_walk_off_the_ground_its_size_can_walk_on()
    {
        ArcStride stride = new(Profile, WalkerShape.Walker, null, new Strip());
        stride.Place(default, 0);
        for (int step = 0; step < 30 * 25; step++)
        {
            stride.Step(Step, Toward(new Double3(3000, 3000, 0), 300));
            Assert.InRange(stride.Location.Y, -10, 540);
        }

        // It slid along the edge instead of stopping there.
        Assert.InRange(stride.Location.X, 2500, 3500);
    }

    [Fact]
    public void On_level_ground_it_walks_at_its_speed_and_each_standing_foot_stays_where_it_is()
    {
        ArcStride stride = Place(null, 0);
        Double3[] before = Feet(stride);
        int[] steps = new int[before.Length];
        bool[] stood = [.. before.Select(_ => true)];
        double from = 0;
        for (int step = 0; step < 30 * 20; step++)
        {
            stride.Step(Step, Toward(new Double3(100000, 0, 0), 300));
            Double3[] feet = Feet(stride);
            for (int leg = 0; leg < feet.Length; leg++)
            {
                bool stands = stride.Stands(leg);
                if (stands && stood[leg])
                {
                    Assert.InRange((feet[leg] - before[leg]).Length(), 0, 1);
                    Assert.InRange(feet[leg].Z, -1, 1);
                }

                steps[leg] += stands && !stood[leg] ? 1 : 0;
                stood[leg] = stands;
            }

            before = feet;
            from = step == (30 * 5) - 1 ? stride.Location.X : from;
        }

        Assert.InRange((stride.Location.X - from) / 15, 285, 305);
        Assert.InRange(stride.Location.Y, -5, 5);
        Assert.InRange(stride.Location.Z, Profile.Height - 10, Profile.Height + 10);

        // A stride takes 1.4 seconds.
        Assert.All(steps, count => Assert.InRange(count, 13, 15));
        Assert.All(steps, count => Assert.InRange(count, steps.Min(), steps.Min() + 1));
    }

    [Fact]
    public void Told_to_stand_it_stops_with_its_feet_where_they_belong_and_then_nothing_moves()
    {
        ArcStride stride = Place(null, 0);
        Run(stride, 5, Toward(new Double3(100000, 0, 0), 300));
        Assert.False(stride.Still);

        Run(stride, 6, ArcStrideOrder.Stand());

        Assert.True(stride.Still);
        (Double3 at, Double3[] feet) = (stride.Location, Feet(stride));
        Run(stride, 3, ArcStrideOrder.Stand());
        Assert.Equal(at, stride.Location);
        Assert.Equal(feet, Feet(stride));
        Assert.Equal(default, stride.Velocity);
    }

    [Theory]
    [InlineData(120)]
    [InlineData(-90)]
    public void It_turns_on_the_spot_by_stepping(double degrees)
    {
        ArcStride stride = Place(null, 0);
        (double sine, double cosine) = Math.SinCos(degrees * Math.PI / 180);

        Run(stride, 8, ArcStrideOrder.Stand(new Double3(5000 * cosine, 5000 * sine, 0)));

        Assert.True(stride.Still);
        Assert.InRange(Double3.Dot(stride.Ahead, new Double3(cosine, sine, 0)), Math.Cos(3 * Math.PI / 180), 1);
        Assert.InRange((stride.Location with { Z = 0 }).Length(), 0, 10);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void It_leans_to_the_outside_of_a_turn_and_stands_level_after_it(int side)
    {
        ArcWalkingProfile profile = Profile with { Lean = 0.06 };
        ArcStride stride = Place(profile);
        Double3 behind = new(-5000, side * 1000, 0);

        Run(stride, 1, ArcStrideOrder.Stand(behind));

        // Turning at its fastest, to the right for a place on its right: its top points the other way.
        Double3 up = ArcHoverMath.Rotate(stride.Turn, ArcHoverMath.Up);
        double lean = Math.Asin(Double3.Dot(up, Double3.Cross(ArcHoverMath.Up, stride.Ahead))) * 180 / Math.PI;
        Assert.InRange(lean * -side, (profile.TurnRate * 0.06) - 0.2, (profile.TurnRate * 0.06) + 0.2);

        Run(stride, 8, ArcStrideOrder.Stand(behind));
        Assert.True(stride.Still);
        Assert.InRange(stride.Tilt, 0, 0.1);
    }

    [Fact]
    public void It_lowers_itself_to_walk_and_rises_again_once_it_stands()
    {
        ArcStride stride = Place(Profile with { Rise = 20 });
        Assert.Equal(Profile.Height + 20, stride.Location.Z, 0.01);

        (double least, double most) = (double.PositiveInfinity, 0);
        for (int step = 0; step < 30 * 8; step++)
        {
            stride.Step(Step, Toward(new Double3(100000, 0, 0), 300));
            (least, most) = step < 30 * 3 ? (least, most) : (Math.Min(least, stride.Location.Z), Math.Max(most, stride.Location.Z));
        }

        Assert.InRange((least + most) / 2, Profile.Height - 3, Profile.Height + 3);

        Run(stride, 6, ArcStrideOrder.Stand());
        Assert.True(stride.Still);
        Assert.InRange(stride.Location.Z, Profile.Height + 18, Profile.Height + 21);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(10, 0.79)]
    [InlineData(20, 0.61)]
    [InlineData(25, 0.53)]
    [InlineData(-20, 1.057)]
    public void On_a_slope_it_walks_slower_or_faster_with_its_feet_on_the_ground(double slope, double share)
    {
        ArcStride stride = Place(Ramp(slope), 0);
        double rise = Math.Tan(slope * Math.PI / 180);
        Double3 start = default;
        for (int step = 0; step < 30 * 12; step++)
        {
            stride.Step(Step, Toward(new Double3(100000, 0, 0), 300));
            start = step == (30 * 6) - 1 ? stride.Location : start;
            for (int leg = 0; leg < stride.Poses.Count; leg++)
            {
                Double3 foot = stride.Poses[leg].Foot;
                double above = foot.Z - (foot.X * rise);
                Assert.True(above > -FootRoom && (!stride.Stands(leg) || above < FootRoom), $"foot {leg} is {above:f0} cm above the ground after {step * Step:f1} s");
            }
        }

        double level = (stride.Location.X - start.X) / 6;
        Assert.InRange(level / 300, share - 0.06, share + 0.06);
        Rotator turn = ArcHoverMath.ToRotator(stride.Turn);
        Assert.InRange(turn.Pitch, slope - 5, slope + 5);
    }

    [Fact]
    public void It_steps_onto_a_block_and_keeps_its_body_above_it()
    {
        ArcStride stride = Place(World(0, new Vector3(1500, 0, 40)), 0);
        double lowest = double.PositiveInfinity;
        double highest = 0;
        for (int step = 0; step < 30 * 12; step++)
        {
            stride.Step(Step, Toward(new Double3(100000, 0, 0), 300));
            for (int leg = 0; leg < stride.Poses.Count; leg++)
            {
                highest = stride.Stands(leg) ? Math.Max(highest, stride.Poses[leg].Foot.Z) : highest;
            }

            lowest = Math.Abs(stride.Location.X - 1500) < 200 ? Math.Min(lowest, stride.Location.Z) : lowest;
        }

        Assert.InRange(highest, 75, 85);
        Assert.InRange(lowest, 80 + 60, 80 + Profile.Height + 20);
        Assert.InRange(stride.Location.X, 2800, 3700);
    }

    [Theory]
    [InlineData(1, 0.7)]
    [InlineData(2, 0.4)]
    [InlineData(4, 0)]
    public void With_fewer_legs_it_limps_slower_and_lower_and_with_none_it_lies_where_it_is(int lost, double share)
    {
        ArcStride stride = Place(null, 0);
        Assert.Equal(0, ArcHoverMath.ToRotator(stride.Turn).Roll, 1);
        int[] gone = [.. stride.Legs.Take(lost).Select(leg => leg.LowerPartId)];
        stride.Break(part => !gone.Contains(part));
        Assert.All(Enumerable.Range(0, stride.Legs.Count), leg => Assert.Equal(leg >= lost, stride.Stands(leg)));

        Run(stride, 4, Toward(new Double3(100000, 0, 0), 300));
        double from = stride.Location.X;
        Run(stride, 4.2, Toward(new Double3(100000, 0, 0), 300));

        Assert.InRange((stride.Location.X - from) / 4.2, (300 * share) - 5, (300 * share) + 5);
        ArcLimp limp = Profile.Limps[lost - 1];
        Assert.InRange(stride.Location.Z, (Profile.Height * limp.Height) - limp.Sag - 10, (Profile.Height * limp.Height) + 10);
        if (lost == 2)
        {
            // Both legs on its left are gone: it leans that way.
            Assert.InRange(ArcHoverMath.ToRotator(stride.Turn).Roll, -15, -2);
        }
    }

    [Fact]
    public void Without_the_legs_it_loses_while_it_stands_it_sinks_down()
    {
        ArcStride stride = Place(null, 0);
        Run(stride, 1, ArcStrideOrder.Stand());
        Assert.True(stride.Still);
        stride.Break(_ => false);

        Run(stride, 3, ArcStrideOrder.Stand());

        Assert.True(stride.Still);
        Assert.InRange(stride.Location.Z, Math.Max(60, Profile.Height * Profile.Limps[^1].Height) - 5, Math.Max(60, Profile.Height * Profile.Limps[^1].Height) + 5);
    }

    // Its front feet belong inside the wall.
    [Fact]
    public void Before_a_wall_it_comes_to_rest_with_its_feet_where_they_can_stand()
    {
        ArcStride stride = Place(World(0, new Vector3(1750, 0, 400), 400), 0);
        for (int step = 0; step < 30 * 12; step++)
        {
            stride.Step(Step, new ArcStrideOrder(new Double3(1500, 0, 0), 300, 1500 - stride.Location.X, null));
        }

        Run(stride, 6, ArcStrideOrder.Stand());

        Assert.InRange(stride.Location.X, 1400, 1520);
        Assert.True(stride.Still);
        Assert.All(Feet(stride), foot => Assert.InRange(foot.Z, -FootRoom, FootRoom));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_landed_in_its_way_stops_it_while_that_stands(bool stands)
    {
        ArcStride stride = Place(Landed(new Vector3(2000, 0, 0), () => stands), 0);
        Run(stride, 20, Toward(new Double3(100000, 0, 0), 300));

        const double Side = 2000 - LandedHalfLength;
        Assert.Equal(stands, stride.Location.X < Side);
        Assert.Equal(stands, stride.Location.X > Side - Profile.BodyRadius - 10 && stride.Blocked);
    }

    [Fact]
    public void It_slides_along_what_landed_in_its_way()
    {
        ArcStride stride = Place(Landed(new Vector3(2000, 0, 0), () => true), 45);
        for (int step = 0; step < 30 * 20; step++)
        {
            stride.Step(Step, Toward(stride.Location + new Double3(3000, 3000, 0), 300));
            Assert.True(stride.Location.Y > LandedHalfWidth || stride.Location.X < 2000 - LandedHalfLength - Profile.BodyRadius + 1);
        }

        Assert.True(stride.Location.Y > LandedHalfWidth);
    }

    [Theory]
    [InlineData(0.2)]
    [InlineData(0.4)]
    [InlineData(0.6)]
    [InlineData(0.8)]
    public void Told_to_stop_in_the_middle_of_a_turn_it_puts_its_feet_where_they_belong(double seconds)
    {
        ArcStride stride = Place(null, 0);
        Run(stride, seconds, ArcStrideOrder.Stand(new Double3(-1000, 1, 0)));

        Run(stride, 6, ArcStrideOrder.Stand());

        Assert.True(stride.Still);
        Double3 ahead = ArcHoverMath.Rotate(stride.Turn, new Double3(1, 0, 0));
        Double3[] belong = Feet(Place(null, Math.Atan2(ahead.Y, ahead.X) * 180 / Math.PI));
        Assert.All(Feet(stride).Zip(belong), pair => Assert.InRange((pair.First - pair.Second).Length(), 0, Astray));
    }

    // A metre and a half from where the ground ends: its front feet belong past the edge.
    [Fact]
    public void Put_down_next_to_a_drop_it_has_all_its_feet_on_the_ground()
    {
        const double Edge = 20000;
        ArcStride stride = new(Profile, WalkerShape.Walker, World(0, null));
        stride.Place(new Double3(Edge - 150, 0, 0), 0);

        Assert.Contains(Feet(Place(null, 0)), foot => foot.X > 150);
        Assert.All(Feet(stride), foot => Assert.InRange(foot.Z, -FootRoom, FootRoom));
        Assert.All(Feet(stride), foot => Assert.InRange(foot.X, Edge - 1000, Edge));
    }

    // From a block 10 m high, thrown down a little and thrown up a little.
    [Theory]
    [InlineData(1400, -50)]
    [InlineData(700, 80)]
    public void Jumping_down_from_a_ledge_it_does_not_land_on_the_ledge(double ahead, double up)
    {
        ArcStride stride = new(Profile, WalkerShape.Walker, World(0, new Vector3(0, 0, 500), 500));
        stride.Place(new Double3(0, 0, 1000), 0);

        stride.Jump(new ArcJumpPlan(new Double3(ahead, 0, up), 1.2, 0, default, default));
        for (int step = 0; step < 30 * 5 && stride.Airborne; step++)
        {
            stride.Fly(Step);
        }

        Assert.False(stride.Airborne);
        Assert.InRange(stride.Location.X, 500, 3000);
        Assert.InRange(stride.Location.Z, 0, 200);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    public void Dead_it_falls_onto_the_ground_with_its_feet_on_it_and_lies_still(double slope)
    {
        ArcStride stride = Place(Ramp(slope), 0);
        double rise = Math.Tan(slope * Math.PI / 180);
        Run(stride, 5, Toward(new Double3(100000, 0, 0), 800));
        double from = stride.Location.X;
        double seconds = 0;
        for (; !stride.AtRest && seconds < 19; seconds += Step)
        {
            stride.Fall(Step);
        }

        Assert.InRange(seconds, 0.6, 8);
        Assert.InRange(stride.Location.X - from, 20, 800);
        Assert.InRange((stride.Location.Z - (stride.Location.X * rise)) * Math.Cos(slope * Math.PI / 180), 55, 70);
        Assert.InRange(ArcHoverMath.ToRotator(stride.Turn).Pitch, slope - 5, slope + 5);
        Assert.All(Feet(stride), foot => Assert.InRange(foot.Z - (foot.X * rise), -FootRoom, FootRoom));
        Double3 lies = stride.Location;
        Run(stride, 1);
        Assert.Equal(lies, stride.Location);
        Assert.Equal(default, stride.Velocity);
    }

    [Fact]
    public void The_same_orders_give_the_same_walk()
    {
        Assert.Equal(Walk(), Walk());
        return;

        static Double3[] Walk()
        {
            ArcStride stride = Place(Ramp(12), 30);
            Run(stride, 7, Toward(new Double3(3000, 2000, 0), 300));
            Run(stride, 1, ArcStrideOrder.Stand(new Double3(0, 9000, 0)));
            return [stride.Location, .. Feet(stride)];
        }
    }

    [Fact]
    public void A_foot_its_walk_does_not_name_is_refused()
    {
        ArcWalkingProfile unnamed = Profile with { Stance = [.. Profile.Stance.Skip(1)] };

        Assert.Throws<GameDataException>(() => new ArcStride(unnamed, WalkerShape.Walker, null));
    }

    private static ArcStrideOrder Toward(Double3 place, double speed) => new(place, speed, 100000, null);

    private static ArcStride Place(CollisionWorld? world, double yaw)
    {
        ArcStride stride = new(Profile, WalkerShape.Walker, world);
        stride.Place(default, yaw);
        return stride;
    }

    private static ArcStride Place(ArcWalkingProfile profile)
    {
        ArcStride stride = new(profile, WalkerShape.Walker, null);
        stride.Place(default, 0);
        return stride;
    }

    private static Double3[] Feet(ArcStride stride) => [.. stride.Poses.Select(pose => pose.Foot)];

    private static void Run(ArcStride stride, double seconds, ArcStrideOrder order)
    {
        for (int step = 0; step < seconds / Step; step++)
        {
            stride.Step(Step, order);
        }
    }

    private static void Run(ArcStride stride, double seconds)
    {
        for (int step = 0; step < seconds / Step; step++)
        {
            stride.Fall(Step);
        }
    }

    private static CollisionWorld Ramp(double slope) => World(slope, null);

    // Level ground with a big box on it that came down there during the raid.
    private static CollisionWorld Landed(Vector3 place, Func<bool> stands)
    {
        const string Box = "/Game/Test/Landed";
        PlacementFlags blocks = CollisionChannelMask.Of(GameCollisionChannels.Minion);
        MapCollisionBuilder ground = SyntheticMaps.Builder();
        int slab = ground.AddBody(SyntheticMaps.Body("/Game/Test/SM_Slab.SM_Slab", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]));
        ground.AddPlacement(slab, ground.AddCell("/Game/Cell", []), SyntheticMaps.At(0, 0, -10), blocks);
        MapCollisionBuilder shapes = SyntheticMaps.Builder();
        int box = shapes.AddBody(SyntheticMaps.Body("/Game/Test/SM_Landed.SM_Landed", boxes: [SyntheticMaps.Box(new Vector3(LandedHalfLength, LandedHalfWidth, 500))]));
        shapes.AddPlacement(box, shapes.AddCell(Box, []), SyntheticMaps.At(0, 0, 500), blocks);
        CollisionWorld world = new(new CollisionTrees(ground.Build(), shapes.Build()), arrivals: [new Arrival(Box, new Vector3D(place.X, place.Y, place.Z), default, stands)]);
        world.TakeGone();
        return world;
    }

    // Ground that rises along X through the origin, with a block 3 m long at a place, if any, half as high as given.
    private static CollisionWorld World(double slope, Vector3? block, float halfHeight = 40)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        PlacementFlags blocks = CollisionChannelMask.Of(GameCollisionChannels.Minion);
        int slab = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Ramp.SM_Ramp", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]));
        builder.AddPlacement(slab, cell, SyntheticMaps.At(0, 0, -10 / Math.Cos(slope * Math.PI / 180), SyntheticMaps.Rotation(-slope, 0, 1, 0)), blocks);
        if (block is not { } place)
        {
            return new CollisionWorld(builder.Build());
        }

        int body = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Block.SM_Block", boxes: [SyntheticMaps.Box(new Vector3(150, 2000, halfHeight))]));
        builder.AddPlacement(body, cell, SyntheticMaps.At(place.X, place.Y, place.Z), blocks);
        return new CollisionWorld(builder.Build());
    }

    // Ground that ends five metres to the right of the start.
    private sealed class Strip : IGroundPaths
    {
        public IReadOnlyList<Vector3D> Find(Vector3D from, Vector3D to) => [to];

        public Vector3D? Nearest(Vector3D point, double maxDistance) => point with { Y = Math.Min(point.Y, 500) };

        public Vector3D? Start(Vector3D near, IReadOnlyList<Vector3D> places, double maxDistance) => near;

        public GroundSpot? Spot(Vector3D point, double maxDistance, int? piece) => Nearest(point, maxDistance) is { } place ? new GroundSpot(place, 0) : null;
    }
}
