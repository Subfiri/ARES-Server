using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>The physics and the networks of ARCs that learned to walk, with a made-up ARC.</summary>
public sealed class ArcTrainedTests
{
    private const double Tick = ArcWalking.StepSeconds;

    private static readonly ArcJointDrives s_drives = new(120000, 35000, 7e6);

    private static ArcWalkingProfile Profile => (ArcWalkingProfile)ShippedContent.Value.ArcProfiles[Arcs.Leaper].Movement!;

    [Fact]
    public void A_box_weighs_in_its_middle_and_is_harder_to_turn_the_longer_it_is()
    {
        Double3[] box = [.. from x in new[] { 10.0, 50 } from y in new[] { 0.0, 20 } from z in new[] { -5.0, 5 } select new Double3(x, y, z)];

        // A corner within and one on a side change nothing.
        ArcMass mass = ArcMass.Of(12, [[.. box, new Double3(30, 5, 1), new Double3(30, 20, 0)]]).GetValueOrDefault();

        AssertNear(new Double3(30, 10, 0), mass.Middle, 0.01);
        Assert.Equal((20 * 20) + (10 * 10), mass.Inertia.Xx, 0.5);
        Assert.Equal((40 * 40) + (10 * 10), mass.Inertia.Yy, 0.5);
        Assert.Equal((40 * 40) + (20 * 20), mass.Inertia.Zz, 0.5);
        Assert.Equal(0, mass.Inertia.Xy, 0.5);

        // So does how finely its sides are cut up.
        Double3[] fine = [.. from x in Enumerable.Range(0, 9) from y in Enumerable.Range(0, 5) from z in Enumerable.Range(0, 3) select new Double3(10 + (x * 5), y * 5, -5 + (z * 5))];
        Assert.Equal(mass.Inertia.Zz, ArcMass.Of(12, [fine]).GetValueOrDefault().Inertia.Zz, 0.5);

        // Two halves are the same as the whole.
        Double3[][] halves = [[.. box.Select(corner => corner with { X = Math.Min(corner.X, 30) })], [.. box.Select(corner => corner with { X = Math.Max(corner.X, 30) })]];
        ArcMass both = ArcMass.Of(12, halves).GetValueOrDefault();
        AssertNear(mass.Middle, both.Middle, 0.01);
        Assert.Equal(mass.Inertia.Zz, both.Inertia.Zz, 0.5);
        Assert.Null(ArcMass.Of(12, [[.. box.Take(3)]]));
    }

    [Fact]
    public void A_network_gives_what_its_layers_add_up_to()
    {
        ArcTrainedWalk walk = TrainedShape.Walk(ArcTrainedGait.Walk) with { PointLayers = [5, 9], Layers = [21, 11, 22], Features = 17 };
        Random random = new(3);
        float[] weights = Numbers(walk.WeightCount());
        float[] points = Numbers(walk.Sight.Points * ArcTrainedWalk.PointValues);
        float[] features = Numbers(walk.Features);
        float[] actions = new float[walk.Actions];

        // What is 0 is left out on the way.
        (features[3], features[4]) = (0, 0);
        new ArcWalkNetwork(walk, weights).Decide(points, features, actions, new ArcWalkScratch());

        float[] expected = Expected(walk, weights, points, features);
        for (int action = 0; action < actions.Length; action++)
        {
            Assert.Equal(expected[action], actions[action], 1e-4f);
        }

        Assert.Throws<ArgumentException>(() => new ArcWalkNetwork(walk, weights.AsSpan(1)));
        return;

        float[] Numbers(int count) => [.. Enumerable.Range(0, count).Select(_ => (random.NextSingle() * 1.2f) - 0.6f)];
    }

