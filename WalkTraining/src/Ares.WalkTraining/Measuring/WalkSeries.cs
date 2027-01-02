using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;
using Ares.WalkTraining.Recording;

namespace Ares.WalkTraining.Measuring;

/// <summary>A leg of a walk, moment after moment.</summary>
/// <param name="Name">What it is called.</param>
internal sealed record WalkLegSeries(string Name)
{
    /// <summary>Where the foot is, in centimetres.</summary>
    public required Double3[] Foot { get; init; }

    /// <summary>Where its hip is, in centimetres.</summary>
    public required Double3[] Hip { get; init; }

    /// <summary>How far the lowest corner of the foot is over the ground, in centimetres.</summary>
    public required double[] Sole { get; init; }

    /// <summary>How far ahead of the body the foot is, in centimetres.</summary>
    public required double[] Ahead { get; init; }

    /// <summary>How far each joint is turned, in degrees, in the order of <see cref="WalkSeries.Joints"/>.</summary>
    public required double[][] Angles { get; init; }
}

/// <summary>What the numbers about a walk are worked out from, moment after moment.</summary>
/// <param name="StepSeconds">The time between two moments.</param>
internal sealed record WalkSeries(double StepSeconds)
{
    /// <summary>The joints of a leg: the three ways its hip turns, and its knee.</summary>
    public static readonly string[] Joints = ["hip twist", "hip swing 1", "hip swing 2", "knee"];

    /// <summary>Where the body is, in centimetres.</summary>
    public required Double3[] Place { get; init; }

    /// <summary>How fast the body moves, in centimetres per second.</summary>
    public required Double3[] Velocity { get; init; }

    /// <summary>Where the body faces, level.</summary>
    public required Double3[] Heading { get; init; }

    /// <summary>How high the body is over its lowest foot, in centimetres.</summary>
    public required double[] Height { get; init; }

    /// <summary>How far the body looks up, in degrees.</summary>
    public required double[] Pitch { get; init; }

    /// <summary>How far the body leans to its right, in degrees.</summary>
    public required double[] Roll { get; init; }

    /// <summary>How fast the body turns about the vertical, in degrees per second.</summary>
    public required double[] YawRate { get; init; }

    /// <summary>How far it is off its way, in centimetres.</summary>
    public required double[] Off { get; init; }

    /// <summary>The energy of all its parts, as the height in centimetres that all of it would have to fall for that.</summary>
    public required double[] Energy { get; init; }

    /// <summary>The legs.</summary>
    public required WalkLegSeries[] Legs { get; init; }

    /// <summary>How many moments there are.</summary>
    public int Count => Place.Length;

    /// <summary>Works them out from a part of a recorded walk.</summary>
    /// <param name="recording">The walk.</param>
    /// <param name="frame">The body of the ARC.</param>
    /// <param name="from">The first moment.</param>
    /// <param name="to">The moment after the last one.</param>
    /// <returns>The series.</returns>
    public static WalkSeries Of(WalkRecording recording, ArcWalkerFrame frame, int from, int to)
    {
        WalkMoment[] moments = [.. recording.Moments.Skip(from).Take(to - from)];
        string[] names = NamesOf(frame);
        Double3[] headings = [.. moments.Select(static moment => ArcHoverMath.SafeNormal2D(Axis(moment, new Double3(1, 0, 0))))];
        return new WalkSeries(recording.StepSeconds)
        {
            Place = [.. moments.Select(static moment => moment.Place)],
            Velocity = [.. moments.Select(static moment => moment.Velocity)],
            Heading = headings,
            Height = [.. moments.Select(static moment => moment.Height)],
            Pitch = [.. moments.Select(static moment => Degrees(Math.Asin(Math.Clamp(Axis(moment, new Double3(1, 0, 0)).Z, -1, 1))))],
            Roll = [.. moments.Select(static moment => -Degrees(Math.Asin(Math.Clamp(Axis(moment, new Double3(0, 1, 0)).Z, -1, 1))))],
            YawRate = [.. moments.Select(static moment => Degrees(moment.Spin.Z))],
            Off = [.. moments.Select(static moment => moment.Off)],
            Energy = EnergyOf(moments, frame, recording.StepSeconds),
            Legs =
            [
                .. frame.Limbs.Select((limb, leg) =>
                {
                    double[][] angles = [.. moments.Select(moment => AnglesOf(moment.Turn, moment.Legs[leg].Pose, limb))];
                    return new WalkLegSeries(names[leg])
                    {
                        Foot = [.. moments.Select(moment => moment.Legs[leg].Pose.Foot)],
                        Hip = [.. moments.Select(moment => moment.Legs[leg].Pose.Hip)],
                        Sole = [.. moments.Select(moment => moment.Legs[leg].Sole)],
                        Ahead = [.. moments.Select((moment, index) => Double3.Dot(moment.Legs[leg].Pose.Foot - moment.Place, headings[index]))],
                        Angles = [.. Joints.Select((_, joint) => angles.Select(all => all[joint]).ToArray())],
                    };
                }),
            ],
        };
    }

