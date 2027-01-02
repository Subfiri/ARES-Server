using System.Numerics;
using Ares.Raid.World.Collision;
using Quaternion = Ares.Structs.Core.Geometry.Quaternion;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>What the joints of the ARC do: hold its parts together, turn them to where the drives want them and stop them at their limits.</summary>
internal sealed partial class ArcJointedBody
{
    // The most pushes a joint has: three drives, two limits and five that hold it.
    private const int MostJointPushes = 10;

    private readonly Joint[] _joints;
    private int _jointCount;

    /// <summary>What the drives of a leg did during the last tick.</summary>
    /// <param name="limb">The leg.</param>
    /// <returns>How hard they pulled all together (kg·cm²/s), and the work they did on the leg (kg·cm²/s²): below 0 when they braked it.</returns>
    public (double Pull, double Work) Effort(int limb)
    {
        (double pull, double work) = (0, 0);
        foreach (ref readonly Joint joint in _joints.AsSpan(0, _jointCount))
        {
            if (ArcWalkerFrame.LimbOf(joint.Second) != limb)
            {
                continue;
            }

            (Vector3 first, Vector3 second) = (_motions[joint.First].Around, _motions[joint.Second].Around);
            foreach (ref readonly ArcPush push in _pushes.AsSpan(joint.From, joint.Count))
            {
                // Only a drive has an end to what it gives: limits push one way, and what holds the parts together never gives in.
                if (push.Most is not (> 0 and < float.PositiveInfinity))
                {
                    continue;
                }

                pull += Math.Abs(push.Strength) * push.SecondArm.Length();
                work += push.Strength * (Vector3.Dot(push.SecondArm, second) - Vector3.Dot(push.FirstArm, first));
            }
        }

        return (pull, work);
    }

    // Every sweep goes from leg to leg, each from its foot up, and then to the head: the joint that pushes last is off by the least.
    private void AddJoints(double seconds)
    {
        (_jointCount, _pushCount) = (0, 0);
        for (int index = 0; index < _chains.Length; index++)
        {
            ArcLimb limb = _chains[index];
            if (limb.HasLower)
            {
                AddKnee(limb, index, seconds);
            }

            if (limb.HasUpper)
            {
                AddHip(limb, index, seconds);
            }
        }
    }

    private void AddHip(ArcLimb limb, int index, double seconds)
    {
        ArcLimbFrame frame = limb.Frame;
        int upper = ArcWalkerFrame.UpperOf(index);
        Quaternion parent = ArcHoverMath.Multiply(_turns[0], frame.HipAtBody);
        Quaternion child = ArcHoverMath.Multiply(_turns[upper], frame.HipAtUpper);
        int from = _pushCount;

        // The swings have one limit together, an ellipse.
        (double twist, double swing1, double swing2) = ArcLimb.Angles(ArcHoverMath.Multiply(ArcHoverMath.Inverse(parent), child));
        double share1 = swing1 / frame.Swing1;
        double share2 = swing2 / frame.Swing2;
        double share = Math.Sqrt((share1 * share1) + (share2 * share2));
        if (share > 1)
        {
            Double3 outward = ArcHoverMath.Rotate(parent, new Double3(0, share2 / frame.Swing2, share1 / frame.Swing1).Normalized());
            AddLimit(0, upper, outward, (1 - (1 / share)) * Math.Sqrt((swing1 * swing1) + (swing2 * swing2)), seconds);
        }

        AddTwistLimit(0, upper, ArcHoverMath.Rotate(child, new Double3(1, 0, 0)), twist, frame.Twist, seconds);

        ArcJointDrives drives = frame.Springs?.Hip ?? Drives;
        Quaternion wanted = ArcHoverMath.Multiply(parent, limb.HipTarget);
        Quaternion off = Shorter(ArcHoverMath.Multiply(ArcHoverMath.Inverse(wanted), child));
        for (int axis = 0; axis < 3; axis++)
        {
            (Double3 way, double by) = drives.Stiffness > 0 ? (TurnOf(wanted, off, axis), Part(off, axis)) : (Axis(axis), 0);
            AddDrive(drives, 0, upper, way, -by, seconds);
        }

        Hold(0, upper, parent, PlaceOf(0, frame.Hip), default, seconds);
        _joints[_jointCount++] = new Joint(0, upper, from, _pushCount - from);
    }

