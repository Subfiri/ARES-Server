using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Vector3 = System.Numerics.Vector3;

namespace Ares.Raid.Tests.World;

/// <summary>How a giant walks on made-up ground, and what clients are told of its feet and its head.</summary>
public sealed class GiantWalkingTests
{
    private const double Step = 1.0 / 30;

    // The rock on its way: how far ahead, half its length along the way and its height, in centimetres.
    private const float RockAhead = 6000;
    private const float RockHalf = 1000;
    private const float RockHeight = 450;

    // How deep the hollow is that its feet stand around, in centimetres.
    private const double HollowDepth = 300;

    private static readonly ArcPerception s_calm = new(ArcAiState.Idle, 0, null, false, null, double.NegativeInfinity, null, false);

    private static ArcWalkingProfile Profile => (ArcWalkingProfile)ShippedContent.Value.ArcProfiles[Arcs.Queen].Movement!;

    [Fact]
    public void A_knee_with_a_little_play_to_the_sides_only_bends()
    {
        IReadOnlyList<ArcWalkerBody> bodies = GiantShape.Walker.Bodies;
        ArcLeg leg = new(bodies[2], bodies[3]);
        foreach (double back in (double[])[0, 200, 400])
        {
            Double3 foot = leg.Rest + new Double3(-back, 0, 50);

            ArcLegPose pose = leg.Reach(default, Quaternion.Identity, foot);

            Assert.InRange((pose.Foot - foot).Length(), 0, 0.1);
            Assert.Equal(GiantShape.UpperLength, (pose.Knee - pose.Hip).Length(), 6);
            Assert.Equal(GiantShape.LowerLength, (pose.Foot - pose.Knee).Length(), 6);
            Assert.True(pose.Knee.Z > pose.Hip.Z, "the knee points up");
        }

        // One that turns about two axes is no knee.
        Assert.Throws<GameDataException>(() => new ArcLeg(bodies[2], bodies[3] with { Joint = bodies[3].Joint! with { Swing1 = 60 } }));
    }

    [Fact]
    public void Its_ankles_stay_above_the_ground_its_feet_stand_on()
    {
        ArcWalking walker = Giant();
        ArcPerception heard = new(ArcAiState.Alert, 7, null, false, new Vector3D(12000, 3000, 0), 0, null, false);
        int stood = 0;
        for (int step = 1; step < 30 * 40; step++)
        {
            walker.Advance(step * Step, heard, false);
            for (int leg = 0; leg < walker.Stride.Legs.Count; leg++)
            {
                if (!walker.Stride.Stands(leg))
                {
                    continue;
                }

                stood++;
                Assert.InRange(walker.Stride.Poses[leg].Foot.Z, Profile.AnkleHeight - 25, Profile.AnkleHeight + 25);
            }

            Assert.True(Enumerable.Range(0, 6).Count(walker.Stride.Stands) >= 3, "it stands on three feet at least");
        }

        Assert.True(walker.Pose.Location.X > 4000);
        Assert.InRange(walker.Pose.Location.Z, Profile.Height - 30, Profile.Height + 30);
        Assert.True(stood > 1000);
    }

    [Fact]
    public void Where_its_ways_lead_over_high_steps_it_climbs_over_a_rock()
    {
        CollisionWorld world = Rock();
        ArcWalking walker = new(Profile, GiantShape.Walker, new Vector3D(0, 0, Profile.Height), 0, world, new HighSteps(), null, 1);
        ArcPerception heard = new(ArcAiState.Alert, 7, null, false, new Vector3D(14000, 0, 0), 0, null, false);
        (double highest, int onTop) = (0, 0);
        for (int step = 1; step < 30 * 90; step++)
        {
            walker.Advance(step * Step, heard, false);
            Double3 body = walker.Stride.Location;
            double below = Math.Abs(body.X - RockAhead) <= RockHalf ? RockHeight : 0;
            highest = Math.Max(highest, body.Z);
            Assert.True(body.Z - below > Profile.Belly / 3, $"its belly is {body.Z - below:f0} cm above the ground at {body.X:f0}");
            for (int leg = 0; leg < walker.Stride.Legs.Count; leg++)
            {
                Double3 foot = walker.Stride.Poses[leg].Foot;
                if (walker.Stride.Stands(leg) && foot.Z > RockHeight)
                {
                    onTop++;
                }
            }
        }

        Assert.True(walker.Pose.Location.X > 10000, $"it got to {walker.Pose.Location}");
        Assert.True(highest > RockHeight + (Profile.Belly / 2));
        Assert.True(onTop > 30, "it never stood on the rock");
    }

