using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>What a rolling ARC does (<see cref="ArcRollerPilot"/>).</summary>
public enum ArcRollerMode
{
    /// <summary>It never moves by itself.</summary>
    Dormant,

    /// <summary>It roams around its home.</summary>
    Roam,

    /// <summary>It looks for a target around the last known place of it.</summary>
    Search,

    /// <summary>It goes after a target.</summary>
    Chase,

    /// <summary>It brakes hard and holds, facing its target.</summary>
    Stop,

    /// <summary>It charges straight at a place (<see cref="ArcRollerPilot.Charge"/>).</summary>
    Charge,

    /// <summary>It keeps away from its target (<see cref="ArcRollerPilot.KeepAway"/>).</summary>
    KeepAway,
}

/// <summary>A charge of an ARC.</summary>
/// <param name="Destination">Where it charges to, in world centimetres.</param>
/// <param name="Gait">How fast it charges.</param>
public sealed record ArcCharge(Vector3D Destination, ArcRollingGait Gait);

/// <summary>The room a rolling ARC wants between itself and its target.</summary>
/// <param name="Wanted">How far from it to keep, in centimetres.</param>
/// <param name="Least">The least that is worth going for when there is no way farther, in centimetres.</param>
public sealed record ArcRoom(double Wanted, double Least);

/// <summary>
/// A rolling ARC: its body (<see cref="ArcRoller"/>) and what drives it in each <see cref="ArcRollerMode"/>. Roaming, it
/// rolls to a random place it can reach around its home (<see cref="ArcRoamProfile"/>), pauses, and goes on; carried away
/// from home it first goes back, and when it cannot it makes its home where it is. Searching, it rolls to where the target
/// was last known, looks around by turning on the spot, and goes on to places around there
/// (<see cref="ArcRollingSearchProfile"/>). Chasing, it goes after the target as that moves, and holds when it is there or
/// finds no way. A place it is stuck on the way to, it gives up. Charging, it goes straight on, and brakes only for a wall or
/// a ledge. Keeping away, it goes to a place far enough from its target and faces it there. It is deterministic for its seed.
/// </summary>
public sealed class ArcRollerPilot
{
    // Places it draws before it leaves the next try for later, how long it waits then (seconds), and how far from a place it
    // drew the ground may be (centimetres).
    private const int Draws = 8;
    private const double RetrySeconds = 0.5;
    private const double GroundDistance = 300;

    // Room it leaves between the places it draws and the edge of its area, to turn in (centimetres).
    private const double TurnRoom = 100;

    // How fast it rolls to look around, in cm/s.
    private const double LookSpeed = 150;

    // Times in a row it fails to get home before it makes its home where it is.
    private const int MaxFailures = 3;

    // A last known place this far (centimetres) from the one before is a new one.
    private const double NewPlaceDistance = 300;

    // Charging, it looks ahead this often (seconds), at least this far (centimetres).
    private const double AheadSeconds = 0.1;
    private const double AheadDistance = 300;

    // It goes farther away from its target once it is nearer than this share of the distance it keeps, to a place up to this
    // far (radians) to either side of the way straight away from it. When it can't get to one there it tries this many bearings
    // all around its target, then half as far, and so on down to the least room it needs.
    private const double AwayShare = 0.7;
    private const double AwaySpread = Math.PI / 3;
    private const int AwayBearings = 12;

    // How long it waits before it looks for a way again when it found none away from its target, in seconds.
    private const double CorneredSeconds = 3;

