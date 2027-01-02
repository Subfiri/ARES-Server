using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>
/// What an ARC that carries raiders to a ship does next. It floats about, lands now and then, and goes to the ship to hang there
/// for a while. In a fight it lands, and after a while takes off in a hurry for the ship; one that is breached does so at
/// once, or leaves the ship when it is there.
/// </summary>
/// <param name="profile">How it moves.</param>
/// <param name="ferry">What it does at the ship.</param>
/// <param name="body">Its body.</param>
/// <param name="places">Where it can go.</param>
/// <param name="random">What draws how long it stands.</param>
/// <param name="arc">Its number in the raid.</param>
internal sealed class ArcFerryPilot(ArcFloatingProfile profile, ArcFerryProfile ferry, ArcFloatBody body, ArcLandingPlaces places, Random random, int arc)
{
    private const double ToRadians = Math.PI / 180;

    // How often it looks for something else to do, and how many places it looks at each time, in seconds.
    private const double LookSeconds = 0.5;
    private const int Draws = 4;

    // How many of its sides look alike: any of them may face the ship.
    private const int Sides = 3;

    // It flies on to the next place on its way out of the ship this near to one, in centimetres.
    private const double PassDistance = 300;

    // How high it climbs at once when something is between it and the ship, in centimetres.
    private const double ClimbStep = 2000;

    // Since when it is in the air or stands, when it stood last, when it hung at the ship last and since when it waits for a place there.
    private double? _since;
    private double _stoodAt;
    private double? _dockedAt;
    private double _waitsSince;
    private double _standSeconds;

    // Where it goes, the ground below when it is to land there, and until when it waits where it is.
    private Double3? _goal;
    private Double3? _ground;
    private double? _waitUntil;
    private double _lookAt;
    private bool _toShip;
    private bool _fights;

    // Since when it waits for its ability to land or dock, and where it was on its way to the ship when it last got on, and when.
    private double? _wishedSince;
    private Double3 _from;
    private double _fromSince;

    // Its place at the ship, how it hangs there, since when, and whether it is to leave.
    private int? _place;
    private Quaternion _hang;
    private double _hungAt;
    private bool _sent;

    // The places it passes on its way out of the ship.
    private readonly Queue<Double3> _out = [];

    /// <summary>The ship it docks at; null while there is none.</summary>
    public ArcDocks? Docks { get; set; }

    /// <summary>What it wants of its abilities.</summary>
    public ArcFloatWish Wish { get; private set; }

    /// <summary>What it is up to with the ship.</summary>
    public ArcDockingState Status { get; private set; } = ArcDockingState.Landed;

    /// <summary>Its place at the ship while it is on its way there or hangs there.</summary>
    public Double3? Place => Status is ArcDockingState.Docking or ArcDockingState.Docked && _place is { } place ? Docks?.Point(place).At : null;

    /// <summary>It is breached: what it was about with the ship turns around.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Breach(double now)
    {
        switch (Status)
        {
            case ArcDockingState.Landed:
                Await(now);
                break;
            case ArcDockingState.Docked:
                _sent = true;
                break;
            case ArcDockingState.Docking:
                Undock(now);
                break;
            default:
                GiveUp(now);
                break;
        }
    }

    /// <summary>It sinks to the ground below it.</summary>
    public void Land()
    {
        if (Wish != ArcFloatWish.Land)
        {
            return;
        }

        Wish = ArcFloatWish.None;
        Forget();
        body.Sink();
    }

    /// <summary>It takes off; in a hurry, it goes to the ship.</summary>
    public void Leave()
    {
        if (body.Landing == ArcLandingState.Landed)
        {
            if (Wish == ArcFloatWish.EmergencyTakeoff && Status == ArcDockingState.Landed)
            {
                Await(_stoodAt);
            }

            body.Rise();
        }

        Wish = ArcFloatWish.None;
    }