    [Fact]
    public void Clients_are_told_where_its_feet_are_and_where_its_knees_point()
    {
        ArcWalking walker = Giant();

        (ArcFeet feet, ArcStepCycle cycle) = walker.Steps!.Value;

        Assert.Equal(6, feet.Feet.Count);
        Assert.Equal(0, cycle.Phase);
        Assert.True(cycle.Seconds > 0);

        // The front right one comes first, then the front left one.
        Assert.True(feet.Feet[0].Location is { X: > 1000, Y: > 0 });
        Assert.True(feet.Feet[1].Location is { X: > 1000, Y: < 0 });
        Double3 body = Double3.From(walker.Pose.Location);
        for (int index = 0; index < 6; index++)
        {
            ArcFoot foot = feet.Feet[index];
            int leg = Enumerable.Range(0, 6).First(leg => walker.Stride.Legs[leg].LowerPartId == QueenArc.Class.Feet!.LowerLegs[index]);
            ArcLegPose pose = walker.Stride.Poses[leg];
            Assert.True(foot is { Standing: true, Destroyed: false, ForcedStart: ArcFoot.NoTime });
            Assert.Equal(0, foot.Foothold.Z, 6);
            Assert.Equal(Profile.AnkleHeight, foot.Location.Z, 3);

            // The body is not turned, so its space only starts elsewhere.
            Double3 bend = Double3.From(foot.Bend) + body - ((pose.Hip + pose.Foot) * 0.5);
            Assert.Equal(ArcFeet.BendDistance, bend.Length(), 3);
            Assert.Equal(0, Double3.Dot(bend.Normalized(), (pose.Foot - pose.Hip).Normalized()), 6);
            Assert.True(Double3.Dot(bend, pose.Knee - pose.Hip) > 0, "the knee is on that side");
        }
    }

    [Fact]
    public void Its_head_tilts_with_the_body_and_is_sent_in_the_bodys_space()
    {
        ArcHead head = new(Profile.Head!, GiantShape.Walker, 0);
        Quaternion body = ArcHoverMath.FromRotator(new Rotator(10, 40, 5));
        for (int step = 0; step < 300; step++)
        {
            head.Turn(70, Step);
        }

        (Double3 place, Quaternion turn) = head.OnBody(body);

        Assert.InRange((place - Double3.From(GiantShape.Head)).Length(), 0, 1e-6);
        Rotator turned = ArcHoverMath.ToRotator(turn);
        Assert.Equal((0, 30, 0), (Math.Round(turned.Pitch, 3), Math.Round(turned.Yaw, 3), Math.Round(turned.Roll, 3)));

        ArcPartPose sent = Assert.Single(ArcPartPoses.FromValue(PendulumCodec.Default.Value(ArcPartPoses.DescriptorId, Giant().PartPoses([]).Values())).Parts);
        Assert.Equal((QueenArc.HeadPartId, ArcPartPose.InBody), (sent.PartId, sent.State));
    }

    [Fact]
    public void Without_a_route_it_wanders_about_and_rests_between()
    {
        ArcWalking walker = Giant(GiantShape.Choosing());
        ArcWalking same = Giant(GiantShape.Choosing());
        (double farthest, double walked, int rested) = (0, 0, 0);
        Vector3D before = walker.Pose.Location;
        for (int step = 1; step < 30 * 60 * 10; step++)
        {
            walker.Advance(step * Step, s_calm, false);
            same.Advance(step * Step, s_calm, false);
            Vector3D at = walker.Pose.Location;
            (walked, before) = (walked + ArcRoutes.Distance(at, before), at);
            farthest = Math.Max(farthest, double.Hypot(at.X, at.Y));
            rested += walker.Wants ? 0 : 1;
        }

        Assert.InRange(farthest, GiantShape.Around / 2, GiantShape.Around + 500);
        Assert.InRange(walked, Profile.IdleSpeed * 60 * 5, Profile.IdleSpeed * 60 * 10 * 1.1);
        Assert.InRange(rested * Step, GiantShape.Rest, 60 * 5);
        Assert.Equal(walker.Pose, same.Pose);

        // With no player near it is to stand, so that it can sleep.
        walker.Settles = true;
        for (int step = 30 * 60 * 10; step < (30 * 60 * 10) + (30 * 15); step++)
        {
            walker.Advance(step * Step, s_calm, false);
        }

        Assert.True(walker.Settled);
    }

