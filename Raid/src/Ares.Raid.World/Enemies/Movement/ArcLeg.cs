using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>Where the two parts of a leg are, in the space the foot's place was given in.</summary>
/// <param name="Hip">Where the upper part starts.</param>
/// <param name="Upper">How the upper part is turned.</param>
/// <param name="Knee">Where the lower part starts.</param>
/// <param name="Lower">How the lower part is turned.</param>
/// <param name="Foot">Where the foot is: at the place asked for, or as near to it as the leg reaches.</param>
internal readonly record struct ArcLegPose(Double3 Hip, Quaternion Upper, Double3 Knee, Quaternion Lower, Double3 Foot);

/// <summary>
/// A leg of an upper part, which turns every way at the hip, and a lower one, which only bends at the knee. It works out how
/// both are turned from where the foot is: how far away that is gives the bend of the knee, and the knee stays on the side it is on at rest.
/// </summary>
internal sealed class ArcLeg
{
    // Below this length (centimetres) a direction means nothing.
    private const double Tiny = 1e-6;

    // A knee that turns no farther than this about its other axes, in degrees, only bends: that much play is left out.
    private const double KneePlay = 15;

    private readonly Double3 _hip;
    private readonly Double3 _knee;

    // The knee's axis, and the way from the knee to the foot and the lower part's turn when it is at rest, all in the upper part's space.
    private readonly Double3 _axis;
    private readonly Double3 _shin;
    private readonly Quaternion _lowerRest;

    // The upper part's turn at rest, in the body's space.
    private readonly Quaternion _upperRest;

    // The side of the way from the hip to the foot that the knee is on at rest, in the body's space.
    private readonly Double3 _outward;

    // The square of the distance from the hip to the foot is a constant, plus a wave over the bend with this height and peak.
    private readonly double _middle;
    private readonly double _wave;
    private readonly double _peak;
    private readonly double _leastBend;
    private readonly double _mostBend;

    // The least distance its foot can be from its hip.
    private readonly double _leastReach;

    /// <summary>A leg.</summary>
    /// <param name="upper">Its upper part, which hangs from the ARC's body.</param>
    /// <param name="lower">Its lower part.</param>
    /// <exception cref="GameDataException">The parts are not joined that way.</exception>
    public ArcLeg(ArcWalkerBody upper, ArcWalkerBody lower)
    {
        if (upper.Joint is not { } hip || lower is not { Joint: { } knee, Foot: { } foot } || knee.ParentPartId != upper.PartId || Hinge(knee) is not { } hinge)
        {
            throw new GameDataException($"{lower.Bone} is not the lower part of a leg that bends at the knee");
        }

        (UpperPartId, LowerPartId) = (upper.PartId, lower.PartId);
        (_hip, _knee, _axis) = (Double3.From(hip.Parent.Location), Double3.From(knee.Parent.Location), hinge.Axis);
        _lowerRest = ArcHoverMath.Normalize(lower.Rotation);
        _shin = ArcHoverMath.Rotate(_lowerRest, Double3.From(foot));

        double along = Double3.Dot(_knee, _axis) * Double3.Dot(_shin, _axis);
        double cosine = Double3.Dot(_knee, _shin) - along;
        double sine = Double3.Dot(_knee, Double3.Cross(_axis, _shin));
        _middle = _knee.LengthSquared() + _shin.LengthSquared() + (2 * along);
        (_wave, _peak) = (2 * Math.Sqrt((cosine * cosine) + (sine * sine)), Math.Atan2(sine, cosine));

        // How far the knee is bent at rest already, from its frames on both parts.
        Quaternion bend = ArcHoverMath.Multiply(ArcHoverMath.Multiply(ArcHoverMath.Inverse(Frame(knee.Parent)), _lowerRest), Frame(knee.Child));
        double rest = Math.IEEERemainder(2 * Math.Atan2(hinge.Pick(bend), bend.W), 2 * Math.PI);
        double limit = hinge.Limit * Math.PI / 180;
        (_leastBend, _mostBend) = (-limit - rest, limit - rest);

        (_leastReach, MostReach) = Reaches();

        _upperRest = ArcHoverMath.Normalize(upper.Rotation);
        Double3 way = ArcHoverMath.Rotate(_upperRest, _knee + _shin);
        Rest = _hip + way;
        _outward = Across(ArcHoverMath.Rotate(_upperRest, _knee), way.Normalized()).Normalized();
    }

    /// <summary>The upper part's number.</summary>
    public int UpperPartId { get; }

    /// <summary>The lower part's number.</summary>
    public int LowerPartId { get; }

    /// <summary>Where the foot is in the reference pose, in the body's space.</summary>
    public Double3 Rest { get; }

    /// <summary>The most distance its foot can be from its hip, in centimetres.</summary>
    public double MostReach { get; }

    /// <summary>Works out the leg's pose for a place of its foot.</summary>
    /// <param name="body">Where the ARC's body is.</param>
    /// <param name="turn">How the body is turned.</param>
    /// <param name="foot">Where the foot is to be, in the same space as the body.</param>
    /// <returns>The pose.</returns>
    public ArcLegPose Reach(Double3 body, Quaternion turn, Double3 foot)
    {
        Double3 way = ArcHoverMath.RotateInverse(turn, foot - body) - _hip;
        double bend = Bend(way.LengthSquared());
        Quaternion knee = About(_axis, bend);
        Double3 reach = _knee + ArcHoverMath.Rotate(knee, _shin);

        // The upper part turns so that the foot lies the way it is to, and the knee on the side of the line to it that it is on at rest.
        Double3 forward = way.LengthSquared() > Tiny ? way.Normalized() : ArcHoverMath.Up;
        Quaternion upper = ArcHoverMath.Multiply(ArcHoverMath.FromZx(Across(_outward, forward), forward), ArcHoverMath.Inverse(ArcHoverMath.FromZx(Across(_knee, reach.Normalized()), reach)));

        Quaternion upperTurn = ArcHoverMath.Normalize(ArcHoverMath.Multiply(turn, upper));
        Double3 hip = body + ArcHoverMath.Rotate(turn, _hip);
        return new ArcLegPose(hip, upperTurn, hip + ArcHoverMath.Rotate(upperTurn, _knee), ArcHoverMath.Normalize(ArcHoverMath.Multiply(ArcHoverMath.Multiply(upperTurn, knee), _lowerRest)),
            hip + ArcHoverMath.Rotate(upperTurn, reach));
    }

