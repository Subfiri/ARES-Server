using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>
/// The body of an ARC that floats (<see cref="ArcFloatingProfile"/>). Its velocity follows the one it wants slowly and by so
/// much at most, and its up hangs on a damped spring: it leans the way it goes, swings past when it stops, and sways a
/// little. It sinks and rises along a curve, and the last bit to the ground it settles on its legs.
/// </summary>
internal sealed class ArcFloatBody
{
    // The share of its radius with which it feels for the ground below it.
    private const double FeelShare = 0.666;

    // When it lags behind its curve it sinks or rises up to this many times faster: once from the first distance, in centimetres, fully from the second.
    private const double CatchUp = 3;
    private const double CatchUpFrom = 100;
    private const double CatchUpFull = 1000;

    // It comes no lower when it moved less than this, in centimetres.
    private const double StuckDistance = 10;

    // How far below it the ground is looked for from where it starts to sink, in centimetres.
    private const double GroundReach = 20000;

    // An ARC without legs stands once it is this near to the ground, in centimetres. It sinks on until it lies within the second distance and slower than that in a second.
    private const double LandedDistance = 25;
    private const double RestDistance = 0.1;

    // How fast an ARC without legs turns at most while it comes to rest, in radians per second.
    private const double RestSpin = 1;

    private const double ToRadians = Math.PI / 180;

    private readonly ArcFloatingProfile _profile;
    private readonly CollisionWorld? _collision;

    // Where its two swaying motions start, in radians.
    private readonly double _swayAcross;
    private readonly double _swayAlong;

    // How far its up leans along the world's X and Y, in radians, and how fast that changes.
    private (double X, double Y) _lean;
    private (double X, double Y) _leaning;
    private double _yaw;
    private double _yawRate;
    private double _swaying;

    // Whether it was steered last, so that its lean and its heading have to be read from how it is turned.
    private bool _steered;

    // Since when it is where it is between floating and standing, where it was then and how it was turned.
    private double _stageSeconds;
    private Double3 _stageStart;
    private Quaternion _stageTurn;

    // How far it has to sink, and where and how it will stand.
    private double _drop;
    private Double3 _stand;
    private Quaternion _standing;
    private Double3 _lowest;
    private double _stuck;

    /// <summary>A body that floats at a place.</summary>
    /// <param name="profile">How it moves.</param>
    /// <param name="collision">The map's collision, or null for none.</param>
    /// <param name="at">Its middle, in world centimetres.</param>
    /// <param name="yaw">Where it faces, in radians.</param>
    /// <param name="seed">Seed of how it sways.</param>
    public ArcFloatBody(ArcFloatingProfile profile, CollisionWorld? collision, Double3 at, double yaw, int seed)
    {
        Random random = new(seed);
        (_profile, _collision, At, _yaw) = (profile, collision, at, yaw);
        (_swayAcross, _swayAlong) = (random.NextDouble() * Math.Tau, random.NextDouble() * Math.Tau);
        Turn = Upright(yaw);
    }

    /// <summary>Its middle, in world centimetres.</summary>
    public Double3 At { get; private set; }

    /// <summary>Its velocity, in centimetres per second.</summary>
    public Double3 Velocity { get; private set; }

    /// <summary>How it is turned.</summary>
    public Quaternion Turn { get; private set; }

    /// <summary>How fast it turns about the world's axes, in radians per second.</summary>
    public Double3 Spin { get; private set; }

    /// <summary>Where it is between floating and standing.</summary>
    public ArcLandingState Landing { get; private set; }

    /// <summary>Whether it touched something on its latest step through the air.</summary>
    public bool Blocked { get; private set; }

    /// <summary>Where the ground was that it felt below it, and its slope's up; what its legs reach for.</summary>
    public (Double3 At, Quaternion Turn) Stand => (_stand, _standing);

    /// <summary>Floats toward a place.</summary>
    /// <param name="seconds">For how long, in seconds.</param>
    /// <param name="goal">The place for its middle; null to stop where it is.</param>
    /// <param name="speed">Its speed over the ground, in centimetres per second.</param>
    /// <param name="yawRate">How fast it is to turn about its own axis, in radians per second.</param>
    /// <param name="brakes">Whether it slows down in time on its way up and down. One that climbs as fast as a Reclaimer would hit the ground otherwise.</param>
    public void Float(double seconds, Double3? goal, double speed, double yawRate, bool brakes = false)
    {
        // No faster than half the force of its thruster stops in time: the other half makes up for how slowly it follows.
        Double3 to = goal ?? At;
        double climb = _profile.Drift.ClimbSpeed;
        Accelerate(seconds, to, speed, brakes ? Math.Min(climb, Math.Sqrt(_profile.Drift.MaxAcceleration * Math.Abs(to.Z - At.Z))) : climb);
        Swing(seconds, yawRate);
        Move(seconds);
    }