    // What the legs of an ARC are called, by where they hang: front or back, left or right.
    private static string[] NamesOf(ArcWalkerFrame frame)
    {
        return [.. frame.Limbs.Select(Name)];

        string Name(ArcLimbFrame limb)
        {
            bool isLeft = limb.Hip.Y < 0;
            ArcLimbFrame[] side = [.. frame.Limbs.Where(other => other.Hip.Y < 0 == isLeft).OrderByDescending(static other => other.Hip.X)];
            int place = Array.IndexOf(side, limb);
            return $"{(place == 0 ? "front" : place == side.Length - 1 ? "back" : "middle")} {(isLeft ? "left" : "right")}";
        }
    }

    // How the joints of a leg are turned, in degrees: against the frames the joint has on both of its parts.
    private static double[] AnglesOf(Quaternion body, in ArcLegPose pose, ArcLimbFrame limb)
    {
        Quaternion hip = Between(body, limb.HipAtBody, pose.Upper, limb.HipAtUpper);
        Quaternion knee = Between(pose.Upper, limb.KneeAtUpper, pose.Lower, limb.KneeAtLower);
        (double twist, double swing1, double swing2) = ArcLimb.Angles(hip);
        return [Degrees(twist), Degrees(swing1), Degrees(swing2), Degrees(ArcLimb.Angles(knee).Twist)];

        static Quaternion Between(Quaternion first, Quaternion atFirst, Quaternion second, Quaternion atSecond) =>
            ArcHoverMath.Multiply(ArcHoverMath.Inverse(ArcHoverMath.Multiply(first, atFirst)), ArcHoverMath.Multiply(second, atSecond));
    }

    // The energy of height, speed and turning of every part together, by how the parts move from one moment to the next.
    private static double[] EnergyOf(WalkMoment[] moments, ArcWalkerFrame frame, double seconds)
    {
        double all = frame.Masses.Take(1 + (2 * frame.Limbs.Length)).Sum(static mass => mass.Mass);
        double[] energy = new double[moments.Length];
        for (int moment = 1; moment < moments.Length; moment++)
        {
            for (int body = 0; body <= 2 * frame.Limbs.Length; body++)
            {
                ArcMass mass = frame.Masses[body];
                (Double3 place, Quaternion turn) = PartOf(moments[moment], body);
                (Double3 placeBefore, Quaternion turnBefore) = PartOf(moments[moment - 1], body);
                Double3 middle = place + ArcHoverMath.Rotate(turn, mass.Middle);
                Double3 speed = (middle - placeBefore - ArcHoverMath.Rotate(turnBefore, mass.Middle)) * (1 / seconds);
                Quaternion turned = ArcHoverMath.Multiply(ArcHoverMath.Inverse(turnBefore), turn);
                Double3 spin = new Double3(turned.X, turned.Y, turned.Z) * (2 * Math.Sign(turned.W) / seconds);
                double moving = ((mass.Mass * speed.LengthSquared()) + Double3.Dot(spin, mass.Inertia * spin)) / 2;
                energy[moment] += ((mass.Mass * middle.Z) + (moving / ArcJointedBody.Gravity)) / all;
            }
        }

        if (moments.Length > 1)
        {
            energy[0] = energy[1];
        }

        return energy;
    }

    private static (Double3 Place, Quaternion Turn) PartOf(WalkMoment moment, int body)
    {
        if (body == 0)
        {
            return (moment.Place, moment.Turn);
        }

        ArcLegPose pose = moment.Legs[ArcWalkerFrame.LimbOf(body)].Pose;
        return ArcWalkerFrame.IsLower(body) ? (pose.Knee, pose.Lower) : (pose.Hip, pose.Upper);
    }

    private static Double3 Axis(WalkMoment moment, Double3 own) => ArcHoverMath.Rotate(moment.Turn, own);

    private static double Degrees(double radians) => radians * 180 / Math.PI;
}
