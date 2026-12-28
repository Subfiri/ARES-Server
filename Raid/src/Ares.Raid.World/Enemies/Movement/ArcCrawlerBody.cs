using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Game.Collision;
using Quaternion = Ares.Structs.Core.Geometry.Quaternion;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>What a crawling ARC's body does (<see cref="ArcCrawlerBody"/>).</summary>
internal enum ArcCrawlerStance
{
    /// <summary>It walks or stands on the ground.</summary>
    Walking,

    /// <summary>It climbs straight up to its perch.</summary>
    Climbing,

    /// <summary>It hangs on its perch.</summary>
    Perched,

    /// <summary>It is in the air.</summary>
    Flying,

    /// <summary>It holds on to a player, who carries it.</summary>
    Held,
}

/// <summary>A place under a ceiling.</summary>
/// <param name="Ground">The ground below it.</param>
/// <param name="Ceiling">The point on the ceiling.</param>
/// <param name="Normal">The way the ceiling faces.</param>
internal readonly record struct ArcPerch(Double3 Ground, Double3 Ceiling, Double3 Normal);

/// <summary>
/// The body of a crawling ARC, moved a step at a time: it walks along the ground it stands on and turns with its slope,
/// climbs a straight line to a ceiling, flies on a ballistic path until it lands on ground it can walk on, or is carried by
/// the player it holds on to. One that hovers (<see cref="ArcCrawlingProfile.Hovers"/>) springs back to its height after a
/// step or a fall, and walks upright or tilts (<see cref="ArcHoverTilt"/>). It does not decide where to go.
/// </summary>
/// <param name="profile">How it moves.</param>
/// <param name="collision">The map's collision, or null for a level plane without obstacles.</param>
internal sealed class ArcCrawlerBody(ArcCrawlingProfile profile, CollisionWorld? collision)
{
    private const CollisionChannel Channel = GameCollisionChannels.Minion;

    // Nearer than this to where it goes it is there, in centimetres.
    private const double Reached = 5;

    // It looks for the ground from this far above it at least, in centimetres.
    private const double LeastRise = 10;

    // The least share of a move that has to be left along a wall for it to slide on.
    private const double LeastSlide = 0.1;

    // How far into another wall such a slide may go, in centimetres.
    private const double SlideInto = 0.1;

    // The share of its speed into a wall it bounces off with.
    private const double Bounce = 0.2;

    // Longest it flies, in seconds: then it fell out of the map.
    private const double MostFlight = 10;

    // How fast its body turns with the slope of the ground, in degrees per second.
    private const double SlopeRate = 360;

    // The share of the way to its height a hovering body makes good per second, how far below it counts as sunk and how near as there (centimetres).
    private const double HoverRate = 8;
    private const double HoverSlack = 5;
    private const double HoverSettled = 0.01;

    // A hovering body that leans is there when this near, in degrees.
    private const double LeanSettled = 0.02;

    // How far below the place it spawns at the ground may be, in centimetres: some spawners hang metres above it.
    private const double PlaceDepth = 2000;

    // The gait it shows on its perch, in centimetres per second.
    private const double PerchedGait = 400;

    private readonly double _leastFloor = Math.Cos(profile.MaxSlope * Math.PI / 180);
    private Double3 _foot;

    // The normal of the ground it stands on.
    private Double3 _slope = ArcHoverMath.Up;
    private double _speed;
    private double _gait;
    private double _flown;
    private double _plane;

    /// <summary>What it does.</summary>
    public ArcCrawlerStance Stance { get; private set; }

    /// <summary>Its middle.</summary>
    public Double3 At { get; private set; }

    /// <summary>Its up, away from the surface it clings to.</summary>
    public Double3 Up { get; private set; } = ArcHoverMath.Up;

    /// <summary>Where it faces, square to <see cref="Up"/>.</summary>
    public Double3 Ahead { get; private set; } = new(1, 0, 0);