    [Fact]
    public void It_walks_on_without_a_leg_and_the_armour_on_a_leg_is_where_the_leg_is()
    {
        ArcWalking walker = Giant();
        Double3 hip = walker.Stride.Poses[0].Hip;
        Double3 knee = walker.Stride.Poses[0].Knee;
        Assert.InRange((Double3.From(walker.PartLocation(GiantShape.UpperArmour)!.Value) - hip).Length(), 250, 350);
        Assert.InRange((Double3.From(walker.PartLocation(GiantShape.LowerArmour)!.Value) - knee).Length(), 250, 350);

        walker.Broke(part => part is not (GiantShape.LowerLeg or GiantShape.LowerArmour), part => part == GiantShape.LowerLeg);
        ArcPerception heard = new(ArcAiState.Alert, 7, null, false, new Vector3D(12000, 0, 0), 0, null, false);
        for (int step = 1; step < 30 * 30; step++)
        {
            walker.Advance(step * Step, heard, false);
        }

        // The front left foot is the second one it sends.
        ArcFeet feet = walker.Steps!.Value.Feet;
        Assert.Equal([1], Enumerable.Range(0, 6).Where(foot => feet.Feet[foot].Destroyed));
        Assert.False(feet.Feet[1].Standing);
        Assert.True(walker.Pose.Location.X > 2500);
        Assert.InRange(walker.PartLocation(GiantShape.LowerLeg)!.Value.Z, 0, 200);

        // Clients are told where the leg lies; the armour went along with it.
        Assert.Equal([QueenArc.HeadPartId, GiantShape.LowerLeg], Sent(walker).Select(part => part.PartId));
        Assert.InRange(ArcRoutes.Distance(walker.PartLocation(GiantShape.LowerLeg)!.Value, walker.PartLocation(GiantShape.LowerArmour)!.Value), 250, 350);
    }

    [Fact]
    public void Without_legs_it_lies_on_the_ground_below_it_even_in_a_hollow_its_feet_stood_around()
    {
        ArcWalking walker = new(Profile, GiantShape.Walker, new Vector3D(0, 0, Profile.Height), 0, Hollow(), null, null, 1) { Settles = true };
        Pass(1, 60);
        Assert.InRange(walker.Pose.Location.Z, Profile.Height - 30, Profile.Height + 30);

        walker.Stride.Break(_ => false);

        Pass(60, 60 + (30 * 10));
        Assert.InRange(walker.Pose.Location.Z, Profile.Belly - HollowDepth - 5, Profile.Belly - HollowDepth + 5);
        Assert.InRange(walker.Stride.Velocity.Length(), 0, 1);
        Assert.True(walker.Stride.Still);
        return;

        void Pass(int from, int to)
        {
            for (int step = from; step < to; step++)
            {
                walker.Advance(step * Step, s_calm, false);
            }
        }
    }