    /// <summary>
    /// Brings it to a place and turns it as it is to be there, without regard to what is in between. Its velocity follows its way
    /// as slowly as in free flight, so it comes in with its weight and slows down as it gets near, and it leans the way it goes.
    /// </summary>
    /// <param name="seconds">For how long, in seconds.</param>
    /// <param name="place">The place for its middle.</param>
    /// <param name="turn">How it is to be turned at rest.</param>
    /// <param name="approachSeconds">It goes as fast as would take it there in this time, in seconds.</param>
    /// <param name="speed">Its greatest speed, in centimetres per second.</param>
    /// <param name="spin">How fast it turns at most, in radians per second.</param>
    public void Steer(double seconds, Double3 place, Quaternion turn, double approachSeconds, double speed, double spin)
    {
        Change(seconds, Most((place - At) * (1 / approachSeconds), speed));
        At += Velocity * seconds;
        (double x, double y) = Leaning(out _);
        Quaternion wanted = ArcHoverMath.Multiply(Leaned(x, y), turn);
        Spin += (Most(Between(Turn, wanted) * (1 / approachSeconds), spin) - Spin) * Math.Min(1, _profile.Drift.Response * seconds);
        double angle = Spin.Length() * seconds;
        if (angle > 0)
        {
            Double3 axis = Spin * (Math.Sin(angle / 2) / (angle / seconds));
            Turn = ArcHoverMath.Normalize(ArcHoverMath.Multiply(new Quaternion(axis.X, axis.Y, axis.Z, Math.Cos(angle / 2)), Turn));
        }

        _steered = true;
    }

    /// <summary>Starts to sink to the ground below it.</summary>
    public void Sink()
    {
        double? ground = _collision?.GroundHeight(At.X, At.Y, At.Z, GroundReach, CollisionChannelMask.Of(GameCollisionChannels.Minion));
        _drop = Math.Max(0, At.Z - _profile.StandHeight - (ground ?? (At.Z - _profile.StandHeight)));
        Enter(ArcLandingState.Descending);
        (_lowest, _stuck) = (At, 0);
    }

    /// <summary>Rises from where it stands, or from where it gives up landing.</summary>
    public void Rise() => Enter(ArcLandingState.TakingOff);

    /// <summary>Moves it on while it lands, stands or takes off.</summary>
    /// <param name="seconds">For how long, in seconds.</param>
    /// <param name="slope">Turns where it will stand for the legs that are gone.</param>
    public void Land(double seconds, Func<Quaternion, Quaternion> slope)
    {
        _stageSeconds += seconds;
        switch (Landing)
        {
            case ArcLandingState.Descending:
                Follow(seconds, ArcCurve.At(_profile.Landing.Curve, _stageSeconds) * _drop, _profile.Landing.Speed);
                Feel(slope);
                GiveUp(seconds);
                break;
            case ArcLandingState.NearlyLanded when _profile.Landing.SettleSeconds > 0:
                Settle(seconds);
                break;
            case ArcLandingState.NearlyLanded or ArcLandingState.Landed when _profile.Landing.SettleSeconds <= 0:
                Rest(seconds);
                break;
            case ArcLandingState.TakingOff:
                Follow(seconds, ArcCurve.At(_profile.Takeoff.Curve, _stageSeconds) * _profile.Takeoff.Height, _profile.Takeoff.Speed);
                if (Below(_profile.Takeoff.Height) is null)
                {
                    Enter(ArcLandingState.InAir);
                }

                break;
        }
    }

    private void Enter(ArcLandingState landing) => (Landing, _stageSeconds, _stageStart, _stageTurn) = (landing, 0, At, Turn);

    // Sinks or rises to where its curve has it by now.
    private void Follow(double seconds, double height, double speed)
    {
        Double3 goal = _stageStart + new Double3(0, 0, height);
        double behind = Math.Clamp((Math.Abs(At.Z - goal.Z) - CatchUpFrom) / (CatchUpFull - CatchUpFrom), 0, 1);
        Accelerate(seconds, goal, _profile.Drift.Speed, speed * ArcHoverMath.Lerp(1, CatchUp, behind));
        Swing(seconds, 0);
        Move(seconds);
    }