    private void AddKnee(ArcLimb limb, int index, double seconds)
    {
        ArcLimbFrame frame = limb.Frame;
        (int upper, int lower) = (ArcWalkerFrame.UpperOf(index), ArcWalkerFrame.LowerOf(index));
        Quaternion parent = ArcHoverMath.Multiply(_turns[upper], frame.KneeAtUpper);
        Quaternion child = ArcHoverMath.Multiply(_turns[lower], frame.KneeAtLower);
        Quaternion turn = Shorter(ArcHoverMath.Multiply(ArcHoverMath.Inverse(parent), child));
        Double3 hinge = ArcHoverMath.Rotate(child, new Double3(1, 0, 0));
        int from = _pushCount;

        double fold = Math.IEEERemainder(2 * Math.Atan2(turn.X, turn.W), 2 * Math.PI);
        AddDrive(frame.Springs?.Knee ?? Drives, upper, lower, hinge, 2 * Math.Sin(Math.IEEERemainder(limb.KneeTarget - fold, 2 * Math.PI) / 2), seconds);
        AddTwistLimit(upper, lower, hinge, fold, frame.Fold, seconds);
        Hold(upper, lower, parent, PlaceOf(upper, frame.Knee), turn, seconds);
        _joints[_jointCount++] = new Joint(upper, lower, from, _pushCount - from);
    }

    /// <summary>
    /// Holds two parts together at a point, and for a knee two of the three ways they could turn. The pushes of a joint are made
    /// independent of each other, so that one of them does not undo what another has done.
    /// </summary>
    private void Hold(int first, int second, Quaternion frame, Double3 hinge, Quaternion knee, double seconds)
    {
        int from = _pushCount;
        Double3 end = _places[second];
        Double3 gap = end - hinge;
        for (int axis = 0; axis < 3; axis++)
        {
            Double3 way = ArcHoverMath.Rotate(frame, Axis(axis));
            ref ArcPush push = ref Add(first, second, way, Double3.Cross(hinge - _middles[first], way), Double3.Cross(end - _middles[second], way));
            push.Wanted = (float)(-Double3.Dot(way, gap) / seconds);
        }

        if (ArcWalkerFrame.IsLower(second))
        {
            for (int axis = 1; axis < 3; axis++)
            {
                Double3 way = TurnOf(frame, knee, axis);
                Add(first, second, default, way, way).Wanted = (float)(-Part(knee, axis) / seconds);
            }
        }

        float ease = _ease[first] + _ease[second];
        Span<ArcPush> pushes = _pushes.AsSpan(from, _pushCount - from);
        for (int index = 0; index < pushes.Length; index++)
        {
            ref ArcPush push = ref pushes[index];
            foreach (ref readonly ArcPush before in pushes[..index])
            {
                // How much of this push the one before already gives.
                float shared = before.Brake * ((ease * Vector3.Dot(push.Way, before.Way)) + Vector3.Dot(push.FirstArm, before.FirstTurn) + Vector3.Dot(push.SecondArm, before.SecondTurn));
                push.Way -= before.Way * shared;
                push.FirstArm -= before.FirstArm * shared;
                push.SecondArm -= before.SecondArm * shared;
                push.FirstTurn -= before.FirstTurn * shared;
                push.SecondTurn -= before.SecondTurn * shared;
                push.Wanted -= before.Wanted * shared;
            }

            push.Brake = 1 / EaseOf(push, ease);
            push.Kept = 1;
        }

        foreach (ref ArcPush push in pushes)
        {
            push.Wanted *= push.Brake;
        }
    }

    // A drive is a spring that counts with the speeds at the end of the tick, so that a stiff one does not shake.
    private void AddDrive(in ArcJointDrives drives, int first, int second, Double3 way, double error, double seconds)
    {
        ref ArcPush push = ref Add(first, second, default, way, way);
        double brake = seconds * ((seconds * drives.Stiffness) + drives.Damping);
        double give = 1 / (1 + brake);
        double weight = give / EaseOf(push, 0);
        push.Wanted = push.Settled = (float)(weight * seconds * drives.Stiffness * error);
        push.Brake = (float)(weight * brake);
        push.Kept = (float)(1 - give);
        push.Least = (float)-drives.MostForce;
        push.Most = (float)drives.MostForce;
    }