    /// <summary>Its velocity, in centimetres per second.</summary>
    public Double3 Velocity { get; private set; }

    /// <summary>Its angular velocity about the world axes, in radians per second.</summary>
    public Double3 Spin { get; private set; }

    /// <summary>What its thrusters leave of its speed and its turns.</summary>
    public ArcCrawlingMultipliers Drive { get; set; } = ArcCrawlingMultipliers.Unbroken;

    /// <summary>How it tilts while it hovers, or null for one that does not.</summary>
    public ArcHoverTilt? Tilt { get; } = profile.Tilt is { } tilts ? new ArcHoverTilt(tilts, profile.Height, (point, depth) => Under(collision, point, depth)?.Point) : null;

    // The perch it climbs to or hangs on.
    private ArcPerch? Perch { get; set; }

    /// <summary>Whether something stopped it on its latest step on the ground.</summary>
    public bool Blocked { get; private set; }

    /// <summary>Whether it hovers well below its height and pushes up again.</summary>
    public bool Sinks { get; private set; }

    /// <summary>Whether it fell out of the map.</summary>
    public bool Lost => _flown > MostFlight;

    /// <summary>Whether it stands still on the ground.</summary>
    public bool Stands => Stance == ArcCrawlerStance.Walking && _speed <= 0;

    /// <summary>The point on the ground it stands on, or below its middle in the air.</summary>
    public Double3 Foot => Stance == ArcCrawlerStance.Walking ? _foot : At - (ArcHoverMath.Up * profile.Height);

    /// <summary>How it is turned.</summary>
    public Quaternion Turn => ArcHoverMath.FromZx(Up, Ahead);

    /// <summary>The way into the surface it clings to, as long as its gait's top speed.</summary>
    public Double3 Pull => Up * -_gait;

    /// <summary>Puts it on the ground below a place.</summary>
    /// <param name="place">The place of its middle.</param>
    /// <param name="yaw">Where it faces, in radians.</param>
    public void Place(Double3 place, double yaw)
    {
        _plane = place.Z - profile.Height;
        double rise = Math.Max(profile.StepHeight, LeastRise);
        Double3? floor = Floor(place with { Z = place.Z + rise }, rise + profile.Height + PlaceDepth, out Double3 normal);
        _foot = floor ?? place with { Z = place.Z - profile.Height };
        _slope = floor is null ? ArcHoverMath.Up : normal;
        (Up, Ahead) = (profile.Hovers ? ArcHoverMath.Up : _slope, new Double3(Math.Cos(yaw), Math.Sin(yaw), 0));
        Ahead = Square(Ahead);
        (At, _plane) = (_foot + (Up * profile.Height), _foot.Z);
        if (Tilt is null)
        {
            return;
        }

        Tilted(Tilt.Place(_foot, _slope, Ahead));
        At = Hovering(Tilt);
    }

    /// <summary>Walks for a step, or slows down and stands.</summary>
    /// <param name="step">The step, in seconds.</param>
    /// <param name="goal">Where to, on the ground, or null to stop.</param>
    /// <param name="top">Its top speed there, in centimetres per second.</param>
    /// <param name="remaining">How far the whole way still is, in centimetres, so that it slows down at its end.</param>
    public void Walk(double step, Double3? goal, double top, double remaining)
    {
        Blocked = false;
        Quaternion before = Turn;
        Double3 way = goal is { } to ? (to - _foot) with { Z = 0 } : default;
        double distance = way.Length();
        double wanted = 0;
        if (goal is not null && distance > Reached)
        {
            _gait = top;
            Face(way, step);
            Double3 level = ArcHoverMath.SafeNormal2D(Ahead);
            double facing = Math.Max(0, Double3.Dot(level, way * (1 / distance)));
            wanted = Math.Min(top * Drive.Speed * facing, Math.Sqrt(2 * profile.Acceleration * Math.Max(remaining, 0)));
        }

        // It brakes as hard without its thrusters.
        double change = profile.Acceleration * step;
        _speed = wanted > _speed ? Math.Min(wanted, _speed + (change * Drive.Speed)) : Math.Max(wanted, _speed - change);
        double gone = goal is null ? _speed * step : Math.Min(_speed * step, distance);
        Velocity = default;
        if (gone > 0)
        {
            Move(ArcHoverMath.SafeNormal2D(Ahead) * gone, step);
        }

        if (Stance == ArcCrawlerStance.Walking)
        {
            FollowGround(step);
            if (profile.Lean is { } lean)
            {
                Tilted(Leaned(lean, step, distance > Reached ? way * (1 / distance) : default, top));
            }
        }

        Turned(before, step);
    }