    [Fact]
    public void In_the_air_its_middle_falls_like_a_stone_and_only_what_is_outside_turns_it()
    {
        ArcSurroundings nothing = new(null, double.NegativeInfinity);
        ArcJointedBody body = new(TrainedShape.Frame, nothing) { Drives = s_drives };
        body.Reset(new Double3(0, 0, 5000), Quaternion.Identity);
        body.Velocity = new Double3(300, 0, 200);
        body.TurnAt(new Double3(0.5, 0.2, 1));
        foreach (ArcLimb limb in body.Limbs)
        {
            // Its legs kick all the while.
            limb.KneeTarget = 0.4;
        }

        (Double3 middle, Double3 turning) = Whole(body);
        Double3 speed = Speed(body);
        const int Ticks = 15;
        for (int tick = 0; tick < Ticks; tick++)
        {
            body.Tick(Tick);
        }

        const double Time = Ticks * Tick;
        (Double3 after, Double3 turned) = Whole(body);

        // Each tick moves it with the speed it has at its end.
        AssertNear(middle + (speed * Time) + new Double3(0, 0, -0.5 * ArcJointedBody.Gravity * Time * (Time + Tick)), after, 1);
        AssertNear(turning, turned, turning.Length() * 0.05);
        Assert.InRange(FoldOf(body, 0), 0.3, 0.5);
    }

    [Fact]
    public void What_is_pushed_out_of_the_ground_does_not_fly_off()
    {
        ArcJointedBody body = new(TrainedShape.Frame, new ArcSurroundings(null, 0)) { Drives = s_drives };
        body.Reset(new Double3(0, 0, 500), Quaternion.Identity);
        double feet = Enumerable.Range(0, body.Limbs.Length).Min(leg => body.FootOf(leg).Z);
        double stands = 500 - feet;
        body.Reset(new Double3(0, 0, stands - 30), Quaternion.Identity);
        double highest = 0;
        for (int tick = 0; tick < 60; tick++)
        {
            body.Tick(Tick);
            highest = Math.Max(highest, body.Place.Z);
        }

        Assert.InRange(highest, stands - 15, stands + 15);
        Assert.InRange(body.Velocity.Length(), 0, 10);
    }

