using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>
/// A made-up four-legged ARC of boxes that physics can move, and ways of walking for it whose networks always ask for the
/// same: with no action every joint is as it is at rest, so it stands.
/// </summary>
internal static class TrainedShape
{
    private const double BodyMass = 300;
    private const double UpperMass = 100;
    private const double LowerMass = 80;
    private const int Actions = 22;

    public static ArcWalker Walker { get; } = Heavy();

    public static ArcWalkerFrame Frame { get; } = ArcWalkerFrame.Of(Walker)!;

    /// <summary>Ways of walking that always decide the same.</summary>
    /// <param name="actions">What they decide, before it is cut; 0 for the actions that are not here.</param>
    /// <returns>The ways.</returns>
    public static ArcTrainedGaits Gaits(params float[] actions) =>
        ArcTrainedGaits.Of(Walker, [Step(ArcTrainedGait.Walk, actions), Step(ArcTrainedGait.Sprint, actions), Step(ArcTrainedGait.Stand, actions)])!;

    /// <summary>A way of walking for the made-up ARC.</summary>
    /// <param name="gait">When it walks this way.</param>
    /// <returns>The way.</returns>
    public static ArcTrainedWalk Walk(ArcTrainedGait gait)
    {
        ArcTrainedWalk walk = new($"INF_{gait}", LeaperArc.Class.Class.Class, gait, false, [4, 8], [8, Actions], 1, 700, 15, new ArcWalkAhead(600, 800, null),
            [
                new ArcMotionSense(1300, 500, 50, true, -3), new ArcTouchSense(), new ArcPaceSense(500, true, false), new ArcStuckSense(200, 5, 50), new ArcTurnStuckSense(30, 2, 20, 10),
                new ArcBehaviorSense([ArcBehaviorSense.Turning, ArcBehaviorSense.Standing]), new ArcGoalSense(4, 1, true, true), new ArcDriveSense(), new ArcActionSense(),
            ],
            new ArcWalkSight(gait == ArcTrainedGait.Sprint ? 20 : 30, 3, 2000, 4, 0, [new ArcWalkCone(default, default, -180, 180, 90, 170)]), new ArcWalkDrives(120000, 35000, 7e6, 1.3, true, 0.13, 8000));
        return walk with { Features = ArcWalkSenses.Count(walk, Frame.Limbs.Length) };
    }

    private static ArcTrainedStep Step(ArcTrainedGait gait, float[] actions)
    {
        // Every weight is 0, so the numbers the last layer adds are what comes out.
        ArcTrainedWalk walk = Walk(gait);
        float[] weights = new float[walk.WeightCount()];
        actions.CopyTo(weights, weights.Length - Actions);
        return new ArcTrainedStep(walk, new ArcWalkNetwork(walk, weights));
    }

    private static ArcWalker Heavy()
    {
        ArcWalker shape = WalkerShape.Walker;
        List<ArcWalkerBody> bodies = [];
        List<ArcBodyShape> boxes = [];
        foreach (ArcWalkerBody body in shape.Bodies)
        {
            bool lower = body.Foot is not null;
            (double mass, Vector3D low, Vector3D high) = body.Joint is null ? (BodyMass, new Vector3D(-80, -50, -40), new Vector3D(80, 50, 40))
                : lower ? (LowerMass, new Vector3D(0, -10, -10), new Vector3D(WalkerShape.LowerLength, 10, 10))
                : (UpperMass, new Vector3D(0, -15, -15), new Vector3D(WalkerShape.UpperLength, 15, 15));
            bodies.Add(body with { Mass = mass, Joint = body.Joint is { } joint && !lower ? AtRest(joint, body.Rotation) : body.Joint });
            boxes.Add(new ArcBodyShape(body.PartId, body.PartId, Box(low, high)));
        }

        return shape with { Bodies = bodies, Shapes = boxes };
    }

    // The same hip, its frame on the body turned as the leg is at rest: that is then the middle of how far it turns.
    private static ArcWalkerJoint AtRest(ArcWalkerJoint hip, Quaternion rest) => hip with
    {
        Parent = hip.Parent with
        {
            Primary = ArcHoverMath.Rotate(rest, Double3.From(hip.Child.Primary)).ToVector3D(),
            Secondary = ArcHoverMath.Rotate(rest, Double3.From(hip.Child.Secondary)).ToVector3D(),
        },
    };

    private static Vector3D[] Box(Vector3D low, Vector3D high) =>
        [.. from x in new[] { low.X, high.X } from y in new[] { low.Y, high.Y } from z in new[] { low.Z, high.Z } select new Vector3D(x, y, z)];
}