    // Its up as it leans over on its way, the further the faster it means to go, or comes upright without one.
    private Double3 Leaned(ArcHoverLeanProfile lean, double step, Double3 way, double top)
    {
        double share = profile.ChaseSpeed > profile.IdleSpeed ? Math.Clamp((top - profile.IdleSpeed) / (profile.ChaseSpeed - profile.IdleSpeed), 0, 1) : 0;
        Double3 over = way == default
            ? ArcHoverMath.Up
            : ArcHoverMath.RotateAngleAxis(ArcHoverMath.Up, lean.Slowest + ((lean.Fastest - lean.Slowest) * share), Double3.Cross(ArcHoverMath.Up, way));
        double off = ArcHoverMath.Angle(Up, over);
        return ArcHoverMath.Toward(Up, over, off <= LeanSettled ? off : Math.Min(off * Math.Min(1, step / lean.SettleSeconds), lean.Rate * step), Ahead);
    }

    // Puts its middle above where it stands; one that hovers gets to its height a share at a time, and tilts.
    private void FollowGround(double step)
    {
        if (!profile.Hovers)
        {
            At = _foot + (Up * profile.Height);
            return;
        }

        Double3 at = _foot + (ArcHoverMath.Up * profile.Height);
        if (Tilt is not null)
        {
            Tilted(Tilt.Step(step, _foot, _slope, Ahead));
            at = Hovering(Tilt);
        }

        double off = at.Z - At.Z;
        double rise = Math.Abs(off) < HoverSettled ? off : off * Math.Min(1, HoverRate * step);
        Sinks = off > HoverSlack;
        Velocity = Velocity with { Z = rise / step };
        At = at with { Z = At.Z + rise };
    }

    // Where the middle of one that tilts settles: as far above the slope as above level ground, and lower where it lost thrusters.
    private Double3 Hovering(ArcHoverTilt tilt) => _foot + (ArcHoverMath.Up * ((profile.Height / tilt.Level.Z) - tilt.Drop));

    /// <summary>Turns on the spot toward a way.</summary>
    /// <param name="way">The way, of any length.</param>
    /// <param name="step">The step, in seconds.</param>
    public void Face(Double3 way, double step)
    {
        Double3 wanted = way - (Up * Double3.Dot(way, Up));
        if (wanted.LengthSquared() < 1)
        {
            return;
        }

        wanted = wanted.Normalized();
        double off = Math.Atan2(Double3.Dot(Double3.Cross(Ahead, wanted), Up), Double3.Dot(Ahead, wanted)) * 180 / Math.PI;
        double most = profile.TurnRate * Drive.TurnRate * step;
        Ahead = Square(ArcHoverMath.RotateAngleAxis(Ahead, Math.Clamp(off, -most, most), Up));
    }

    /// <summary>Starts to climb to a perch.</summary>
    /// <param name="perch">The perch.</param>
    public void Climb(ArcPerch perch)
    {
        if (Stance == ArcCrawlerStance.Walking)
        {
            (Stance, Perch, _speed) = (ArcCrawlerStance.Climbing, perch, 0);
        }
    }

