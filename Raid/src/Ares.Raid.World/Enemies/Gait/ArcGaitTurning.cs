using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>
/// Turns the body of a giant: to where it is to face, with the slope below it, into a change of its speed, along with its
/// steps and over the side its feet do not carry.
/// </summary>
/// <param name="gait">How it walks.</param>
internal sealed class ArcGaitTurning(ArcGait gait)
{
    // Weaker than this it does not turn itself.
    private const double LeastStrength = 1e-4;

    private readonly ArcGaitOrientation _orientation = gait.Orientation;

    // How it was to be turned, for how long it keeps to that, and whether it faced as it was told.
    private Quaternion _target = Quaternion.Identity;
    private double _lag;
    private bool _inside;

    // The velocity it leaned for, and how that changed.
    private Double3 _velocity;
    private Double3 _change;

    /// <summary>Forgets how it was turned.</summary>
    public void Clear() => (_target, _lag, _inside, _velocity, _change) = (Quaternion.Identity, 0, false, default, default);

    /// <summary>How its spin changes in a step.</summary>
    /// <param name="moment">How it moves.</param>
    /// <param name="stand">What carries it.</param>
    /// <param name="rhythm">Its steps.</param>
    /// <param name="wanted">The velocity it wants.</param>
    /// <param name="threshold">How far off what it is to face it may face, in degrees.</param>
    /// <param name="exactly">How it is to be turned whatever is below it, or null.</param>
    /// <returns>The change, in radians per second.</returns>
    public Double3 Turn(in ArcGaitMoment moment, in ArcGaitStand stand, ArcGaitCycle rhythm, Double3 wanted, double threshold, Quaternion? exactly)
    {
        double strength = Math.Max(_orientation.LeastStrength, stand.Balance.Support);
        if (strength < LeastStrength)
        {
            return default;
        }

        Quaternion target;
        if (exactly is { } turn)
        {
            (target, _inside, _lag) = (turn, true, 0);
        }
        else
        {
            target = ArcHoverMath.Multiply(Facing(moment, stand, wanted, threshold), rhythm.Sway(wanted.Length() * stand.Height.Comfort));
            Double3 tilt = stand.Balance.Tilt;
            if (Double3.Cross(ArcHoverMath.Rotate(target, ArcHoverMath.Up), tilt).Length() > 1e-4)
            {
                target = ArcHoverMath.Multiply(ArcHoverMath.FromZx(tilt, new Double3(1, 0, 0)), target);
            }

            strength *= stand.Height.Near(_orientation.LowShare, 1);
        }

        _target = target;
        Quaternion off = ArcHoverMath.Multiply(target, ArcHoverMath.Inverse(moment.Turn));
        Double3 axis = new Double3(off.X, off.Y, off.Z) * (off.W < 0 ? -1 : 1);
        double angle = 2 * Math.Atan2(axis.Length(), Math.Abs(off.W));
        Double3 change = (ArcHoverMath.SafeNormal(axis) * Math.Min(angle / _orientation.Settle, _orientation.MostSpeed)) - moment.Spin;
        double most = _orientation.MostSpeed * strength;
        double size = change.Length();
        return size > most ? change * (most / size) : change;
    }

    private Quaternion Facing(in ArcGaitMoment moment, in ArcGaitStand stand, Double3 wanted, double threshold)
    {
        if (_lag > 0)
        {
            _lag -= moment.Seconds;
            _inside = false;
            return _target;
        }

        Double3 up = ArcHoverMath.SafeNormal(ArcHoverMath.Up + ((stand.Up - ArcHoverMath.Up) * stand.Height.Near(1, _orientation.SlopeShare)));
        Double3 level = ArcHoverMath.SafeNormal(Along(moment.Facing, up));
        (Double3 facing, _) = Within(level, _orientation.MostPitch, moment.Facing);
        double off = threshold * _orientation.FacingShare;
        Double3 forward = ArcHoverMath.Rotate(moment.Turn, new Double3(1, 0, 0));
        (Double3 near, bool outside) = Within(facing, off, forward);
        bool turned = outside && _inside && Double3.Dot(ArcHoverMath.Rotate(_target, new Double3(1, 0, 0)), facing) < _orientation.LagCosine;
        _inside = !outside;
        if (turned)
        {
            _lag = _orientation.FacingLag;
            return _target;
        }

        Double3 above = Above(stand, forward);
        Double3 right = ArcHoverMath.SafeNormal(Double3.Cross(above, near));
        (Double3 ahead, _) = Within(facing, off, ArcHoverMath.SafeNormal(Double3.Cross(right, above)));
        return Lean(FromXz(ahead, above), moment.Velocity, wanted);
    }

