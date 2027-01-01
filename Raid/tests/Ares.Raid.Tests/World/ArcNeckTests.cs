using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests.World;

/// <summary>The head of an ARC that physics moves, on a made-up one.</summary>
public sealed class ArcNeckTests
{
    private const int PivotPartId = 90;
    private const int HeadPartId = 91;
    private const double Tick = ArcWalking.StepSeconds;
    private const double HeadHeight = 60;

    private static readonly ArcJointSpring s_spring = new(500, 40, null);

    [Fact]
    public void Its_head_is_no_leg_and_needs_what_holds_it()
    {
        ArcWalkerFrame frame = ArcWalkerFrame.Of(Headed(s_spring))!;
        Assert.Equal((4, 11, PivotPartId, HeadPartId), (frame.Limbs.Length, frame.Bodies, frame.Neck!.Upper, frame.Neck.Lower));
        Assert.Equal(PivotPartId, frame.Parts[ArcWalkerFrame.UpperOf(4)]);

        // Game data of before it held that.
        Assert.Null(ArcWalkerFrame.Of(Headed(null)));
    }

    [Fact]
    public void Its_springs_turn_its_head_and_keep_it_level_over_a_body_that_leans()
    {
        ArcJointedBody body = Leaning(12);
        ArcNeck neck = new(body, body.Neck!);
        for (int tick = 0; tick < 60; tick++)
        {
            Quaternion level = neck.Level(Quaternion.Identity);
            neck.Turn(level, ArcHoverMath.Multiply(ArcHoverMath.FromRotator(new Rotator(0, 90, 0)), level));
            body.Tick(Tick);
        }

        Double3 up = ArcHoverMath.Rotate(neck.Head.Turn, ArcHoverMath.Up);
        Double3 looks = ArcHoverMath.Rotate(neck.Head.Turn, new Double3(1, 0, 0));
        Assert.InRange(ArcHoverMath.Angle(up, ArcHoverMath.Up), 0, 4);
        Assert.InRange(ArcHoverMath.Angle(looks, ArcHoverMath.Rotate(neck.Pivot, new Double3(0, 1, 0))), 0, 4);
        Assert.True(ArcHoverMath.Angle(ArcHoverMath.Rotate(body.Turn, ArcHoverMath.Up), ArcHoverMath.Up) > 4);

        // It stays on its body, and held it turns with it.
        Assert.InRange((neck.OnBody.Place - new Double3(0, 0, HeadHeight)).Length(), 0, 25);
        neck.Hold();
        Quaternion before = neck.OnBody.Turn;
        for (int tick = 0; tick < 60; tick++)
        {
            body.Tick(Tick);
        }

        Quaternion moved = ArcHoverMath.Multiply(ArcHoverMath.Inverse(before), neck.OnBody.Turn);
        Assert.InRange(ArcHoverMath.Angle(ArcHoverMath.Rotate(moved, ArcHoverMath.Up), ArcHoverMath.Up), 0, 3);
        Assert.InRange(ArcHoverMath.Angle(ArcHoverMath.Rotate(moved, new Double3(1, 0, 0)), new Double3(1, 0, 0)), 0, 3);
    }

    [Fact]
    public void A_leg_is_mirrored_as_the_game_data_says_and_where_it_does_not_on_the_left()
    {
        Assert.Equal([true, true, false, false], ArcWalkerFrame.Of(TrainedShape.Walker)!.Limbs.Select(static limb => limb.Mirrored));
        ArcWalker told = TrainedShape.Walker with
        {
            Bodies = [.. TrainedShape.Walker.Bodies.Select(static body => body.Joint is { } joint ? body with { Joint = joint with { Mirrored = false } } : body)],
        };
        Assert.DoesNotContain(ArcWalkerFrame.Of(told)!.Limbs, static limb => limb.Mirrored);
    }

    // The made-up ARC floats, so that only its springs turn anything.
    private static ArcJointedBody Leaning(double degrees)
    {
        ArcJointedBody body = new(ArcWalkerFrame.Of(Headed(s_spring))!, new ArcSurroundings(null, -1e6)) { Pull = default, Drives = new ArcJointDrives(120000, 35000, 7e6) };
        body.Reset(default, ArcHoverMath.FromRotator(new Rotator(degrees, 0, 0)));
        return body;
    }

    private static ArcWalker Headed(ArcJointSpring? spring)
    {
        ArcWalker walker = TrainedShape.Walker;
        ArcJointFrame middle = new(default, new Vector3D(1, 0, 0), new Vector3D(0, 1, 0));

        // The head turns about what is up.
        ArcJointFrame upright = new(default, new Vector3D(0, 0, 1), new Vector3D(1, 0, 0));
        Vector3D[] corners = [.. from x in new[] { -60.0, 60 } from y in new[] { -40.0, 40 } from z in new[] { -30.0, 30 } select new Vector3D(x, y, z)];
        return walker with
        {
            Bodies =
            [
                .. walker.Bodies,
                new ArcWalkerBody(PivotPartId, "Pivot", new ArcWalkerJoint(walker.Bodies[0].PartId, middle, middle, 180, 180, 180) { Spring = spring }, Quaternion.Identity, null) { Mass = 50, BallRadius = 200 },
                new ArcWalkerBody(HeadPartId, "Head", new ArcWalkerJoint(PivotPartId, upright, upright with { Location = new Vector3D(0, 0, HeadHeight) }, 0, 0, 180) { Spring = spring }, Quaternion.Identity, null)
                {
                    Mass = 100,
                },
            ],
            Shapes = [.. walker.Shapes, new ArcBodyShape(HeadPartId, HeadPartId, corners)],
        };
    }
}