    /// <summary>It goes to its place at the ship.</summary>
    public void Dock()
    {
        if (Wish != ArcFloatWish.Dock || _place is not { } place || Docks is not { } docks)
        {
            return;
        }

        Wish = ArcFloatWish.None;
        (Status, _sent, _hang) = (ArcDockingState.Docking, false, Facing(docks.Point(place).Turn));
        Forget();
    }

    /// <summary>It is gone: somebody else may have its place.</summary>
    public void Release()
    {
        if (_place is { } place)
        {
            Docks?.Free(place);
        }

        _place = null;
    }

    /// <summary>Moves it on by a step.</summary>
    /// <param name="now">Raid clock at the end of the step, in seconds.</param>
    /// <param name="seconds">How long the step is, in seconds.</param>
    /// <param name="perception">What it perceives.</param>
    /// <param name="holdsStill">Whether what it does keeps it where it is.</param>
    public void Step(double now, double seconds, ArcPerception perception, bool holdsStill)
    {
        if (_since is null)
        {
            (_since, _stoodAt) = (now, now);
        }

        bool fights = perception.Alertness == ArcAiState.Combat;
        if (fights != _fights)
        {
            _fights = fights;
            if (Wish is not (ArcFloatWish.Dock or ArcFloatWish.Land))
            {
                Forget();
            }
        }

        if (body.Landing != ArcLandingState.InAir)
        {
            Stand(now, seconds);
        }
        else if (Status is ArcDockingState.Docking or ArcDockingState.Docked && _place is { } place && Docks is { } docks)
        {
            Hang(now, seconds, docks, place, holdsStill);
        }
        else if (_out.TryPeek(out Double3 next))
        {
            Pass(now, seconds, next);
        }
        else
        {
            Float(now, seconds, perception.Alertness, holdsStill);
        }
    }

    // On its way out of the ship, to the next place it passes.
    private void Pass(double now, double seconds, Double3 next)
    {
        Steer(seconds, next, _hang);
        if ((next - body.At).Length() > PassDistance)
        {
            return;
        }

        _ = _out.Dequeue();
        _since = now;
    }

    // While it lands, stands and takes off: it stays until its time is up, or in a fight until it leaves in a hurry.
    private void Stand(double now, double seconds)
    {
        ArcLandingState before = body.Landing;
        body.Land(seconds, static turn => turn);
        if (body.Landing != before && body.Landing is ArcLandingState.Landed or ArcLandingState.InAir)
        {
            _since = now;
            _standSeconds = profile.Takeoff.AfterSeconds + (((2 * random.NextDouble()) - 1) * ferry.Habits.StandSpread);
        }

        if (body.Landing != ArcLandingState.Landed)
        {
            return;
        }

        _stoodAt = now;
        double stood = now - _since.GetValueOrDefault(now);
        Wish = Wish switch
        {
            ArcFloatWish.EmergencyTakeoff => Wish,
            _ when Status == ArcDockingState.Waiting || (_fights && stood >= ferry.Habits.FightStandSeconds) => ArcFloatWish.EmergencyTakeoff,
            _ when !_fights && stood >= _standSeconds => ArcFloatWish.Takeoff,
            _ => ArcFloatWish.None,
        };
    }

    // At the ship: first up to the height of its place, then straight there. It hangs there until its time is up, or as long as it fights.
    private void Hang(double now, double seconds, ArcDocks docks, int place, bool holdsStill)
    {
        ArcDockingProfile docking = ferry.Docking;
        Double3 at = docks.Point(place).At;
        bool docked = Status == ArcDockingState.Docked;
        Steer(seconds, holdsStill && !docked ? body.At : docked || body.At.Z >= at.Z ? at : Behind(docks, place), _hang);
        if (!docked)
        {
            if ((at - body.At).Length() <= docking.SettledDistance && Off(_hang) <= docking.SettledAngle)
            {
                (Status, _hungAt) = (ArcDockingState.Docked, now);
            }

            return;
        }

        _dockedAt = now;
        double hung = now - _hungAt;
        if (hung >= ferry.Habits.LeastDockedSeconds && (_sent || (!_fights && hung >= ferry.Habits.DockedSeconds)))
        {
            Undock(now);
        }
    }