    /// <summary>Takes off.</summary>
    /// <param name="velocity">The velocity it takes off with, in centimetres per second.</param>
    public void Launch(Double3 velocity)
    {
        if (Stance == ArcCrawlerStance.Walking)
        {
            _plane = _foot.Z;
        }
        else if (Perch is { } perch)
        {
            _plane = perch.Ground.Z;
        }

        (Stance, Velocity, _speed, _flown) = (ArcCrawlerStance.Flying, velocity, 0, 0);
    }

    /// <summary>Lets it fall when it stood on placed bodies that are gone and there is no other ground right below it.</summary>
    /// <param name="gone">The bodies, by index in the map's placements.</param>
    /// <returns>Whether it falls.</returns>
    public bool DropFrom(IReadOnlyList<int> gone)
    {
        if (Stance != ArcCrawlerStance.Walking || !ArcSliding.LayOn(collision, gone, _foot, _foot, 0)
            || Below(_foot with { Z = _foot.Z + LeastRise }, LeastRise + profile.StepHeight) is not null)
        {
            return false;
        }

        Launch(default);
        return true;
    }

    /// <summary>Holds on to someone.</summary>
    /// <param name="at">Where, by its middle.</param>
    /// <param name="up">Its up there.</param>
    /// <param name="velocity">How fast it is carried.</param>
    public void Hold(Double3 at, Double3 up, Double3 velocity)
    {
        (Stance, At, Up, Velocity, _speed, Spin) = (ArcCrawlerStance.Held, at, up, velocity, 0, default);
        Ahead = Square(ArcHoverMath.Up);
    }

    /// <summary>Moves it on for a step where it is not on the ground.</summary>
    /// <param name="step">The step, in seconds.</param>
    public void Step(double step)
    {
        Quaternion before = Turn;
        switch (Stance)
        {
            case ArcCrawlerStance.Climbing when Perch is { } perch:
                Rise(perch, step);
                break;
            case ArcCrawlerStance.Flying:
                Fly(step);
                break;
            case ArcCrawlerStance.Perched:
                (Velocity, _gait) = (default, PerchedGait);
                break;
        }

        Turned(before, step);
    }

    /// <summary>The perch above a place on the ground, or null when there is none it can climb straight up to.</summary>
    /// <param name="ground">The place.</param>
    public ArcPerch? PerchAbove(Double3 ground)
    {
        if (collision is null)
        {
            return null;
        }

        Double3 from = ground with { Z = ground.Z + profile.Height + LeastRise };
        double reach = profile.Perch.MaxHeight - (from.Z - ground.Z);
        if (collision.Raycast(from.ToVector3D(), Vector3.UnitZ, reach, Channel, CollisionComplexity.Simple) is not { } hit)
        {
            return null;
        }

        ArcPerch perch = new(ground, Double3.From(hit.Point), Double3.From(hit.Normal).Normalized());
        double height = perch.Ceiling.Z - ground.Z;
        bool level = -perch.Normal.Z >= Math.Cos(profile.Perch.MaxTilt * Math.PI / 180);
        return height >= profile.Perch.MinHeight && level
            && collision.SweepSphere(from.ToVector3D(), Hang(perch).ToVector3D(), Girth, Channel, CollisionComplexity.Simple) is null ? perch : null;
    }

    /// <summary>The ground it can walk on below a point, or null.</summary>
    /// <param name="point">The point.</param>
    /// <param name="depth">How far down to look, in centimetres.</param>
    /// <param name="normal">The ground's normal.</param>
    /// <returns>The point on the ground.</returns>
    public Double3? Floor(Double3 point, double depth, out Double3 normal)
    {
        normal = ArcHoverMath.Up;
        if (collision is null)
        {
            return point with { Z = _plane };
        }

        if (Below(point, depth) is not { } ground || ground.Normal.Z < _leastFloor)
        {
            return null;
        }

        normal = ground.Normal;
        return ground.Point;
    }