    private void AddTwistLimit(int first, int second, Double3 axis, double twist, double most, double seconds)
    {
        if (Math.Abs(twist) > most)
        {
            AddLimit(first, second, axis * Math.Sign(twist), Math.Abs(twist) - most, seconds);
        }
    }

    // Stops a joint that is turned too far around an axis. It only ever pushes back.
    private void AddLimit(int first, int second, Double3 way, double over, double seconds)
    {
        ref ArcPush push = ref Add(first, second, default, way, way);
        double mass = (_frame.Masses[first].Mass + _frame.Masses[second].Mass) / 2;
        double brake = seconds * mass * ((seconds * ArcJointDrives.LimitStiffness) + ArcJointDrives.LimitDamping);
        double give = 1 / (1 + (brake * EaseOf(push, 0)));
        push.Wanted = push.Settled = (float)(-give * seconds * mass * ArcJointDrives.LimitStiffness * over);
        push.Brake = (float)(give * brake);
        push.Kept = (float)(1 - give);
        push.Most = 0;
    }

    private ref ArcPush Add(int first, int second, Double3 way, Double3 firstArm, Double3 secondArm)
    {
        ref ArcPush push = ref _pushes[_pushCount++];
        push = new ArcPush
        {
            Way = way.ToVector3(),
            FirstArm = firstArm.ToVector3(),
            SecondArm = secondArm.ToVector3(),
            FirstTurn = (_turnEase[first] * firstArm).ToVector3(),
            SecondTurn = (_turnEase[second] * secondArm).ToVector3(),
            Least = float.NegativeInfinity,
            Most = float.PositiveInfinity,
        };
        return ref push;
    }

    // How much speed along its line a push of one gives.
    private static float EaseOf(in ArcPush push, float ease) =>
        (ease * push.Way.LengthSquared()) + Vector3.Dot(push.FirstArm, push.FirstTurn) + Vector3.Dot(push.SecondArm, push.SecondTurn);

    /// <summary>
    /// The turning, in the world, that changes one value of the rotation between two frames the most: for a small rotation half
    /// a turn about that axis of the first frame.
    /// </summary>
    private static Double3 TurnOf(Quaternion first, Quaternion between, int axis)
    {
        Double3 unit = Axis(axis);
        return ArcHoverMath.Rotate(first, ((unit * between.W) + Double3.Cross(new Double3(between.X, between.Y, between.Z), unit)) * 0.5);
    }

    private static Double3 Axis(int axis) => axis switch { 0 => new Double3(1, 0, 0), 1 => new Double3(0, 1, 0), _ => new Double3(0, 0, 1) };

    private static double Part(Quaternion turn, int axis) => axis switch { 0 => turn.X, 1 => turn.Y, _ => turn.Z };

    // The same rotation the short way around.
    private static Quaternion Shorter(Quaternion turn) => turn.W < 0 ? new Quaternion(-turn.X, -turn.Y, -turn.Z, -turn.W) : turn;

    private void Solve(in Joint joint, bool settle)
    {
        ref ArcMotion first = ref _motions[joint.First];
        ref ArcMotion second = ref _motions[joint.Second];
        (Vector3 firstAlong, Vector3 firstAround, Vector3 secondAlong, Vector3 secondAround) = (first.Along, first.Around, second.Along, second.Around);
        (float firstEase, float secondEase) = (_ease[joint.First], _ease[joint.Second]);
        foreach (ref ArcPush push in _pushes.AsSpan(joint.From, joint.Count))
        {
            float speed = Vector3.Dot(push.Way, secondAlong - firstAlong) + Vector3.Dot(push.SecondArm, secondAround) - Vector3.Dot(push.FirstArm, firstAround);
            float strength = Math.Min(Math.Max((push.Kept * push.Strength) + push.Wanted - (push.Brake * speed), push.Least), push.Most);
            float more = strength - push.Strength;
            push.Strength = strength;
            firstAlong -= push.Way * (more * firstEase);
            firstAround -= push.FirstTurn * more;
            secondAlong += push.Way * (more * secondEase);
            secondAround += push.SecondTurn * more;
            if (settle)
            {
                push.Wanted = push.Settled;
            }
        }

        (first.Along, first.Around, second.Along, second.Around) = (firstAlong, firstAround, secondAlong, secondAround);
    }

    /// <summary>The pushes of a joint between two parts.</summary>
    private readonly record struct Joint(int First, int Second, int From, int Count);
}