    private void Undock(double now)
    {
        if (_place is { } place && Docks is { } docks)
        {
            _out.Enqueue(Behind(docks, place));
            _out.Enqueue(docks.Entry);
        }

        GiveUp(now);
    }

    private void GiveUp(double now)
    {
        Release();
        (Status, _since, _sent) = (ArcDockingState.Landed, now, false);
        Wish = Wish == ArcFloatWish.Dock ? ArcFloatWish.None : Wish;
        Forget();
    }

    // It does not get where it wants: it floats about, and wants nothing of the ship or the ground again for a while.
    private void Despair(double now)
    {
        (Wish, _wishedSince, _stoodAt, _dockedAt) = (ArcFloatWish.None, null, now, now);
        GiveUp(now);
    }

    private void Await(double now)
    {
        (Status, _waitsSince) = (ArcDockingState.Waiting, now);
        Forget();
    }

    private void Forget() => (_goal, _ground, _waitUntil, _lookAt, _toShip) = (null, null, null, 0, false);

    private void Steer(double seconds, Double3 at, Quaternion turn) =>
        body.Steer(seconds, at, turn, ferry.Docking.ApproachSeconds, ferry.Docking.Speed, ferry.Docking.TurnSpeed * ToRadians);

    private void Float(double now, double seconds, int alertness, bool holdsStill)
    {
        Decide(now);
        double rate = holdsStill ? 0 : alertness switch
        {
            ArcAiState.Combat => profile.Turn.Combat,
            ArcAiState.Idle => profile.Turn.Idle,
            _ => profile.Turn.Alert,
        };
        Double3? goal = holdsStill || _waitUntil is not null ? null : _goal;
        body.Float(seconds, goal, profile.Drift.Speed, rate * ToRadians, brakes: true);
        if (goal is not { } to)
        {
            return;
        }

        Double3 way = to - body.At;
        if (_ground is not null)
        {
            Wish = Math.Sqrt((way.X * way.X) + (way.Y * way.Y)) <= profile.Landing.ArriveDistance ? ArcFloatWish.Land : Wish;
        }
        else if (!_toShip && way.Length() <= profile.Roam.ArriveDistance)
        {
            _waitUntil = now + profile.Roam.WaitSeconds;
        }
    }

    // Chooses what it does: it goes to the ship when it waits for it, else what it likes best right now.
    private void Decide(double now)
    {
        if (now >= _waitUntil || (body.Blocked && !_toShip))
        {
            (_goal, _ground, _waitUntil) = (null, null, null);
        }

        if (now < _lookAt)
        {
            return;
        }

        _lookAt = now + LookSeconds;
        if (Wish is ArcFloatWish.Land or ArcFloatWish.Dock)
        {
            // It cannot do what it wants, for example because the game data lacks it.
            _wishedSince ??= now;
            if (now - _wishedSince >= ferry.Habits.WaitSeconds)
            {
                Despair(now);
            }

            return;
        }

        _wishedSince = null;
        places.Away = Docks is { } ship ? (ship.Ship, ferry.Docking.ShipRadius) : null;
        if (Status == ArcDockingState.Waiting || _toShip || (!_fights && LikesShip(now)))
        {
            GoToShip(now);
            return;
        }

        if (_ground is null && LikesLanding(now) && places.DrawLanding(body.At, profile.Landing.Radius) is { } landing)
        {
            (_goal, _ground, _waitUntil) = (landing.Above, landing.Ground, null);
            return;
        }

        for (int draw = 0; draw < Draws && _goal is null; draw++)
        {
            _goal = places.Draw(body.At, body.At, _fights ? profile.Roam.CombatRadius : profile.Roam.Radius);
        }
    }