    // Once it feels the ground it knows where it will stand and how the slope turns it.
    private void Feel(Func<Quaternion, Quaternion> slope)
    {
        if (Below(_profile.Landing.Reach) is not { } hit)
        {
            return;
        }

        Double3 up = ArcHoverMath.SafeNormal((Double3.From(hit.Normal) * (1 - _profile.Landing.UpShare)) + (ArcHoverMath.Up * _profile.Landing.UpShare));
        up = ArcHoverMath.Toward(ArcHoverMath.Up, up, _profile.Landing.MaxLean, new Double3(1, 0, 0));
        Quaternion flat = ArcHoverMath.FromZx(up, new Double3(Math.Cos(_yaw), Math.Sin(_yaw), 0));
        _stand = Double3.From(hit.Point) + (up * _profile.StandHeight);
        _standing = slope(flat);
        Enter(ArcLandingState.NearlyLanded);
    }

    // Takes off again when something keeps it from sinking.
    private void GiveUp(double seconds)
    {
        if (Landing != ArcLandingState.Descending)
        {
            return;
        }

        if ((At - _lowest).Length() > StuckDistance)
        {
            (_lowest, _stuck) = (At, 0);
            return;
        }

        _stuck += seconds;
        if (_stuck >= _profile.Landing.StuckSeconds)
        {
            Rise();
        }
    }

    // Its legs take its weight: it comes down to where it stands, evenly.
    private void Settle(double seconds)
    {
        double share = Math.Min(1, _stageSeconds / _profile.Landing.SettleSeconds);
        (Double3 before, Quaternion turned) = (At, Turn);
        At = _stageStart + ((_stand - _stageStart) * share);
        Turn = ArcHoverMath.Slerp(_stageTurn, _standing, share);
        Velocity = (At - before) * (1 / seconds);
        Spin = Between(turned, Turn) * (1 / seconds);
        if (share < 1)
        {
            return;
        }

        Enter(ArcLandingState.Landed);
        (Velocity, Spin) = (default, default);
        Adopt();
    }

    // Without legs it sinks the last bit by itself, slower and slower, and lies still on the ground.
    private void Rest(double seconds)
    {
        if (Landing == ArcLandingState.Landed && Velocity == default && Spin == default)
        {
            return;
        }

        // Just so slowly that it does not swing past the ground.
        Steer(seconds, _stand, _standing, 4 / _profile.Drift.Response, _profile.Landing.Speed * CatchUp, RestSpin);
        if (At.Z < _stand.Z)
        {
            (At, Velocity) = (At with { Z = _stand.Z }, Velocity with { Z = 0 });
        }

        double left = (_stand - At).Length();
        if (Landing == ArcLandingState.NearlyLanded && left <= LandedDistance)
        {
            Enter(ArcLandingState.Landed);
        }

        if (left < RestDistance && Velocity.Length() < RestDistance && Spin.Length() < RestDistance * ToRadians)
        {
            (Velocity, Spin) = (default, default);
        }
    }

    // Its lean, its heading and how fast they change, from how it is turned and turns.
    private void Adopt()
    {
        _steered = false;
        (_yawRate, _leaning) = (Spin.Z, (Spin.Y, -Spin.X));
        Double3 up = ArcHoverMath.Rotate(Turn, ArcHoverMath.Up);
        double lean = ArcHoverMath.Angle(ArcHoverMath.Up, up) * ToRadians;
        Double3 way = ArcHoverMath.SafeNormal2D(up);
        _lean = (way.X * lean, way.Y * lean);
        Double3 ahead = ArcHoverMath.Rotate(ArcHoverMath.Multiply(ArcHoverMath.Inverse(Leaned(_lean.X, _lean.Y)), Turn), new Double3(1, 0, 0));
        _yaw = Math.Atan2(ahead.Y, ahead.X);
    }

    private CollisionHit? Below(double reach) => _collision?.SweepSphere((At + Middle).ToVector3D(), (At - (ArcHoverMath.Up * reach)).ToVector3D(), _profile.BodyRadius * FeelShare,
        GameCollisionChannels.Minion, CollisionComplexity.Simple);

