using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// A long part, such as one of a leg, that falls by itself: a ball at each of its ends slides over what it hits, and the
/// two stay as far apart as the part is long, until it lies still.
/// </summary>
internal sealed class ArcFallingLimb
{
    /// <summary>How thick a part of a leg or a piece of armor is (the radius of the balls at its ends), in centimetres.</summary>
    public const double LimbThickness = 15;

    // It lies still once it touched something slower than this (cm/s) for this long (seconds), or fell for the last time.
    private const double RestSpeed = 20;
    private const double RestSeconds = 0.5;
    private const double MostSeconds = 20;

    // How fast its speed dies down while it touches something, per second.
    private const double Drag = 3;

    private readonly CollisionWorld? _collision;
    private readonly double _floor;
    private readonly double _thickness;
    private readonly double _length;
    private End _start;
    private End _end;
    private double _fallen;
    private double _resting;

    /// <summary>Lets a part fall.</summary>
    /// <param name="start">Where it starts: the part's place.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="turn">How it is turned.</param>
    /// <param name="velocity">How fast it moves, in centimetres per second.</param>
    /// <param name="collision">The map's collision, or null for level ground.</param>
    /// <param name="floor">How high that level ground is.</param>
    /// <param name="thickness">How thick it is, in centimetres.</param>
    public ArcFallingLimb(Double3 start, Double3 end, Quaternion turn, Double3 velocity, CollisionWorld? collision, double floor, double thickness = LimbThickness)
    {
        (_collision, _floor, Turn, _thickness) = (collision, floor, turn, thickness);
        (_start, _end) = (new End(start, velocity), new End(end, velocity));
        _length = (end - start).Length();
    }

    /// <summary>Where it starts.</summary>
    public Double3 Location => _start.At;

    /// <summary>Halfway between its ends.</summary>
    public Double3 Middle => (_start.At + _end.At) * 0.5;

    /// <summary>How it is turned.</summary>
    public Quaternion Turn { get; private set; }

    /// <summary>Whether it lies still.</summary>
    public bool AtRest => _resting >= RestSeconds || _fallen >= MostSeconds;

    /// <summary>Lets it fall again, when it lies still and lay on placed bodies that are gone.</summary>
    /// <param name="gone">The bodies, by index in the map's placements.</param>
    /// <returns>Whether it falls.</returns>
    public bool DropFrom(IReadOnlyList<int> gone)
    {
        if (!AtRest || !ArcSliding.LayOn(_collision, gone, _start.At, _end.At, _thickness))
        {
            return false;
        }

        (_fallen, _resting) = (0, 0);
        return true;
    }

    /// <summary>Moves it on.</summary>
    /// <param name="seconds">For how long.</param>
    public void Step(double seconds)
    {
        if (AtRest)
        {
            return;
        }

        _fallen += seconds;
        (Double3 from, Double3 to) = (_start.At, _end.At);
        (End start, End end) = (Fall(_start, seconds), Fall(_end, seconds));

        // The ends come back to the part's length, each by half of what is wrong.
        Double3 way = end.At - start.At;
        double length = way.Length();
        Double3 off = length > 0 ? way * ((length - _length) / length / 2) : default;
        _start = Held(start with { At = start.At + off }, from, seconds);
        _end = Held(end with { At = end.At - off }, to, seconds);
        Turn = ArcHoverMath.Normalize(ArcHoverMath.Multiply(Between((to - from).Normalized(), (_end.At - _start.At).Normalized()), Turn));

        bool slow = Math.Max(_start.Velocity.Length(), _end.Velocity.Length()) < RestSpeed;
        _resting = slow && (_start.Touches || _end.Touches) ? _resting + seconds : 0;
    }

    private End Fall(End end, double seconds)
    {
        Double3 velocity = end.Velocity + (ArcHoverMath.Up * (ArcHoverTuning.GravityZ * seconds));
        Double3 at = end.At;
        bool touches = ArcSliding.Move(_collision, _thickness, ref at, velocity * seconds, ref velocity);
        if (_collision is null && at.Z < _floor + _thickness)
        {
            (at, velocity, touches) = (at with { Z = _floor + _thickness }, ArcSliding.Rub(velocity, ArcHoverMath.Up), true);
        }

        return new End(at, velocity) { Touches = touches };
    }

    // An end's speed is what it really moved, and never more than what it had.
    private static End Held(End end, Double3 before, double seconds)
    {
        Double3 moved = (end.At - before) * (1 / seconds);
        double most = Math.Max(end.Velocity.Length(), RestSpeed / 2);
        double speed = moved.Length();
        Double3 velocity = speed > most ? moved * (most / speed) : moved;
        return end with { Velocity = end.Touches ? velocity * (1 - (Drag * seconds)) : velocity };
    }

    // The shortest turn from one direction to another.
    private static Quaternion Between(Double3 from, Double3 to)
    {
        Double3 axis = Double3.Cross(from, to);
        return ArcHoverMath.Normalize(new Quaternion(axis.X, axis.Y, axis.Z, 1 + Double3.Dot(from, to)));
    }

    private readonly record struct End(Double3 At, Double3 Velocity)
    {
        public bool Touches { get; init; }
    }
}
