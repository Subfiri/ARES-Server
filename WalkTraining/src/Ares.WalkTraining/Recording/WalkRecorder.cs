using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;
using Ares.WalkTraining.Places;

namespace Ares.WalkTraining.Recording;

/// <summary>Lets an ARC walk over a place, told where to go as in a raid, and keeps every moment of it.</summary>
/// <param name="subject">The ARC.</param>
internal sealed class WalkRecorder(WalkSubject subject)
{
    // The time between two moments, in seconds: a step of a raid.
    private const double StepSeconds = ArcWalking.StepSeconds;

    // No two seeds start the same: so far beside the start, in centimetres, and turned so far aside, in degrees.
    private const double StartAside = 60;
    private const double StartTurned = 10;

    // It fell when it leans farther than this, or its body is lower over its feet than this share of its usual height, for so long in seconds.
    private const double FallenUp = 0.5;
    private const double FallenHeight = 0.3;
    private const double FallenSeconds = 1;

    // The corners of a lower leg that are this near to its foot, in centimetres, are its sole, and the ground is looked for from this far above it.
    private const double SoleReach = 40;
    private const double LookFrom = 200;
    private const double LookDown = 1000;

    // The corners of the sole of each leg, in the lower part's space.
    private readonly Double3[][] _soles =
    [
        .. subject.Frame.Limbs.Select((limb, index) => subject.Frame.Feelers.Where(feeler => feeler.Body == ArcWalkerFrame.LowerOf(index))
            .SelectMany(static feeler => feeler.Corners).Where(corner => (corner - limb.Foot).Length() < SoleReach).DefaultIfEmpty(limb.Foot).ToArray()),
    ];

    /// <summary>Whether an ARC lies, or is about to.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="turn">How its body is turned.</param>
    /// <param name="height">How high its body is over its lowest foot, in centimetres.</param>
    /// <returns>Whether it does.</returns>
    public static bool Lies(WalkSubject subject, Quaternion turn, double height) =>
        ArcHoverMath.Rotate(turn, ArcHoverMath.Up).Z < FallenUp || height < subject.Profile.Height * FallenHeight;

    /// <summary>Lets it walk once.</summary>
    /// <param name="candidate">How it walks.</param>
    /// <param name="place">Where.</param>
    /// <param name="seed">Seed of where it starts and of what is random about the way it walks. The same seed gives the same walk.</param>
    /// <returns>The walk.</returns>
    public WalkRecording Record(WalkCandidate candidate, WalkPlace place, int seed)
    {
        CollisionWorld? world = place.Ground();
        ArcSurroundings ground = new(world, 0);
        IArcRig rig = candidate.Make(subject, world, seed);
        int[] legs = [.. subject.Frame.Limbs.Select(limb => rig.Legs.Index().First(leg => leg.Item.LowerPartId == limb.Lower).Index)];
        Random random = new(seed);
        WalkGuide guide = new(subject, rig, ground, place, Within(StartAside), Within(StartAside), Within(StartTurned));
        List<WalkMoment> moments = [];
        int fallen = 0;
        int next = 0;
        bool arrived = false;
        int steps = (int)Math.Round(place.Seconds / StepSeconds);
        for (int step = 0; step < steps && !arrived && fallen * StepSeconds < FallenSeconds; step++)
        {
            if (next < place.Pushes.Count && step * StepSeconds >= place.Pushes[next].At)
            {
                // Only what physics moves can be pushed.
                (rig as ArcTrainedRig)?.Push(Double3.Cross(ArcHoverMath.Up, rig.Ahead) * place.Pushes[next].Right);
                next++;
            }

            (ArcStrideOrder order, double off) = guide.Next(subject.Profile.IdleSpeed);
            rig.Step(StepSeconds, order);
            WalkMoment moment = new(rig.Location, rig.Turn, rig.Velocity, rig.Spin, off, [.. legs.Select((leg, index) => Leg(ground, rig.Poses[leg], _soles[index]))]);
            moments.Add(moment);
            fallen = Lies(subject, rig.Turn, moment.Height) ? fallen + 1 : 0;
            arrived = place.Ends && guide.Arrived;
        }

        return new WalkRecording(StepSeconds, moments)
        {
            Fell = fallen * StepSeconds < FallenSeconds ? null : (moments.Count - fallen) * StepSeconds,
            Arrived = place.Ends ? arrived : null,
            Pushes = place.Pushes,
        };

        double Within(double most) => ((2 * random.NextDouble()) - 1) * most;
    }

    // How far the lowest corner of the sole is from the plane of the ground under the foot.
    private static WalkLeg Leg(ArcSurroundings ground, in ArcLegPose pose, Double3[] sole)
    {
        if (!ground.Look(pose.Foot with { Z = pose.Foot.Z + LookFrom }, new Double3(0, 0, -1), LookDown, out ArcSighting below))
        {
            return new WalkLeg(pose, LookDown);
        }

        Double3 under = pose.Foot with { Z = pose.Foot.Z + LookFrom - below.Distance };
        (Double3 knee, Quaternion lower, Double3 up) = (pose.Knee, pose.Lower, below.Normal);
        return new WalkLeg(pose, sole.Min(corner => Double3.Dot(knee + ArcHoverMath.Rotate(lower, corner) - under, up)));
    }
}