    // The way up its body has on the slope below it.
    private Double3 Above(in ArcGaitStand stand, Double3 forward)
    {
        Rotator slope = ArcHoverMath.ToRotator(ArcHoverMath.FromZx(stand.Up, forward));
        double pitch = slope.Pitch * stand.Height.Near(1, FloatCurve.Evaluate(_orientation.Pitch, slope.Pitch, 0) * _orientation.SlopeShare);
        double roll = slope.Roll * stand.Height.Near(1, FloatCurve.Evaluate(_orientation.Roll, slope.Roll, 0) * _orientation.SlopeShare);
        return ArcHoverMath.Rotate(ArcHoverMath.FromRotator(new Rotator(pitch, slope.Yaw, roll)), ArcHoverMath.Up);
    }

    // It leans into a change of its speed. A steady change builds up, and a small one fades.
    private Quaternion Lean(Quaternion turn, Double3 velocity, Double3 wanted)
    {
        Double3 up = ArcHoverMath.Rotate(turn, ArcHoverMath.Up);
        Double3 biased = velocity + ((wanted - velocity) * _orientation.WantedShare);
        Double3 change = Along(biased - _velocity, up);
        _velocity = biased;
        double squared = change.LengthSquared();
        ArcGaitFilter filter = squared <= _orientation.LeastChange * _orientation.LeastChange ? _orientation.Steady
            : Double3.Dot(change, _change) > _orientation.Alignment && squared <= _change.LengthSquared() ? _orientation.Same
            : _orientation.Fresh;
        _change = (_change * filter.Keep) + (change * filter.Take);
        Double3 way = Along(_change, up);
        double size = way.Length();
        if (size < _orientation.LeanFrom)
        {
            return turn;
        }

        double share = Math.Clamp((size - _orientation.LeanFrom) / (_orientation.LeanTo - _orientation.LeanFrom), 0, 1);
        double angle = ArcHoverMath.Lerp(_orientation.LeastLean, _orientation.MostLean, share);
        Rotator lean = ArcHoverMath.ToRotator(ArcHoverMath.FromZx(up, way));
        Double3 leaning = ArcHoverMath.Rotate(ArcHoverMath.FromRotator(lean with { Pitch = lean.Pitch - angle }), ArcHoverMath.Up);
        Rotator leant = ArcHoverMath.ToRotator(ArcHoverMath.Multiply(ArcHoverMath.FindBetween(up, leaning), turn));
        return ArcHoverMath.FromRotator(leant with { Yaw = ArcHoverMath.ToRotator(turn).Yaw });
    }

    // A way turned as little as it takes to be at most some degrees off another one, and whether it had to be.
    private static (Double3 Way, bool Turned) Within(Double3 middle, double degrees, Double3 way)
    {
        double cosine = Double3.Dot(middle, way);
        if (degrees <= 1e-4)
        {
            return (middle, cosine < 0.99);
        }

        double most = degrees * Math.PI / 180;
        if (cosine > Math.Cos(most))
        {
            return (way, false);
        }

        Double3 axis = ArcHoverMath.SafeNormal(Double3.Cross(way, middle));
        double angle = Math.Acos(Math.Clamp(cosine, -1, 1)) - most;
        return (ArcHoverMath.RotateAngleAxis(way, angle * 180 / Math.PI, axis.LengthSquared() > 0 ? axis : ArcHoverMath.Up), true);
    }

    // The rotation that faces a way, with its up side as near to another as that allows.
    private static Quaternion FromXz(Double3 x, Double3 z)
    {
        Double3 right = ArcHoverMath.SafeNormal(Double3.Cross(z, x));
        return ArcHoverMath.FromZx(right.LengthSquared() > 0 ? Double3.Cross(x, right) : z, x);
    }

    private static Double3 Along(Double3 vector, Double3 up) => vector - (up * Double3.Dot(vector, up));
}