    [Fact]
    public void Armour_that_breaks_falls_off_its_leg_and_clients_are_told_where_it_lies()
    {
        ArcWalking walker = Giant();
        Vector3D before = walker.PartLocation(GiantShape.LowerArmour)!.Value;
        walker.Broke(part => part != GiantShape.LowerArmour, part => part == GiantShape.LowerArmour);
        ArcPartPose off = Sent(walker)[^1];
        Assert.Equal((GiantShape.LowerArmour, ArcPartPose.OnBody), (off.PartId, off.State));
        Assert.InRange(ArcRoutes.Distance(before, off.Location), 0, 5);

        ArcPerception heard = new(ArcAiState.Alert, 7, null, false, new Vector3D(12000, 0, 0), 0, null, false);
        for (int step = 1; step < 30 * 20; step++)
        {
            walker.Advance(step * Step, heard, false);
        }

        // It lies on the ground where it fell, and the leg walks on.
        ArcPartPose lies = Sent(walker)[^1];
        Assert.InRange(lies.Location.Z, 0, 100);
        Assert.InRange(ArcRoutes.Distance(before, lies.Location), 0, 1000);
        Assert.True(walker.Pose.Location.X > 1500);
        Assert.All(walker.Steps!.Value.Feet.Feet, foot => Assert.False(foot.Destroyed));

        // Searched empty, it is gone.
        Assert.Equal(ArcPartPose.Gone, walker.PartPoses([GiantShape.LowerArmour]).Parts[^1].State);
    }