    // From its middle to the one of the sphere that collides.
    private Double3 Middle => ArcHoverMath.Up * _profile.MiddleHeight;

    // Its velocity comes closer to the one that takes it to its goal, never by more than its thruster can do.
    private void Accelerate(double seconds, Double3 goal, double speed, double climb)
    {
        ArcDrift drift = _profile.Drift;
        Double3 way = goal - At;
        double level = Math.Sqrt((way.X * way.X) + (way.Y * way.Y));
        double rise = Math.Abs(way.Z);
        Double3 wanted = (ArcHoverMath.SafeNormal2D(way) * (speed * Math.Min(1, level / drift.EaseDistance))) with { Z = Math.Sign(way.Z) * climb * Math.Min(1, rise / drift.EaseDistance) };
        Change(seconds, wanted);
    }

    private void Change(double seconds, Double3 wanted) => Velocity += Most((wanted - Velocity) * Math.Min(1, _profile.Drift.Response * seconds), _profile.Drift.MaxAcceleration * seconds);

    private static Double3 Most(Double3 value, double most)
    {
        double length = value.Length();
        return length > most ? value * (most / length) : value;
    }

    // How far its velocity leans it along the world's X and Y, in radians, and its speed over the ground as a share of its greatest.
    private (double X, double Y) Leaning(out double share)
    {
        double level = Math.Sqrt((Velocity.X * Velocity.X) + (Velocity.Y * Velocity.Y));
        share = Math.Min(1, level / _profile.Drift.HurtSpeed);
        double most = Math.Atan2(1 - _profile.Lean.UpShare, _profile.Lean.UpShare) * share;
        return level > 0 ? (Velocity.X / level * most, Velocity.Y / level * most) : (0, 0);
    }

    // Its up swings toward where it leans, and it turns about its own axis.
    private void Swing(double seconds, double yawRate)
    {
        if (_steered)
        {
            Adopt();
        }

        ArcFloatLean lean = _profile.Lean;
        (double x, double y) = Leaning(out double share);
        double sway = ArcHoverMath.Lerp(lean.RestSway, lean.Sway, share) * ToRadians;
        _swaying += seconds * lean.SwayFrequency;
        _leaning.X += ((lean.Stiffness * (x - _lean.X)) - (lean.Damping * _leaning.X) + (sway * Math.Sin(_swaying + _swayAlong))) * seconds;
        _leaning.Y += ((lean.Stiffness * (y - _lean.Y)) - (lean.Damping * _leaning.Y) + (sway * Math.Sin((_swaying * 0.8) + _swayAcross))) * seconds;
        (_lean.X, _lean.Y) = (_lean.X + (_leaning.X * seconds), _lean.Y + (_leaning.Y * seconds));
        _yawRate += (yawRate - _yawRate) * Math.Min(1, _profile.Turn.Response * seconds);
        _yaw = Math.IEEERemainder(_yaw + (_yawRate * seconds), Math.Tau);
        Turn = ArcHoverMath.Normalize(ArcHoverMath.Multiply(Leaned(_lean.X, _lean.Y), Upright(_yaw)));
        Spin = new Double3(-_leaning.Y, _leaning.X, _yawRate);
    }

    private void Move(double seconds)
    {
        (Double3 at, Double3 velocity) = (At + Middle, Velocity);
        Blocked = ArcSliding.Move(_collision, _profile.BodyRadius, ref at, velocity * seconds, ref velocity);
        (At, Velocity) = (at - Middle, velocity);
    }

    // How a lean along the world's X and Y turns it, in radians.
    private static Quaternion Leaned(double x, double y)
    {
        double angle = double.Hypot(x, y);
        return angle < 1e-9 ? new Quaternion(0, 0, 0, 1) : new Quaternion(-y / angle * Math.Sin(angle / 2), x / angle * Math.Sin(angle / 2), 0, Math.Cos(angle / 2));
    }

    private static Quaternion Upright(double yaw) => new(0, 0, Math.Sin(yaw / 2), Math.Cos(yaw / 2));

    // The turn from one orientation to another about the world's axes, in radians.
    private static Double3 Between(Quaternion from, Quaternion to)
    {
        Quaternion turn = ArcHoverMath.Multiply(to, ArcHoverMath.Inverse(from));
        double sign = turn.W < 0 ? -2 : 2;
        return new Double3(turn.X * sign, turn.Y * sign, turn.Z * sign);
    }
}