    // What is below a point, as seen from there: some surfaces of the map face down.
    private (Double3 Point, Double3 Normal)? Below(Double3 point, double depth) => Under(collision, point, depth);

    private static (Double3 Point, Double3 Normal)? Under(CollisionWorld? collision, Double3 point, double depth)
    {
        if (collision?.Raycast(point.ToVector3D(), -Vector3.UnitZ, depth, Channel, CollisionComplexity.Simple) is not { } hit)
        {
            return null;
        }

        Double3 normal = Double3.From(hit.Normal).Normalized();
        return (Double3.From(hit.Point), normal.Z < 0 ? normal * -1 : normal);
    }

    // The sphere it collides with fits between its middle and the surface it clings to.
    private double Girth => Math.Min(profile.BodyRadius, profile.Height * 0.9);

    private Double3 Hang(ArcPerch perch) => perch.Ceiling + (perch.Normal * profile.Height);

    // Goes along the ground and along walls, unless a wall, a slope too steep or a hole is in the way; off a ledge it falls.
    private void Move(Double3 move, double step)
    {
        Double3 lifted = _foot with { Z = _foot.Z + profile.StepHeight + profile.Height };
        move = Past(lifted, move);
        if (move == default || Ground(lifted, move, out Double3 normal) is not { } floor)
        {
            Stop();
            return;
        }

        if (_foot.Z - floor.Z > Math.Max(profile.StepHeight, move.Length() * 2))
        {
            double speed = _speed;
            At += move;
            Launch(move.Normalized() * speed);
            return;
        }

        Velocity = (floor - _foot) * (1 / step);
        _foot = floor;
        _slope = normal;
        if (profile.Hovers)
        {
            return;
        }

        Up = ArcHoverMath.Toward(Up, normal, SlopeRate * step, Ahead);
        Ahead = Square(Ahead);
    }

    // A move, or what is left of it along the wall it runs into; none when that is blocked too.
    private Double3 Past(Double3 from, Double3 move)
    {
        if (Wall(from, move) is not { } wall)
        {
            return move;
        }

        double into = Double3.Dot(move, wall);
        Double3 along = into < 0 ? move - (wall * into) : move;
        return along.Length() > move.Length() * LeastSlide && (Wall(from, along) is not { } other || Double3.Dot(along, other) >= -SlideInto) ? along : default;
    }

    // The way out of the wall a move runs into, seen from above, or null for none.
    private Double3? Wall(Double3 from, Double3 move) =>
        collision?.SweepSphere(from.ToVector3D(), (from + move).ToVector3D(), Girth, Channel, CollisionComplexity.Simple) is { } hit
            ? ArcHoverMath.SafeNormal2D(Double3.From(hit.Normal))
            : null;

    // The ground a move ends on, or null when there is none or it is too steep. It goes over what is smaller than itself, such
    // as the side of a stone or a crack between two floors, when the ground beyond is about as high.
    private Double3? Ground(Double3 from, Double3 move, out Double3 normal)
    {
        double depth = profile.StepHeight + profile.Height + profile.MaxDrop;
        Double3? floor = Floor(from + move, depth, out normal);
        if (floor is { } found && _foot.Z - found.Z <= profile.StepHeight)
        {
            return found;
        }

        if (Below(from + (move.Normalized() * profile.BodyRadius), depth) is not { } beyond
            || Math.Abs(beyond.Point.Z - _foot.Z) > profile.BodyRadius * Math.Tan(profile.MaxSlope * Math.PI / 180))
        {
            return floor;
        }

        normal = profile.Hovers ? _slope : Up;
        return Below(from + move, depth) is { } bit && _foot.Z - bit.Point.Z <= profile.StepHeight ? bit.Point : _foot + move;
    }

    private void Stop() => (_speed, Blocked) = (0, true);