    /// <summary>Works out the pose of a leg without its lower part, which points at where it stands.</summary>
    /// <param name="body">Where the ARC's body is.</param>
    /// <param name="turn">How the body is turned.</param>
    /// <param name="place">What it points at, in the same space as the body.</param>
    /// <returns>The pose: the foot is at the end of the upper part.</returns>
    public ArcLegPose Aim(Double3 body, Quaternion turn, Double3 place)
    {
        Double3 way = ArcHoverMath.RotateInverse(turn, place - body) - _hip;
        Double3 forward = way.LengthSquared() > Tiny ? way.Normalized() : ArcHoverMath.Up;

        // The side of the knee that is up at rest stays up.
        Double3 side = Across(ArcHoverMath.RotateInverse(_upperRest, ArcHoverMath.Up), _knee.Normalized());
        Quaternion upper = ArcHoverMath.Multiply(ArcHoverMath.FromZx(Across(ArcHoverMath.Up, forward), forward), ArcHoverMath.Inverse(ArcHoverMath.FromZx(side, _knee)));
        Quaternion upperTurn = ArcHoverMath.Normalize(ArcHoverMath.Multiply(turn, upper));
        Double3 hip = body + ArcHoverMath.Rotate(turn, _hip);
        Double3 knee = hip + ArcHoverMath.Rotate(upperTurn, _knee);
        return new ArcLegPose(hip, upperTurn, knee, ArcHoverMath.Normalize(ArcHoverMath.Multiply(upperTurn, _lowerRest)), knee);
    }

    /// <summary>How far a foot is from where the leg can put it.</summary>
    /// <param name="body">The ARC's middle.</param>
    /// <param name="turn">How the ARC is turned.</param>
    /// <param name="foot">Where the foot is to be.</param>
    /// <returns>The distance, in centimetres; 0 within reach.</returns>
    public double Miss(Double3 body, Quaternion turn, Double3 foot)
    {
        double far = (foot - body - ArcHoverMath.Rotate(turn, _hip)).Length();
        return Math.Max(0, Math.Max(far - MostReach, _leastReach - far));
    }

    // The least and the most distance from the hip to the foot that the knee's limits allow.
    private (double Least, double Most) Reaches()
    {
        (double least, double most) = (double.PositiveInfinity, 0);
        for (int turn = -1; turn <= 1; turn++)
        {
            foreach (double bend in (double[])[_leastBend, _mostBend, _peak + (turn * 2 * Math.PI), _peak + (((2 * turn) + 1) * Math.PI)])
            {
                if (bend < _leastBend || bend > _mostBend)
                {
                    continue;
                }

                double far = Math.Sqrt(Math.Max(0, _middle + (_wave * Math.Cos(bend - _peak))));
                (least, most) = (Math.Min(least, far), Math.Max(most, far));
            }
        }

        return (least, most);
    }

    // The bend of the knee that puts the foot this far from the hip, the one of the two nearer to the leg at rest.
    private double Bend(double squared)
    {
        double off = Math.Acos(Math.Clamp((squared - _middle) / _wave, -1, 1));
        double first = Math.IEEERemainder(_peak + off, 2 * Math.PI);
        double second = Math.IEEERemainder(_peak - off, 2 * Math.PI);
        return Math.Clamp(Math.Abs(first) <= Math.Abs(second) ? first : second, _leastBend, _mostBend);
    }

    // The axis of a joint's upper end that it bends about, in the upper part's space, how far it does to either side, and what a
    // turn between its ends has about it; null for a joint that turns about more than one.
    private static (Double3 Axis, double Limit, Func<Quaternion, double> Pick)? Hinge(ArcWalkerJoint joint)
    {
        (Double3 first, Double3 second) = (Double3.From(joint.Parent.Primary).Normalized(), Double3.From(joint.Parent.Secondary).Normalized());
        double most = Math.Max(joint.Twist, Math.Max(joint.Swing1, joint.Swing2));
        if (most <= 0 || joint.Twist + joint.Swing1 + joint.Swing2 - most > KneePlay)
        {
            return null;
        }

        return joint.Twist.Equals(most) ? (first, most, static turn => turn.X)
            : joint.Swing2.Equals(most) ? (second, most, static turn => turn.Y)
            : (Double3.Cross(first, second), most, static turn => turn.Z);
    }

    // The part of a vector square to a direction.
    private static Double3 Across(Double3 vector, Double3 direction) => vector - (direction * Double3.Dot(vector, direction));

    private static Quaternion About(Double3 axis, double angle)
    {
        double sine = Math.Sin(angle / 2);
        return new Quaternion(axis.X * sine, axis.Y * sine, axis.Z * sine, Math.Cos(angle / 2));
    }

    private static Quaternion Frame(ArcJointFrame frame)
    {
        Double3 first = Double3.From(frame.Primary);
        return ArcHoverMath.FromZx(Double3.Cross(first, Double3.From(frame.Secondary)), first);
    }
}
