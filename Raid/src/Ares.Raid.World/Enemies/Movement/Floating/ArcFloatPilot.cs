using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>What an ARC that floats and lands wants one of its abilities to do next.</summary>
internal enum ArcFloatWish
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>To lay its mines around the place it is about to land on.</summary>
    LayMines,

    /// <summary>To let out its shock while it stands.</summary>
    Shock,

    /// <summary>To take off, since it stood long enough.</summary>
    Takeoff,

    /// <summary>To take off at once, since it is attacked.</summary>
    EmergencyTakeoff,

    /// <summary>To sink to the place it is above.</summary>
    Land,

    /// <summary>To dock at the ship it is near.</summary>
    Dock,
}

/// <summary>
/// What an ARC that floats does next. It drifts from place to place, in a fight toward its target, or away from it while it
/// hurts. Once it was in the air for a while and is not in a fight, it looks for a flat place, goes there, lays its mines and
/// lands. It stands there until its time is up, or someone hurts or touches it.
/// </summary>
/// <param name="profile">How it moves.</param>
/// <param name="body">Its body.</param>
/// <param name="legs">Its legs.</param>
/// <param name="places">Where it can go.</param>
internal sealed class ArcFloatPilot(ArcFloatingProfile profile, ArcFloatBody body, ArcLandingLegs legs, ArcLandingPlaces places)
{
    private const double ToRadians = Math.PI / 180;

    // How often it looks for somewhere to go, and how many places it looks at each time, in seconds.
    private const double LookSeconds = 0.5;
    private const int Draws = 4;

    // It lets out its first shock this long after it landed, in seconds.
    private const double SettledSeconds = 1;

    // How far beside the way to its target a place may lie that it goes to in a fight, in radians.
    private const double TowardHalfAngle = Math.PI / 2;

    // When it was hurt and how much, as far back as that counts for its take-off.
    private readonly Queue<(double At, double Damage)> _wounds = [];
    private double _hurtAt = double.NegativeInfinity;
    private double _touchedAt = double.NegativeInfinity;

    // Since when it is in the air, or stands; null until it was first moved.
    private double? _since;
    private bool _stood;

    // Where it goes, the ground below when it is to land there, and until when it waits where it is.
    private Double3? _goal;
    private Double3? _ground;
    private double? _waitUntil;
    private double _lookAt;
    private bool _fights;
    private bool _flees;

    /// <summary>What it wants of its abilities.</summary>
    public ArcFloatWish Wish { get; private set; }

    // Where it goes, for the middle of its body; null while it stays where it is.
    private Double3? Goal => _waitUntil is null ? _goal : null;

    /// <summary>Notes that it was hurt.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="damage">How much.</param>
    public void Hurt(double now, double damage)
    {
        if (damage <= 0)
        {
            return;
        }

        _hurtAt = now;
        _wounds.Enqueue((now, damage));
    }

    /// <summary>Notes that a player touches it.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Touch(double now) => _touchedAt = now;

    /// <summary>Its mines are laid, or it cannot lay any: it lands.</summary>
    public void Lay()
    {
        if (Wish != ArcFloatWish.LayMines)
        {
            return;
        }

        Wish = ArcFloatWish.None;
        if (!_fights && _ground is not null)
        {
            body.Sink();
        }

        (_goal, _ground, _waitUntil) = (null, null, null);
    }

    /// <summary>It takes off.</summary>
    public void Leave()
    {
        Wish = ArcFloatWish.None;
        if (body.Landing == ArcLandingState.Landed)
        {
            body.Rise();
        }
    }

    /// <summary>Moves it on by a step.</summary>
    /// <param name="now">Raid clock at the end of the step, in seconds.</param>
    /// <param name="seconds">How long the step is, in seconds.</param>
    /// <param name="perception">What it perceives.</param>
    /// <param name="holdsStill">Whether what it does keeps it where it is.</param>
    public void Step(double now, double seconds, ArcPerception perception, bool holdsStill)
    {
        _since ??= now;
        while (_wounds.TryPeek(out (double At, double Damage) wound) && now - wound.At > profile.Takeoff.DamageSeconds)
        {
            _ = _wounds.Dequeue();
        }

        if (body.Landing == ArcLandingState.InAir)
        {
            Float(now, seconds, perception, holdsStill);
            return;
        }

        ArcLandingState before = body.Landing;
        body.Land(seconds, stand => legs.Lean(stand, profile.Landing.BrokenLegLean));
        if (body.Landing == before)
        {
            Stand(now);
            return;
        }

        switch (body.Landing)
        {
            case ArcLandingState.NearlyLanded:
                legs.Reach(body.Stand.At, body.Stand.Turn);
                break;
            case ArcLandingState.Landed or ArcLandingState.InAir:
                (_since, _stood) = (now, body.Landing == ArcLandingState.Landed);
                break;
        }
    }