    [Fact]
    public void Feet_that_stand_do_not_creep()
    {
        ArcJointedBody body = new(TrainedShape.Frame, new ArcSurroundings(null, 0)) { Drives = s_drives };
        body.Reset(new Double3(0, 0, 300), Quaternion.Identity);
        Settle(90);
        Double3[] feet = [.. Enumerable.Range(0, body.Limbs.Length).Select(body.FootOf)];
        Double3 place = body.Place;

        // Something leans on it all the while.
        body.Pull = body.Pull with { X = 200 };
        Settle(300);
        Assert.All(Enumerable.Range(0, feet.Length), leg => AssertNear(feet[leg], body.FootOf(leg), 3));
        Assert.InRange((body.Place - place).Length(), 0, 30);
        return;

        void Settle(int ticks)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                body.Tick(Tick);
            }
        }
    }

    [Fact]
    public void One_whose_forces_get_out_of_hand_stands_again_where_it_was()
    {
        ArcJointedBody body = new(TrainedShape.Frame, new ArcSurroundings(null, 0)) { Drives = s_drives };
        Double3 place = new(100, 200, 500);
        body.Reset(place, Quaternion.Identity);
        foreach (double wrong in new[] { double.NaN, double.PositiveInfinity, 1e30 })
        {
            body.Velocity = new Double3(10, 0, 0);
            body.Twist = new Double3(wrong, 0, 0);
            body.Tick(Tick);
            Assert.Equal((place, default, default), (body.Place, body.Velocity, body.Spin));
        }

        body.Twist = default;
        body.Tick(Tick);
        Assert.InRange(body.Place.Z, 490, 500);
    }

    [Fact]
    public void Its_ways_of_walking_may_remember_another_number_of_points()
    {
        ArcTrainedRig rig = new(Profile, TrainedShape.Gaits(), new ArcWalkScratch(), null, null, 1);
        rig.Place(new Double3(500, 0, 30), 90);
        foreach (double speed in new double[] { 300, 2000, 300, 2000 })
        {
            Run(rig, 1, new ArcStrideOrder(new Double3(500, 5000, 30), speed, 5000, null));
        }

        Assert.InRange(rig.Location.Z, 30, 500);
    }

    [Fact]
    public void Its_joints_hold_and_without_strength_it_drops_to_the_ground()
    {
        ArcTrainedRig rig = new(Profile, TrainedShape.Gaits(), new ArcWalkScratch(), null, null, 1);
        rig.Place(new Double3(500, 0, 30), 90);
        Assert.InRange(rig.Ground.Z, 29, 31);
        double high = rig.Location.Z;
        Run(rig, 3, ArcStrideOrder.Stand());
        Assert.InRange(rig.Location.Z, high - 15, high + 15);
        Assert.False(rig.Still);
        Assert.InRange(Gap(rig), 0, 2);

        // Where nobody is near it stops altogether.
        Run(rig, 2, ArcStrideOrder.Stand() with { Rests = true });
        Assert.True(rig.Still);
        Assert.Equal((default, default), (rig.Velocity, rig.Spin));
        Assert.InRange(Double3.Dot(rig.Ahead, new Double3(0, 1, 0)), 0.99, 1);

        Run(rig, 3, ArcStrideOrder.Stand() with { Weak = true });
        Assert.False(rig.Still);
        Assert.InRange(rig.Location.Z, 30, high - 40);
        Assert.InRange(Gap(rig), 0, 2);
        Assert.All(rig.Poses, static pose => Assert.InRange(pose.Foot.Z, 10, 300));
    }

    [Fact]
    public void A_dead_one_comes_to_rest_and_stays_there()
    {
        ArcTrainedRig rig = new(Profile, TrainedShape.Gaits(), new ArcWalkScratch(), null, null, 1);
        double high = rig.Location.Z;
        int ticks = 0;
        while (!rig.AtRest)
        {
            rig.Fall(Tick);
            Assert.True(++ticks < 30 * 25, "it comes to rest");
        }

        Assert.InRange(rig.Location.Z, 30, high - 40);
        Double3 lies = rig.Location;
        rig.Fall(Tick);
        Assert.Equal((lies, default, default), (rig.Location, rig.Velocity, rig.Spin));
    }

    [Fact]
    public void A_dead_one_falls_on_when_what_it_lay_on_is_gone()
    {
        CollisionWorld ground = Ground((new Double3(2000, 2000, 50), 0), (new Double3(50, 50, 50), 0));
        ArcTrainedRig rig = new(Profile, TrainedShape.Gaits(), new ArcWalkScratch(), ground, null, 1);
        rig.Place(new Double3(300, 0, 0), 0);
        Assert.False(rig.DropFrom([0]));
        for (int tick = 0; tick < 30 * 25 && !rig.AtRest; tick++)
        {
            rig.Fall(Tick);
        }

        Assert.True(rig.AtRest);
        Assert.False(rig.DropFrom([]));
        Assert.True(rig.DropFrom([0]));
        Assert.False(rig.AtRest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(200)]
    public void On_a_slope_it_is_put_with_every_foot_above_the_ground(double yaw)
    {
        const double Slope = 30;
        ArcTrainedRig rig = new(Profile, TrainedShape.Gaits(), new ArcWalkScratch(), Ground((new Double3(5000, 5000, 50), Slope)), null, 1);
        rig.Place(default, yaw);
        Double3 up = ArcHoverMath.Rotate(ArcHoverMath.FromRotator(new Rotator(Slope, 0, 0)), ArcHoverMath.Up);
        double[] heights = [.. rig.Poses.Select(pose => Double3.Dot(pose.Foot, up))];
        Assert.InRange(heights.Min(), 0, 5);
    }

    [Fact]
    public void A_leg_that_breaks_off_no_longer_carries_it()
    {
        ArcTrainedRig rig = new(Profile, TrainedShape.Gaits(), new ArcWalkScratch(), null, null, 1);
        Run(rig, 1, ArcStrideOrder.Stand());
        int gone = rig.Legs[0].LowerPartId;
        rig.Break(part => part != gone);
        Run(rig, 2, ArcStrideOrder.Stand());

        Assert.Equal(0.75, rig.LegsLeft);
        Assert.False(rig.Stands(0));
        Assert.InRange(rig.Tilt, 5, 90);
    }

    [Fact]
    public void Thrown_into_the_air_it_lands_on_its_feet_where_it_was_thrown()
    {
        ArcTrainedRig rig = new(Profile, TrainedShape.Gaits(), new ArcWalkScratch(), null, null, 1);
        Run(rig, 1, ArcStrideOrder.Stand());
        const double Rise = 1;
        Double3 top = rig.Location + new Double3(0, 900, 600);
        Double3 velocity = ((top - rig.Location) * (1 / Rise)) + new Double3(0, 0, 0.5 * ArcJointedBody.Gravity * Rise);
        rig.Jump(new ArcJumpPlan(velocity, Rise, 3, top, top with { Z = 0 }));
        int ticks = 0;
        double highest = 0;
        while (rig.Airborne)
        {
            rig.Fly(Tick);
            highest = Math.Max(highest, rig.Location.Z);
            Assert.True(++ticks < 30 * 5, "it lands");
        }

        Assert.InRange(highest, top.Z - 100, top.Z + 100);
        Assert.InRange(rig.Location.Y, 850, 1250);
        Assert.InRange(Double3.Dot(rig.Ahead, new Double3(0, 1, 0)), 0.9, 1);
        Run(rig, 3, ArcStrideOrder.Stand());
        Assert.InRange(rig.Tilt, 0, 10);
    }

    [Fact]
    public void A_walk_for_another_body_is_not_used()
    {
        ArcTrainedWalk walk = TrainedShape.Walk(ArcTrainedGait.Walk);
        ArcTrainedStep[] steps = [.. new[] { ArcTrainedGait.Walk, ArcTrainedGait.Sprint, ArcTrainedGait.Stand }.Select(gait => Step(walk with { Gait = gait }))];

        Assert.NotNull(Of(steps));
        Assert.Null(Of(steps.Skip(1)));
        Assert.Null(Of([Step(walk with { Features = walk.Features + 1 }), .. steps.Skip(1)]));

        // One that learned to decide the friction of its feet has an action more for each.
        Assert.Null(Of([Step(walk with { Drives = walk.Drives with { Grip = new ArcWalkGrip(0, 10) } }), .. steps.Skip(1)]));

        // Game data of before it held what the parts weigh.
        Assert.Null(ArcTrainedGaits.Of(WalkerShape.Walker, steps));

        // One that never learned to sprint goes as fast as it can walk.
        Assert.Equal((500, double.PositiveInfinity), (Of(steps)!.WalkSpeed, Of(steps)!.MostSpeed));
        ArcTrainedGaits walks = Of([steps[0], steps[2]])!;
        Assert.Equal((500, 500), (walks.WalkSpeed, walks.MostSpeed));
        ArcTrainedRig rig = new(Profile, walks, new ArcWalkScratch(), null, null, 1);
        Run(rig, 1, new ArcStrideOrder(new Double3(5000, 0, 0), 900, 1e6, null));
        Assert.Equal(rig.LookAhead(100), rig.LookAhead(900));
        return;

        static ArcTrainedGaits? Of(IEnumerable<ArcTrainedStep> steps) => ArcTrainedGaits.Of(TrainedShape.Walker, steps);

        static ArcTrainedStep Step(ArcTrainedWalk walk) => new(walk, new ArcWalkNetwork(walk, new float[walk.WeightCount()]));
    }

    // Boxes with the middle of their top at the origin, each with its half extents and how steep it lies, in degrees.
    private static CollisionWorld Ground(params (Double3 Half, double Slope)[] boxes)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        foreach ((Double3 half, double slope) in boxes)
        {
            Quaternion turn = ArcHoverMath.FromRotator(new Rotator(slope, 0, 0));
            Double3 middle = ArcHoverMath.Rotate(turn, ArcHoverMath.Up) * -half.Z;
            int body = builder.AddBody(SyntheticMaps.Body($"/Game/Test/SM_Box{half.X}.SM_Box{half.X}", boxes: [SyntheticMaps.Box(half.ToVector3())]));
            builder.AddPlacement(body, cell, SyntheticMaps.At(middle.X, middle.Y, middle.Z, turn), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        }

        return new CollisionWorld(builder.Build());
    }

    // How far the ends of each joint are apart, at most.
    private static double Gap(ArcTrainedRig rig)
    {
        double most = 0;
        for (int leg = 0; leg < rig.Legs.Count; leg++)
        {
            ArcLegPose pose = rig.Poses[leg];
            ArcLimbFrame frame = TrainedShape.Frame.Limbs[leg];
            most = Math.Max(most, (rig.Location + ArcHoverMath.Rotate(rig.Turn, frame.Hip) - pose.Hip).Length());
            most = Math.Max(most, (pose.Hip + ArcHoverMath.Rotate(pose.Upper, frame.Knee) - pose.Knee).Length());
        }

        return most;
    }

    private static void Run(ArcTrainedRig rig, double seconds, ArcStrideOrder order)
    {
        for (int tick = 0; tick < seconds / Tick; tick++)
        {
            rig.Step(Tick, order);
        }
    }

    // The middle of all its mass, and how hard the whole turns about it.
    private static (Double3 Middle, Double3 Turning) Whole(ArcJointedBody body)
    {
        ArcMass[] masses = TrainedShape.Frame.Masses;
        Double3[] middles = [.. masses.Select((mass, part) => body.Places[part] + ArcHoverMath.Rotate(body.Turns[part], mass.Middle))];
        double all = masses.Sum(mass => mass.Mass);
        Double3 middle = masses.Select((mass, part) => middles[part] * (mass.Mass / all)).Aggregate((sum, part) => sum + part);
        Double3 turning = default;
        for (int part = 0; part < masses.Length; part++)
        {
            Double3 spin = ArcHoverMath.RotateInverse(body.Turns[part], body.SpinOf(part));
            turning += Double3.Cross(middles[part] - middle, body.SpeedAt(part, middles[part]) * masses[part].Mass) + ArcHoverMath.Rotate(body.Turns[part], masses[part].Inertia * spin);
        }

        return (middle, turning);
    }

    private static Double3 Speed(ArcJointedBody body)
    {
        ArcMass[] masses = TrainedShape.Frame.Masses;
        return masses.Select((mass, part) => body.SpeedAt(part, body.Places[part] + ArcHoverMath.Rotate(body.Turns[part], mass.Middle)) * (mass.Mass / masses.Sum(one => one.Mass)))
            .Aggregate((sum, part) => sum + part);
    }

    // How far a knee is folded, in radians.
    private static double FoldOf(ArcJointedBody body, int leg)
    {
        ArcLimbFrame frame = body.Limbs[leg].Frame;
        Quaternion upper = ArcHoverMath.Multiply(body.Turns[ArcWalkerFrame.UpperOf(leg)], frame.KneeAtUpper);
        Quaternion lower = ArcHoverMath.Multiply(body.Turns[ArcWalkerFrame.LowerOf(leg)], frame.KneeAtLower);
        return ArcLimb.Angles(ArcHoverMath.Multiply(ArcHoverMath.Inverse(upper), lower)).Twist;
    }

    // The network written out plainly.
    private static float[] Expected(ArcTrainedWalk walk, float[] weights, float[] points, float[] features)
    {
        int at = 0;
        float[][] seen = [.. points.Chunk(ArcTrainedWalk.PointValues)];
        foreach (int outputs in walk.PointLayers)
        {
            int from = at;
            seen = [.. seen.Select(point => { at = from; return Layer(point, outputs, cut: true); })];
        }

        float[] values = [.. Enumerable.Range(0, seen[0].Length).Select(value => seen.Max(point => point[value])), .. features];
        for (int layer = 0; layer < walk.Layers.Length; layer++)
        {
            values = Layer(values, walk.Layers[layer], cut: layer < walk.Layers.Length - 1);
        }

        return [.. values.Select(value => MathF.Tanh(Math.Clamp(value, -5, 5)))];

        float[] Layer(float[] read, int outputs, bool cut)
        {
            float[] given = new float[outputs];
            for (int output = 0; output < outputs; output++)
            {
                given[output] = weights[at + (read.Length * outputs) + output] + read.Select((value, input) => value * weights[at + (output * read.Length) + input]).Sum();
                given[output] = cut ? Math.Max(given[output], 0) : given[output];
            }

            at += (read.Length + 1) * outputs;
            return given;
        }
    }

    private static void AssertNear(Double3 expected, Double3 actual, double within) =>
        Assert.True((expected - actual).Length() <= within, $"{actual} is not within {within} of {expected}");
}