    // Where it looks for ledges around a place it drew.
    private static readonly Double3[] s_edges = [new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0)];

    private readonly ArcRollingProfile _profile;
    private readonly IGroundPaths? _paths;
    private readonly Random _random;
    private readonly ArcRollerRoute _route;
    private readonly Func<double, ArcRollerDrive> _drive;
    private readonly Func<Double3, bool> _atHome;

    private Double3 _home;
    private Double3? _target;
    private bool _started;
    private bool _going;
    private double _giveUpAt;
    private double _waitUntil;
    private int _failures;

    // The last known place it searches around, the end of its look around, and its next turn while it looks.
    private Double3? _searched;
    private double _turnAt;
    private double? _look;

    // Whether it is to go to the next last known place at its chase speed, and whether it is on its way to one so.
    private bool _hurried;
    private bool _rushing;

    // Its charge, when it next looks ahead on it, how far the way was clear the last time, less what it went since, and
    // whether something was in it.
    private ArcCharge? _charge;
    private double _aheadAt;
    private double _ahead;
    private bool _blockedAhead;

    // How far it keeps from its target.
    private ArcRoom _room = new(0, 0);

    /// <summary>Places a rolling ARC; its home is where it starts, and it drops to the ground below.</summary>
    /// <param name="profile">How it rolls.</param>
    /// <param name="location">The ball's centre, in world centimetres.</param>
    /// <param name="yaw">Its heading, in radians.</param>
    /// <param name="collision">The map's collision, or null to roll on a plane with nothing in its way.</param>
    /// <param name="paths">Finds ways over the map's ground, or null to go straight and look to the sides.</param>
    /// <param name="seed">Seed of its choices.</param>
    /// <param name="clock">Raid clock now, in seconds, or null to take the time of the first advance.</param>
    public ArcRollerPilot(ArcRollingProfile profile, Vector3D location, double yaw, CollisionWorld? collision, IGroundPaths? paths, int seed, double? clock = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        (_profile, _paths, _random, _home) = (profile, paths, new Random(seed), Double3.From(location));
        Body = new ArcRoller(profile, location, yaw, collision, clock);
        _route = new ArcRollerRoute(profile, Body, paths, _random);
        _drive = now =>
        {
            ArcRollerDrive drive = Drive(now);
            Holds = !drive.Moves;
            return drive;
        };
        _atHome = place => Within(place, _home, _profile.Roam.Radius);
    }

    /// <summary>Its body: where it is, how it is turned, and what pushes and hits it.</summary>
    public ArcRoller Body { get; }

    /// <summary>Whether it does not want to roll anywhere: it stands, brakes to stand, or leaps.</summary>
    public bool Holds { get; private set; } = true;

    /// <summary>What it does.</summary>
    private ArcRollerMode Mode { get; set; }

    /// <summary>The place it roams around, in world centimetres.</summary>
    public Vector3D Home => _home.ToVector3D();

    /// <summary>Whether it holds because it finds no way to where it wants to go; chasing, it tries again after a while.</summary>
    public bool Blocked => _going && _route.Failed;

    /// <summary>Whether it is on its way to a place away from its target (<see cref="KeepAway"/>).</summary>
    public bool Withdraws => Mode == ArcRollerMode.KeepAway && _going;

    /// <summary>Whether it last found no way to a place away from its target (<see cref="KeepAway"/>).</summary>
    public bool Cornered { get; private set; }

    /// <summary>When it sets off again, on the raid clock, while it lies still in a pause of its roaming; null at any other time.</summary>
    public double? RestsUntil => _started && Mode == ArcRollerMode.Roam && !_going && Body.Stopped ? _waitUntil : null;

    /// <summary>Moves it on to a time on the raid clock.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="mode">What it does until then.</param>
    /// <param name="target">
    /// Where its target is (<see cref="ArcRollerMode.Chase"/>, <see cref="ArcRollerMode.Stop"/>) or was last known to be
    /// (<see cref="ArcRollerMode.Search"/>), in world centimetres, or null without one.
    /// </param>
    /// <param name="hurried">Whether it goes to where its target was last known to be as fast as it chases.</param>
    public void Advance(double now, ArcRollerMode mode, Vector3D? target = null, bool hurried = false)
    {
        _hurried = hurried;
        if (mode != Mode || !_started)
        {
            (Mode, _started, _going, _waitUntil, _failures, _searched, _look, _rushing) = (mode, true, false, now, 0, null, null, false);
            (_aheadAt, Cornered) = (double.NegativeInfinity, false);
            if (mode == ArcRollerMode.Roam)
            {
                _waitUntil = now + (_random.NextDouble() * _profile.Roam.MinPauseSeconds);
            }
        }

        _target = target is { } place ? Double3.From(place) : null;
        Body.Advance(now, _drive);
    }

    /// <summary>Moves it on to a time on the raid clock, charging.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="charge">Its charge.</param>
    public void Charge(double now, ArcCharge charge)
    {
        _charge = charge ?? throw new ArgumentNullException(nameof(charge));
        Advance(now, ArcRollerMode.Charge, charge.Destination);
    }

    /// <summary>Moves it on to a time on the raid clock, keeping away from its target.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="target">Where its target is, in world centimetres.</param>
    /// <param name="room">How far from it to keep.</param>
    public void KeepAway(double now, Vector3D target, ArcRoom room)
    {
        _room = room;
        Advance(now, ArcRollerMode.KeepAway, target);
    }

    private static bool Within(Double3 place, Double3 center, double radius) => ((place - center) with { Z = 0 }).LengthSquared() <= radius * radius;

    private double Between(double least, double most) => least + ((most - least) * _random.NextDouble());

    private double? ToTarget() => _target is { } target ? Math.Atan2(target.Y - Body.Center.Y, target.X - Body.Center.X) : null;

    // What it wants to do in a step.
    private ArcRollerDrive Drive(double clock) => Mode switch
    {
        ArcRollerMode.Roam => Roam(clock),
        ArcRollerMode.Search => Search(clock),
        ArcRollerMode.Chase => Chase(clock),
        ArcRollerMode.Stop => ArcRollerDrive.Hold(_profile.StopBraking, ToTarget()),
        ArcRollerMode.Charge when _charge is { } charge => StraightOn(clock, charge),
        ArcRollerMode.KeepAway when _target is { } feared => Withdraw(clock, feared),
        _ => ArcRollerDrive.Hold(_profile.StopBraking),
    };

    private ArcRollerDrive StraightOn(double clock, ArcCharge charge)
    {
        Double3 way = ArcHoverMath.SafeNormal2D(Double3.From(charge.Destination) - Body.Center);
        ArcRollingGait gait = charge.Gait;
        if (clock >= _aheadAt)
        {
            _aheadAt = clock + AheadSeconds;
            double speed = Body.Speed + (gait.Acceleration * AheadSeconds);
            double look = Math.Max(AheadDistance, (speed * speed / (2 * gait.Braking)) + (speed * AheadSeconds) + _profile.BodyRadius);
            _ahead = Body.Ground.Clear(Body.Center, way, look, _profile.MaxChaseDrop);
            _blockedAhead = _ahead < look;
        }

        double most = _blockedAhead ? Math.Sqrt(2 * gait.Braking * Math.Max(0, _ahead - _profile.BodyRadius)) : gait.Speed;
        _ahead -= Body.Speed * ArcRoller.StepSeconds;
        return new ArcRollerDrive(way.ToVector3D(), Math.Min(gait.Speed, most), gait.Acceleration, gait.Braking);
    }

    // Goes to a place far enough from its target, and holds there, facing it, until the target comes near.
    private ArcRollerDrive Withdraw(double clock, Double3 target)
    {
        if (_going)
        {
            ArcRollerDrive drive = _route.Steer(clock, _profile.Chase, _profile.MaxIdleDrop);
            if (_route is { Arrived: false, Failed: false } && clock < _giveUpAt)
            {
                return drive;
            }

            (_going, _waitUntil, Cornered) = (false, clock + RetrySeconds, !_route.Arrived);
        }

        Double3 off = (Body.Center - target) with { Z = 0 };
        if (clock < _waitUntil || off.Length() >= _room.Wanted * AwayShare)
        {
            return ArcRollerDrive.Hold(_profile.StopBraking, ToTarget());
        }

        Cornered = !GoesAwayFrom(clock, target, off.Length(), off == default ? Body.Heading : Math.Atan2(off.Y, off.X));
        _waitUntil = clock + (Cornered ? CorneredSeconds : RetrySeconds);
        return ArcRollerDrive.Hold(_profile.StopBraking, ToTarget());
    }

    // Sets off for a place far enough from its target that it can get to: roughly in a direction, else anywhere around its
    // target, as far away as it finds one. Whether it found one farther away than it is now.
    private bool GoesAwayFrom(double clock, Double3 target, double now, double straight)
    {
        for (int draw = 0; draw < Draws; draw++)
        {
            if (Goes(_room.Wanted, straight + Between(-AwaySpread, AwaySpread)))
            {
                return true;
            }
        }

        for (double distance = _room.Wanted; distance >= _room.Least && distance > now; distance /= 2)
        {
            for (int bearing = 0; bearing < AwayBearings; bearing++)
            {
                if (Goes(distance, straight + (2 * Math.PI * bearing / AwayBearings)))
                {
                    return true;
                }
            }
        }

        return false;

        bool Goes(double distance, double angle)
        {
            if (OnGround(target + new Double3(distance * Math.Cos(angle), distance * Math.Sin(angle), Body.Center.Z - target.Z)) is not { } place)
            {
                return false;
            }

            IReadOnlyList<Vector3D>? corners = _paths?.Find((Body.Center with { Z = Body.Center.Z - _profile.BodyRadius }).ToVector3D(), place.ToVector3D());
            Double3 end = corners is [.., var last] ? Double3.From(last) : place;
            if (corners is { Count: 0 } || Within(end, target, Math.Max(_room.Least, now)) || (corners is null && !Clear(place)))
            {
                return false;
            }

            Head(clock, end, _profile.Chase, corners);
            return true;
        }
    }

    // Whether nothing is in its way straight to a place.
    private bool Clear(Double3 place)
    {
        Double3 way = (place - Body.Center) with { Z = 0 };
        return !Body.Ground.Exists || way == default || Body.Ground.Clear(Body.Center, way.Normalized(), way.Length(), _profile.MaxIdleDrop) >= way.Length();
    }

    private ArcRollerDrive Chase(double clock)
    {
        if (_target is not { } target)
        {
            _going = false;
            return ArcRollerDrive.Hold(_profile.Chase.Braking);
        }

        if (!_going)
        {
            _route.Begin(target, clock);
            _going = true;
        }

        _route.Pursue(target, clock);
        return _route.Steer(clock, _profile.Chase, _profile.MaxChaseDrop);
    }

    private ArcRollerDrive Roam(double clock)
    {
        if (_going)
        {
            ArcRollerDrive drive = _route.Steer(clock, _profile.Idle, _profile.MaxIdleDrop, _atHome(Body.Center) ? _atHome : null);
            if (_route.Arrived)
            {
                (_going, _failures, _waitUntil) = (false, 0, clock + Between(_profile.Roam.MinPauseSeconds, _profile.Roam.MaxPauseSeconds));
            }
            else if (_route.Failed || clock >= _giveUpAt)
            {
                Fail(clock);
            }

            return _going ? drive : ArcRollerDrive.Hold(_profile.Idle.Braking);
        }

        if (clock < _waitUntil || !Body.Stopped)
        {
            return ArcRollerDrive.Hold(_profile.Idle.Braking);
        }

        if (_atHome(Body.Center))
        {
            Leave(clock, _home, _profile.Roam.Radius, _profile.Roam.Radius, _profile.Idle);
        }
        else
        {
            Head(clock, _home, _profile.Idle);
        }

        return ArcRollerDrive.Hold(_profile.Idle.Braking);
    }

    // Gives up the place it goes to; when it cannot get home after a few tries it makes its home where it is.
    private void Fail(double clock)
    {
        (_going, _waitUntil) = (false, clock + RetrySeconds);
        _failures = _atHome(Body.Center) ? 0 : _failures + 1;
        if (_failures >= MaxFailures)
        {
            (_home, _failures, _waitUntil) = (Body.Center, 0, clock + _profile.Roam.MinPauseSeconds);
        }
    }

    private ArcRollerDrive Search(double clock)
    {
        if (_target is { } target && (_searched is not { } last || !Within(target, last, NewPlaceDistance)))
        {
            (_searched, _look, _rushing) = (target, null, _hurried);
            Head(clock, target, _rushing ? _profile.Chase : _profile.Alert);
        }

        Double3 center = _searched ??= Body.Center;
        if (_going)
        {
            ArcRollerDrive drive = _rushing ? _route.Steer(clock, _profile.Chase, _profile.MaxChaseDrop) : _route.Steer(clock, _profile.Alert, _profile.MaxIdleDrop);
            if (_route is { Arrived: false, Failed: false } && clock < _giveUpAt)
            {
                return drive;
            }

            (_going, _look, _rushing) = (false, null, false);
        }

        if (_look is null)
        {
            (_waitUntil, _turnAt, _look) = (clock + _profile.Search.LookSeconds, clock, Body.Heading);
        }

        if (clock < _waitUntil)
        {
            if (clock >= _turnAt)
            {
                // Somewhere else each time: at least a quarter turn away.
                (_look, _turnAt) = (Body.Heading + Between(Math.PI / 2, 3 * Math.PI / 2), clock + _profile.Search.TurnSeconds);
            }
        }
        else if (Body.Stopped)
        {
            Leave(clock, center, _profile.Search.Radius, 2 * _profile.Search.Radius, _profile.Alert);
        }

        return _look is { } look && Around(look) is { } around ? around : ArcRollerDrive.Hold(_profile.Alert.Braking, _look);
    }

    // To look farther around than it turns on the spot it rolls slowly in a tight curve, where there is room.
    private ArcRollerDrive? Around(double look)
    {
        double off = Math.Abs(Math.IEEERemainder(look - Body.Heading, 2 * Math.PI)) * 180 / Math.PI;
        if (off <= _profile.Wheel.SpotTurnAngle || off > _profile.Head.FlipAngle)
        {
            return null;
        }

        Double3 way = new(Math.Cos(look), Math.Sin(look), 0);
        return Body.Ground.Clear(Body.Center, way, TurnRoom, _profile.MaxIdleDrop) >= TurnRoom
            ? new ArcRollerDrive(way.ToVector3D(), LookSpeed, _profile.Alert.Acceleration, _profile.Alert.Braking)
            : null;
    }

    // Sets off for a place, however far, with time enough for the way there and back.
    private void Head(double clock, Double3 place, ArcRollingGait gait, IReadOnlyList<Vector3D>? corners = null)
    {
        _route.Begin(place, clock, corners);
        (_going, _giveUpAt) = (true, clock + _profile.Roam.MaxSeconds + (2 * (place - Body.Center).Length() / gait.Speed));
    }

    // Sets off for a random place within a radius around a centre that it can reach without leaving that radius, or waits a
    // moment when it finds none.
    private void Leave(double clock, Double3 center, double radius, double farthest, ArcRollingGait gait)
    {
        Double3 at = Body.Center;
        for (int draw = 0; draw < Draws; draw++)
        {
            double angle = 2 * Math.PI * _random.NextDouble();
            double distance = Between(_profile.Roam.MinDistance, farthest);
            Double3 place = at + new Double3(distance * Math.Cos(angle), distance * Math.Sin(angle), 0);
            if (!Within(place, center, radius - TurnRoom) || OnGround(place) is not { } ground || !Within(ground, center, radius))
            {
                continue;
            }

            IReadOnlyList<Vector3D>? corners = _paths?.Find((at with { Z = at.Z - _profile.BodyRadius }).ToVector3D(), ground.ToVector3D());
            if (corners is not null && (corners.Count == 0 || Length(at, corners) > gait.Speed * _profile.Roam.MaxSeconds
                || (Within(at, center, radius) && corners.Any(corner => !Within(Double3.From(corner), center, radius)))))
            {
                break;
            }

            _route.Begin(corners is null ? ground : Double3.From(corners[^1]), clock, corners);
            (_going, _giveUpAt) = (true, clock + _profile.Roam.MaxSeconds);
            return;
        }

        _waitUntil = clock + RetrySeconds;
    }

    private static double Length(Double3 from, IReadOnlyList<Vector3D> corners)
    {
        double length = 0;
        foreach (Vector3D corner in corners)
        {
            length += (Double3.From(corner) - from).Length();
            from = Double3.From(corner);
        }

        return length;
    }

    // The ground at a place it drew, or null when there is none it can roll on near its height.
    private Double3? OnGround(Double3 place)
    {
        if (_paths is not null)
        {
            return _paths.Nearest(place.ToVector3D(), GroundDistance) is { } near ? Double3.From(near) : null;
        }

        if (!Body.Ground.Exists)
        {
            return place;
        }

        if (Body.Ground.FloorBelow(place with { Z = place.Z + GroundDistance }, 2 * GroundDistance) is not { } floor)
        {
            return null;
        }

        // Not next to a ledge, where it could not turn.
        Double3 ground = place with { Z = floor + _profile.BodyRadius };
        return s_edges.All(edge => Body.Ground.FloorBelow(ground + (edge * TurnRoom), _profile.BodyRadius + _profile.MaxIdleDrop) is not null) ? ground : null;
    }
}