    // While it stands: it lets out its shocks until it is time to leave.
    private void Stand(double now)
    {
        if (body.Landing != ArcLandingState.Landed || !_stood || _since is not { } since)
        {
            return;
        }

        bool attacked = now - _touchedAt <= profile.Takeoff.TouchSeconds || _wounds.Sum(static wound => wound.Damage) >= profile.Takeoff.Damage;
        double stood = now - since;
        Wish = stood switch
        {
            _ when attacked || Wish == ArcFloatWish.EmergencyTakeoff => ArcFloatWish.EmergencyTakeoff,
            _ when stood >= profile.Takeoff.AfterSeconds => ArcFloatWish.Takeoff,
            >= SettledSeconds => ArcFloatWish.Shock,
            _ => ArcFloatWish.None,
        };
    }

    private void Float(double now, double seconds, ArcPerception perception, bool holdsStill)
    {
        bool hurt = now - _hurtAt <= profile.Drift.HurtSeconds;
        Decide(now, perception);
        ArcSlowTurn turn = profile.Turn;
        double rate = holdsStill ? 0 : hurt ? turn.Combat : perception.Alertness switch
        {
            ArcAiState.Combat => turn.Combat,
            ArcAiState.Idle => turn.Idle,
            _ => turn.Alert,
        };
        body.Float(seconds, holdsStill ? null : Goal, hurt ? profile.Drift.HurtSpeed : profile.Drift.Speed, rate * ToRadians);
        if (holdsStill || Goal is not { } goal)
        {
            return;
        }

        if (_ground is null)
        {
            _waitUntil = (goal - body.At).Length() <= profile.Roam.ArriveDistance ? now + profile.Roam.WaitSeconds : null;
        }
        else if (Level(goal - body.At) <= profile.Landing.ArriveDistance)
        {
            Wish = ArcFloatWish.LayMines;
        }
    }

    // Chooses where it goes: another place once it waited at the last one or something is in its way, or when a fight starts or it gets hurt in one.
    private void Decide(double now, ArcPerception perception)
    {
        bool fights = perception.Alertness == ArcAiState.Combat;
        bool flees = fights && now - _hurtAt <= profile.Roam.KeepAwaySeconds;
        if (fights != _fights || (flees && !_flees))
        {
            (_goal, _ground, _waitUntil, _lookAt) = (null, null, null, now);
        }

        (_fights, _flees) = (fights, flees);
        if (now >= _waitUntil || body.Blocked)
        {
            (_goal, _ground, _waitUntil) = (null, null, null);
        }

        if (now < _lookAt || Wish == ArcFloatWish.LayMines)
        {
            return;
        }

        _lookAt = now + LookSeconds;
        if (!fights && _ground is null && now - _since >= profile.Landing.AfterSeconds && legs.Parts >= profile.Landing.LegParts
            && places.DrawLanding(body.At, profile.Landing.Radius) is { } landing)
        {
            (_goal, _ground, _waitUntil) = (landing.Above, landing.Ground, null);
            return;
        }

        for (int draw = 0; draw < Draws && _goal is null; draw++)
        {
            _goal = Draw((perception.TargetLocation ?? perception.LastKnownLocation) is { } known ? Double3.From(known) : null);
        }
    }

    private Double3? Draw(Double3? target)
    {
        ArcFloatRoam roam = profile.Roam;
        return target switch
        {
            { } enemy when _flees => places.Draw(body.At, enemy, roam.KeepAwayRadius, Bearing(body.At - enemy), roam.KeepAwayHalfAngle * ToRadians),
            { } enemy when _fights => places.Draw(body.At, body.At, roam.CombatRadius, Bearing(enemy - body.At), TowardHalfAngle),
            _ => places.Draw(body.At, body.At, _fights ? roam.CombatRadius : roam.Radius),
        };
    }

    private static double Bearing(Double3 way) => Math.Atan2(way.Y, way.X);

    private static double Level(Double3 way) => Math.Sqrt((way.X * way.X) + (way.Y * way.Y));
}