    private void Rise(ArcPerch perch, double step)
    {
        Double3 end = Hang(perch);
        Double3 way = end - At;
        double distance = way.Length();
        double gone = profile.Perch.ClimbSpeed * step;
        double left = distance / profile.Perch.ClimbSpeed;
        if (left < profile.Perch.TurnSeconds)
        {
            // It turns over within what is left of the climb.
            Up = ArcHoverMath.Toward(Up, perch.Normal, ArcHoverMath.Angle(Up, perch.Normal) * Math.Min(1, step / Math.Max(left, step)), Ahead);
            Ahead = Square(Ahead);
        }

        if (distance > gone)
        {
            Velocity = way * (profile.Perch.ClimbSpeed / distance);
            At += Velocity * step;
            return;
        }

        (At, Up, Velocity, Stance) = (end, perch.Normal, default, ArcCrawlerStance.Perched);
        Ahead = Square(Ahead);
    }

    private void Fly(double step)
    {
        _flown += step;
        Double3 velocity = Velocity with { Z = Velocity.Z - (profile.Gravity * step) };
        Double3 move = velocity * step;
        Up = ArcHoverMath.Toward(Up, ArcHoverMath.Up, 180 / profile.UprightSeconds * step, Ahead);
        Double3 level = velocity with { Z = 0 };
        Ahead = Square(level.LengthSquared() > 1 ? level.Normalized() : Ahead);
        Velocity = velocity;
        if (collision is null)
        {
            At += move;
            if (At.Z <= _plane + profile.Height)
            {
                Land(At with { Z = _plane }, ArcHoverMath.Up);
            }

            return;
        }

        if (collision.SweepSphere(At.ToVector3D(), (At + move).ToVector3D(), Girth, Channel, CollisionComplexity.Simple) is not { } hit)
        {
            At += move;
            return;
        }

        Double3 normal = Double3.From(hit.Normal);
        At += hit.StartPenetrating ? normal * hit.PenetrationDepth : move.Normalized() * Math.Max(0, hit.Distance - 0.5);
        double into = Double3.Dot(velocity, normal);
        if (into >= 0)
        {
            return;
        }

        if (normal.Z >= _leastFloor)
        {
            Land(Double3.From(hit.Point), normal.Normalized());
        }
        else
        {
            Velocity = velocity - (normal * (into * (1 + Bounce)));
        }
    }

    private void Land(Double3 foot, Double3 slope)
    {
        (Stance, _foot, _plane, _flown, Velocity, Perch) = (ArcCrawlerStance.Walking, foot, foot.Z, 0, default, null);
        (_speed, At) = (0, profile.Hovers ? At with { X = foot.X, Y = foot.Y } : foot + (Up * profile.Height));
        _slope = slope;
        Tilt?.Land(Up);
    }

    // How fast it turned over a step.
    private void Turned(Quaternion before, double step)
    {
        Quaternion now = Turn;
        Quaternion turn = ArcHoverMath.Multiply(now, new Quaternion(-before.X, -before.Y, -before.Z, before.W));
        double sign = turn.W < 0 ? -1 : 1;
        Spin = new Double3(turn.X, turn.Y, turn.Z) * (2 * sign / step);
    }

    // A direction square to its up, as near to another one as that allows.
    private Double3 Square(Double3 wanted)
    {
        Double3 ahead = wanted - (Up * Double3.Dot(wanted, Up));
        if (ahead.LengthSquared() >= 1e-6)
        {
            return ahead.Normalized();
        }

        Double3 other = Math.Abs(Up.X) < 0.9 ? new Double3(1, 0, 0) : new Double3(0, 1, 0);
        return (other - (Up * Double3.Dot(other, Up))).Normalized();
    }

    // Tilts it where it stands without turning where it faces, seen from above.
    private void Tilted(Double3 up)
    {
        Double3 level = ArcHoverMath.SafeNormal2D(Ahead);
        (Up, Ahead) = (up, (level with { Z = -((level.X * up.X) + (level.Y * up.Y)) / up.Z }).Normalized());
    }
}