    private bool LikesLanding(double now)
    {
        if (_fights)
        {
            return now - _since >= ferry.Habits.FightAirSeconds;
        }

        // It comes to like it slowly at first and slowly at last.
        double due = Math.Min(1, (now - _stoodAt) / ferry.Habits.LandSeconds);
        return now - _since >= profile.Landing.AfterSeconds && ferry.Habits.LandScore * due * due * (3 - (2 * due)) > ferry.Habits.RoamScore;
    }

    private bool LikesShip(double now)
    {
        ArcFerryHabits habits = ferry.Habits;
        if (_ground is not null || Docks is not { } docks)
        {
            return false;
        }

        double room = Math.Clamp((double)(habits.ShipFull - docks.Taken) / (habits.ShipFull - habits.ShipCrowd), 0, 1);
        double due = _dockedAt is { } last ? Math.Min(1, (now - last) / habits.ShipSeconds) : 1;
        return habits.ShipScore * room * due > habits.RoamScore;
    }

    // Flies around to behind the ship, and asks for a place there. Without a ship or a place it gives up after a while.
    private void GoToShip(double now)
    {
        if (!_toShip)
        {
            (_toShip, _ground, _waitUntil) = (true, null, null);
            (_from, _fromSince) = (body.At, now);
        }

        if (Docks is not { } docks)
        {
            _goal = null;
            if (now - _waitsSince >= ferry.Habits.WaitSeconds)
            {
                GiveUp(now);
            }

            return;
        }

        Double3 fromEntry = body.At - docks.Entry;
        if (Double3.Dot(fromEntry, docks.Ahead) > 0 || fromEntry.Length() > ferry.Docking.EntryDistance)
        {
            if ((body.At - _from).Length() > PassDistance)
            {
                (_from, _fromSince) = (body.At, now);
            }
            else if (now - _fromSince >= ferry.Habits.WaitSeconds)
            {
                // Something is in its way, and it does not find around it.
                Despair(now);
                return;
            }

            Double3 behind = docks.Entry - (docks.Ahead * ferry.Docking.AwayDistance);
            bool climbs = body.At.Z < docks.Entry.Z && !places.Free(body.At, behind) && !body.Blocked;
            _goal = climbs ? body.At with { Z = Math.Min(docks.Entry.Z, body.At.Z + ClimbStep) } : behind;
            _waitsSince = now;
            return;
        }

        _goal = docks.Entry - (docks.Ahead * PassDistance);
        if (Status == ArcDockingState.Landed)
        {
            (Status, _waitsSince) = (ArcDockingState.Waiting, now);
        }

        _place ??= docks.Take(arc, body.At);
        if (_place is not null)
        {
            Wish = ArcFloatWish.Dock;
        }
        else if (now - _waitsSince >= ferry.Habits.WaitSeconds)
        {
            GiveUp(now);
        }
    }

    // Behind its place, and above it.
    private Double3 Behind(ArcDocks docks, int place)
    {
        (Double3 at, Quaternion turn) = docks.Point(place);
        return at + ArcHoverMath.Rotate(turn, new Double3(-ferry.Docking.BehindDistance, 0, ferry.Docking.AboveDistance));
    }

    // How it hangs at its place: with the side to the ship that has to turn least.
    private Quaternion Facing(Quaternion hang)
    {
        Quaternion best = hang;
        for (int side = 1; side < Sides; side++)
        {
            double half = side * Math.PI / Sides;
            Quaternion turned = ArcHoverMath.Multiply(hang, new Quaternion(0, 0, Math.Sin(half), Math.Cos(half)));
            best = Off(turned) < Off(best) ? turned : best;
        }

        return best;
    }

    // How far it is turned from an orientation, in degrees.
    private double Off(Quaternion turn)
    {
        Quaternion now = body.Turn;
        double same = Math.Abs((now.X * turn.X) + (now.Y * turn.Y) + (now.Z * turn.Z) + (now.W * turn.W));
        return 2 * Math.Acos(Math.Min(1, same)) / ToRadians;
    }
}