    [Fact]
    public void A_raids_queen_shows_where_her_armour_and_then_the_leg_it_was_on_fell()
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false);
        yard.Run(1);
        Assert.Equal(GiantShape.LowerArmour, yard.Arcs.Break(yard.Arc, "29"));
        yard.Run(3);
        ArcPartPose lies = Assert.Single(Shown(), part => part.PartId == GiantShape.LowerArmour);
        Assert.InRange(lies.Location.Z, WalkerYard.FloorHeight, WalkerYard.FloorHeight + 100);

        Assert.Equal(GiantShape.LowerLeg, yard.Arcs.Break(yard.Arc, "24"));
        yard.Run(3);
        Assert.Equal([QueenArc.HeadPartId, GiantShape.LowerArmour, GiantShape.LowerLeg], Shown().Select(part => part.PartId));

        return;

        IReadOnlyList<ArcPartPose> Shown() => ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[QueenArc.PartPosesSlot].Value).Parts;
    }

    [Fact]
    public void Armour_that_breaks_on_a_leg_that_fell_before_it_is_shown_too()
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false);
        yard.Run(1);
        Assert.Equal(GiantShape.LowerLeg, yard.Arcs.Break(yard.Arc, "24"));
        yard.Run(3);
        Assert.DoesNotContain(Shown(), part => part.PartId == GiantShape.LowerArmour);

        Assert.Equal(GiantShape.LowerArmour, yard.Arcs.Break(yard.Arc, "29"));
        yard.Run(3);
        ArcPartPose lies = Assert.Single(Shown(), part => part.PartId == GiantShape.LowerArmour);
        Assert.InRange(lies.Location.Z, WalkerYard.FloorHeight, WalkerYard.FloorHeight + 100);

        return;

        IReadOnlyList<ArcPartPose> Shown() => ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[QueenArc.PartPosesSlot].Value).Parts;
    }

    [Fact]
    public void A_large_part_nothing_is_found_in_falls_from_where_it_sat_turned_as_it_was()
    {
        Quaternion turn = ArcHoverMath.FromRotator(new Rotator(40, 120, 10));
        ArcWalking walker = Giant(WithCover(turn));
        Vector3D before = walker.PartLocation(GiantShape.KneeCover)!.Value;
        Assert.Equal([QueenArc.HeadPartId], Sent(walker).Select(part => part.PartId));

        walker.Broke(part => part != GiantShape.KneeCover, part => part == GiantShape.KneeCover);
        ArcPartPose off = Sent(walker)[^1];
        Assert.Equal((GiantShape.KneeCover, ArcPartPose.OnBody), (off.PartId, off.State));
        Assert.InRange(ArcRoutes.Distance(before, off.Location), 0, 1);

        // It turned with the upper part of its leg since the reference pose.
        ArcWalkerBody upper = GiantShape.Walker.Bodies.Single(body => body.PartId == GiantShape.UpperLeg);
        Quaternion expected = ArcHoverMath.Multiply(walker.Stride.Poses[0].Upper, ArcHoverMath.Multiply(ArcHoverMath.Inverse(upper.Rotation), turn));
        (double x, double y, double z, double w) = PendulumRotations.Components(off.Rotation, ArcPartPoses.RotationField);
        Assert.Equal(1, Math.Abs((x * expected.X) + (y * expected.Y) + (z * expected.Z) + (w * expected.W)), 0.001);

        for (int step = 1; step < 30 * 5; step++)
        {
            walker.Advance(step * Step, s_calm, false);
        }

        Assert.InRange(Sent(walker)[^1].Location.Z, 0, 100);
        Assert.True(walker.Lies(GiantShape.KneeCover));
        Assert.False(walker.Lies(GiantShape.UpperArmour));
    }

    [Fact]
    public void A_large_part_nothing_is_found_in_stays_on_the_wreck()
    {
        ArcWalking walker = Giant(WithCover(Quaternion.Identity));
        walker.Broke(_ => false, _ => true);
        int[] sent = [.. Sent(walker).Select(part => part.PartId)];
        Assert.Contains(GiantShape.UpperArmour, sent);
        Assert.DoesNotContain(GiantShape.KneeCover, sent);
    }

    [Theory]
    [InlineData("LowerLeg_01_Insides_01_L_03", 52)]
    [InlineData("Head_01_Armor_03_R_01", 1)]
    public void A_raids_matriarch_loses_her_covers_and_shots_at_one_on_the_ground_do_nothing(string bone, int below)
    {
        WalkerYard yard = new(Arcs.Matriarch, shutIn: false);
        ArcHealth health = yard.Arcs.Health(yard.Arc)!;
        int part = health.Model.Parts.Single(each => each.Bone == bone).PartId;
        if (TestGameData.Data.ArcWalkers.ByClass[Arcs.Matriarch.Class.Class].Carried.All(carried => carried.PartId != part))
        {
            Assert.Skip("The game data was extracted before it had the large parts of walkers");
        }

        yard.Run(1);
        Assert.Equal(part, yard.Arcs.Break(yard.Arc, bone));
        Assert.Contains(Shown(), pose => pose.PartId == part);

        // Shots on their way still count for what it sat on.
        double before = health.Health[below];
        Shoot(bone);
        Assert.True(health.Health[below] < before);

        yard.Run(5);
        Assert.InRange(Shown().Single(pose => pose.PartId == part).Location.Z, WalkerYard.FloorHeight, WalkerYard.FloorHeight + 100);
        double[] left = [.. health.Health];
        Shoot(bone);
        Assert.Equal(left, health.Health);

        // What was under the cover of the knee takes damage.
        const string WeakPoint = "LowerLeg_01_Weakpoint_01_L_03";
        int weak = health.Model.Parts.Single(each => each.Bone == WeakPoint).PartId;
        Shoot(WeakPoint);
        Assert.True(health.Health[weak] < left[weak]);

        return;

        void Shoot(string at) => yard.Arcs.Shoot(yard.Arc, at, ArcDamageSamples.FerroI, 3000, yard.Pose.Location, 7);

        IReadOnlyList<ArcPartPose> Shown() => ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[Arcs.Matriarch.PartPosesSlot!.Value].Value).Parts;
    }

    // The giant with a large part on the upper part of its front left leg, turned this way in the reference pose.
    private static ArcWalker WithCover(Quaternion turn)
    {
        ArcWalkerPart armour = GiantShape.Walker.Carried.Single(part => part.PartId == GiantShape.UpperArmour);
        return GiantShape.Walker with { Carried = [.. GiantShape.Walker.Carried, armour with { PartId = GiantShape.KneeCover, Rotation = turn, Empty = true }] };
    }

    /// <summary>Clients show a core that came loose only where they are told it is.</summary>
    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void The_core_of_a_dead_giant_stays_in_her_head_and_comes_down_with_her_and_her_head_plates(string name)
    {
        ArcClass type = Arcs.Find(name)!;
        WalkerYard yard = new(type, shutIn: false);
        int[] plates = [.. TestGameData.Data.ArcWalkers.ByClass[type.Class.Class].Carried.Where(part => part is { Empty: true, BodyPartId: QueenArc.HeadPartId }).Select(part => part.PartId)];
        yard.Run(1);
        Assert.DoesNotContain(Shown(), part => part.PartId is QueenArc.FramePartId or QueenArc.CorePartId);
        Vector3D inside = Inside();

        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(10);
        Assert.True(yard.Arcs.WreckAtRest(yard.Arc));
        Assert.InRange(ArcRoutes.Distance(inside, Inside()), 0, 5);
        Assert.InRange(ArcRoutes.Distance(yard.Arcs.WreckLocation(yard.Arc, 0), Place(QueenArc.CorePartId)), 0, 2);
        Assert.InRange(ArcRoutes.Distance(yard.Pose.Location, Place(QueenArc.FramePartId)), 0, 2);
        Assert.DoesNotContain(Shown(), part => plates.Contains(part.PartId));
        return;

        IReadOnlyList<ArcPartPose> Shown() => ArcPartPoses.FromValue(yard.Arcs.State(yard.Arc)[QueenArc.PartPosesSlot].Value).Parts;

        Vector3D Place(int id)
        {
            ArcPartPose part = Assert.Single(Shown(), part => part.PartId == id);
            Assert.Equal(ArcPartPose.OnBody, part.State);
            return part.Location;
        }

        // Where the core is from the middle of her body, in the directions of that, which sways while she lives.
        Vector3D Inside()
        {
            ArcPose body = yard.Pose;
            Rotator turned = new(body.Pitch * 180 / Math.PI, body.Yaw * 180 / Math.PI, body.Roll * 180 / Math.PI);
            return ArcHoverMath.RotateInverse(ArcHoverMath.FromRotator(turned), Double3.From(yard.Arcs.PartPlace(yard.Arc, QueenArc.CorePartId)) - Double3.From(body.Location)).ToVector3D();
        }
    }

    // Level ground with a flat rock across the way along X.
    private static CollisionWorld Rock()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        PlacementFlags solid = CollisionChannelMask.Of(GameCollisionChannels.Minion);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(30000, 30000, 10))])), cell, SyntheticMaps.At(0, 0, -10), solid);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Rock.SM_Rock", boxes: [SyntheticMaps.Box(new Vector3(RockHalf, 2500, RockHeight / 2))])), cell,
            SyntheticMaps.At(RockAhead, 0, RockHeight / 2), solid);
        return new CollisionWorld(builder.Build());
    }

    // Level ground with a hollow along X between where the feet of its left and its right side stand.
    private static CollisionWorld Hollow()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        PlacementFlags solid = CollisionChannelMask.Of(GameCollisionChannels.Minion);
        int block = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Block.SM_Block", boxes: [SyntheticMaps.Box(new Vector3(30000, 10000, 500))]));
        builder.AddPlacement(block, cell, SyntheticMaps.At(0, -10500, -500), solid);
        builder.AddPlacement(block, cell, SyntheticMaps.At(0, 10500, -500), solid);
        builder.AddPlacement(block, cell, SyntheticMaps.At(0, 0, -500 - HollowDepth), solid);
        return new CollisionWorld(builder.Build());
    }

    // Ground that leads straight on, over steps as high as those on the giants' own.
    private sealed class HighSteps : IGroundPaths
    {
        public double StepHeight => 980;

        public IReadOnlyList<Vector3D> Find(Vector3D from, Vector3D to) => [to];

        public Vector3D? Nearest(Vector3D point, double maxDistance) => point;

        public Vector3D? Start(Vector3D near, IReadOnlyList<Vector3D> places, double maxDistance) => near;

        public GroundSpot? Spot(Vector3D point, double maxDistance, int? piece) => new GroundSpot(point with { Z = Math.Abs(point.X - RockAhead) <= RockHalf ? RockHeight : 0 }, 0);
    }

    // The part poses clients read.
    private static IReadOnlyList<ArcPartPose> Sent(ArcWalking walker) =>
        ArcPartPoses.FromValue(PendulumCodec.Default.Value(ArcPartPoses.DescriptorId, walker.PartPoses([]).Values())).Parts;

    // On level ground, facing along X.
    private static ArcWalking Giant(ArcWalker? walker = null) => new(Profile, walker ?? GiantShape.Walker, new Vector3D(0, 0, Profile.Height), 0, null, null, null, 1) { LowerLegs = QueenArc.Class.Feet!.LowerLegs };
}
