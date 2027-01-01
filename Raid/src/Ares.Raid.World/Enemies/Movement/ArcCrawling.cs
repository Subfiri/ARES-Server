using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Navigation;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// One crawling ARC: where its body (<see cref="ArcCrawlerBody"/>) goes by what it perceives. Idle it goes below its perch,
/// a place under a ceiling it chose near where it spawned, from where its pounce (<see cref="ArcPounce"/>) makes it climb;
/// without one it roams. Alert it stays on its perch, or goes to where it noticed something; in combat it goes after its
/// target on the ground. Its jumps, climbs and grabs are the pounce's. Dead, it falls.
/// </summary>
internal sealed class ArcCrawling : ArcGround
{
    private const double StepSeconds = 1.0 / 30;

    // Most steps one advance makes up for.
    private const int MaxSteps = 15;

    // Places it draws for a perch and for a way to roam.
    private const int PerchDraws = 24;
    private const int RoamDraws = 6;

    // It is at a corner or at its goal this near to it, in centimetres.
    private const double ArriveDistance = 15;

    // The force levels of the thrusters of a hovering ARC, two bits each: at its height, and pushing up to it.
    private const ulong HoverForces = 0b01001100;
    private const ulong RisingForces = 0b11111111;

    // One that stays upright pushes up each time it hovered in place for this long, for as long as the second of these, in seconds.
    private const double PushEvery = 7;
    private const double PushSeconds = 1;

    // A goal this far from the one before needs a new way, in centimetres.
    private const double MovedDistance = 100;

    // It stands still below this speed (centimetres a second) and this spin (radians a second).
    private const double StillSpeed = 1;
    private const double StillSpin = 0.01;

    private readonly ArcCrawlingProfile _profile;
    private readonly ArcPieceBody? _wreckBody;
    private readonly CollisionWorld? _collision;
    private readonly IGroundPaths? _paths;
    private readonly Random _random;
    private readonly Double3 _home;
    private readonly ArcGroundPlaces _places;

    // Where it goes in combat, for one with a gun.
    private readonly ArcSkirmish? _skirmish;
    private ArcPerch? _perch;
    private double? _perchBy;
    private double? _clock;
    private ArcFallingPiece? _fall;

    // Since when it has been standing still with its strength; null on its way, and while it is stunned or staggers.
    private double? _stillSince;
    private bool _limp;

    // The bits of its broken thrusters in the force levels.
    private ulong _brokenForces;

    // Its way: the goal it was found for, its corners, the next of them, and when it may look for another.
    private Double3? _goal;
    private IReadOnlyList<Vector3D> _corners = [];
    private int _corner;
    private double _planAt;

    // Whether its latest step on its way got it no further.
    private bool _stuck;

    // Where it roams to, and until when it goes there or pauses.
    private Double3? _roam;
    private double _roamUntil;

    /// <summary>A crawling ARC at a place.</summary>
    /// <param name="profile">How it moves.</param>
    /// <param name="wreckBody">How its body falls once it is dead, or null when it stays.</param>
    /// <param name="location">Its middle, in world centimetres; it is put on the ground below.</param>
    /// <param name="yaw">Where it faces, in radians.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="paths">Finds ways over the map's ground, or null to go straight.</param>
    /// <param name="seed">Seed of its choices.</param>
    public ArcCrawling(ArcCrawlingProfile profile, ArcPieceBody? wreckBody, Vector3D location, double yaw, CollisionWorld? collision, IGroundPaths? paths, int seed)
    {
        (_profile, _wreckBody, _collision, _paths, _random) = (profile, wreckBody, collision, paths, new Random(seed));
        Crawler = new ArcCrawlerBody(profile, collision);
        _places = new ArcGroundPlaces(Crawler, paths, _random);
        _skirmish = profile.Skirmish is { } fight ? new ArcSkirmish(fight, profile.Height + profile.EyeHeight, _places, new SightLines(collision, null), _random) : null;
        Crawler.Place(Double3.From(location), yaw);
        _home = Crawler.Foot;
        _perch = ChoosePerch();
    }

    /// <summary>Its body.</summary>
    public ArcCrawlerBody Crawler { get; }

    /// <summary>The perch it is to climb to now, or null when it is not below it or does not want to.</summary>
    public ArcPerch? ClimbsTo { get; private set; }

    /// <inheritdoc/>
    public override ArcPose Pose
    {
        get
        {
            Rotator turn = ArcHoverMath.ToRotator(_fall?.Turned ?? Crawler.Turn);

            // It counts as flying, which clients get as moving, with its thrusters' forces; the wreck of one that hovers does not.
            return new ArcPose(_fall?.Location ?? Crawler.At.ToVector3D(), _fall is null ? Crawler.Velocity.ToVector3D() : default, turn.Yaw * Math.PI / 180,
                turn.Pitch * Math.PI / 180, !(_profile.Hovers && Dead), turn.Roll * Math.PI / 180, _fall is null ? Crawler.Spin.ToVector3D() : default,
                _profile.Hovers ? (Crawler.Sinks || Crawler.Stance != ArcCrawlerStance.Walking || PushesUp ? RisingForces : HoverForces) & ~_brokenForces : null);
        }
    }

    /// <inheritdoc/>
    public override ArcLegAngles? LegAngles => Crawler.Tilt?.Legs;

    /// <inheritdoc/>
    public override IArcPushable? Body => null;

    /// <inheritdoc/>
    public override bool AtRest => Dead && (_wreckBody is null || _fall is { AtRest: true });

    /// <inheritdoc/>
    public override bool Lost => Crawler.Lost;

    /// <summary>It sleeps only on its perch, or standing still on the ground when it has none, but not while its thrusters push it up.</summary>
    public override bool Settled => Dead || Crawler.Stance == ArcCrawlerStance.Perched || (_perch is null && Still && !PushesUp);

    private bool Still => Crawler.Stands && Crawler.Velocity.LengthSquared() < StillSpeed * StillSpeed && Crawler.Spin.LengthSquared() < StillSpin * StillSpin;

    // Whether it pushes itself up where it hovers in place.
    private bool PushesUp => _profile.Lean is not null && _clock - _stillSince is { } still && still % PushEvery >= PushEvery - PushSeconds;

    /// <inheritdoc/>
    public override (Vector3D Eye, Vector3D Gaze)? Sight
    {
        get
        {
            Double3 eye = Crawler.At + (Crawler.Up * _profile.EyeHeight);
            return (eye.ToVector3D(), (eye + Crawler.Ahead).ToVector3D());
        }
    }

    /// <inheritdoc/>
    public override void Advance(double now, ArcPerception perception, bool holdsStill)
    {
        double clock = _clock ?? now;
        clock = Math.Max(clock, now - (MaxSteps * StepSeconds));
        if (Dead)
        {
            _ = _fall?.Advance(now);
            _clock = now;
            return;
        }

        for (; clock + StepSeconds <= now + 1e-9; clock += StepSeconds)
        {
            Step(clock + StepSeconds, perception, holdsStill);
        }

        _clock = clock;
        _stillSince = Still && !_limp ? _stillSince ?? clock : null;
    }

    /// <inheritdoc/>
    public override void Limp(bool limp) => _limp = limp;

    /// <inheritdoc/>
    public override void Wake(double now) => _clock = now;

    /// <inheritdoc/>
    public override bool DropFrom(IReadOnlyList<int> gone, double now) => Dead ? _fall?.DropFrom(gone, now) == true : Crawler.DropFrom(gone);

    /// <inheritdoc/>
    public override void Die(double now)
    {
        base.Die(now);
        if (_wreckBody is not null)
        {
            _fall ??= new ArcFallingPiece(_wreckBody, Pose, default, default, _collision, now);
        }
    }

    /// <summary>A bullet does not move it: it clings to its surface.</summary>
    /// <param name="direction">The way the bullet flew.</param>
    /// <param name="magnitude">The bullet's force class.</param>
    /// <returns>False.</returns>
    public override bool Hit(Vector3D direction, ForceMagnitude magnitude) => false;

    /// <inheritdoc/>
    public override bool KeepThrusters(IReadOnlyList<bool> working)
    {
        int broken = working.Count(works => !works);
        if (!_profile.Hovers || broken == 0)
        {
            return false;
        }

        for (int thruster = 0; thruster < working.Count; thruster++)
        {
            _brokenForces |= working[thruster] ? 0 : (ulong)ArcTransform.MaxThrusterForceLevel << (thruster * ArcTransform.ThrusterForceLevelBits);
        }

        IReadOnlyList<ArcCrawlingMultipliers> slower = _profile.BrokenThrusterMultipliers;
        ArcCrawlingMultipliers drive = slower.Count == 0 ? ArcCrawlingMultipliers.Unbroken : slower[Math.Min(broken, slower.Count) - 1];
        bool slowed = drive != Crawler.Drive;
        Crawler.Drive = drive;
        Crawler.Tilt?.Keep(working);
        return slowed;
    }

    /// <summary>Whether its gun may start on a point: one that fights from places does so only while it stands and faces it.</summary>
    /// <param name="point">The point, in world centimetres.</param>
    /// <param name="within">How far off its gun may point, in degrees; its own profile says how far off it may face.</param>
    /// <returns>True for an ARC that does not fight from places.</returns>
    public override bool PointsAt(Vector3D point, double within)
    {
        if (_skirmish is null || _profile.Skirmish is not { } fight)
        {
            return true;
        }

        Double3 way = ArcHoverMath.SafeNormal2D(Double3.From(point) - Crawler.At);
        return _skirmish.Shoots && Double3.Dot(way, ArcHoverMath.SafeNormal2D(Crawler.Ahead)) >= Math.Cos(fight.FacingAngle * Math.PI / 180);
    }

    /// <inheritdoc/>
    public override PendulumQuaternion Rotation(PendulumQuaternionField field)
    {
        Quaternion turn = _fall?.Turned ?? Crawler.Turn;
        return PendulumRotations.FromComponents(turn.X, turn.Y, turn.Z, turn.W, field);
    }

    /// <summary>The values of its blackboard's transform variable.</summary>
    /// <param name="pose">Where it is shown and how it moves.</param>
    /// <param name="index">Its number in the raid.</param>
    /// <returns>The values; null for one that hovers, whose variable is a flying ARC's.</returns>
    public override IReadOnlyList<PendulumValue>? Transform(ArcPose pose, int index) => _profile.Hovers
        ? null
        : new ArcSurfaceTransform(Rotation(ArcSurfaceTransform.RotationField), pose.Velocity, pose.AngularVelocity, pose.Location, Crawler.Pull.ToVector3D()).Values();

    private void Step(double clock, ArcPerception perception, bool holdsStill)
    {
        ClimbsTo = null;
        Double3? target = Known(perception.TargetLocation ?? perception.LastKnownLocation);
        if (holdsStill && target is { } faced && Crawler.Stance is ArcCrawlerStance.Walking or ArcCrawlerStance.Perched)
        {
            Crawler.Face(faced - Crawler.At, StepSeconds);
        }

        if (Crawler.Stance != ArcCrawlerStance.Walking)
        {
            Crawler.Step(StepSeconds);
            return;
        }

        if (holdsStill)
        {
            _skirmish?.Fires();
            Stand();
            return;
        }

        if (perception.Alertness != ArcAiState.Combat)
        {
            _skirmish?.Calm();
        }

        switch (perception.Alertness)
        {
            case ArcAiState.Combat when target is { } prey && _skirmish is not null:
                Fight(clock, _skirmish, prey, perception.TargetVisible);
                break;
            case ArcAiState.Combat when target is { } prey:
                _perchBy = null;
                Go(clock, prey, _profile.ChaseSpeed, _profile.StopDistance);
                break;
            case ArcAiState.Idle:
                Idle(clock);
                break;
            default:
                _perchBy = null;
                if ((target ?? Known(perception.Investigate ? perception.Stimulus : null)) is { } place)
                {
                    Go(clock, place, _profile.AlertSpeed, _profile.StopDistance);
                }
                else
                {
                    Stand();
                }

                break;
        }
    }

    // In combat with a gun: to the place it chose, or facing its target.
    private void Fight(double clock, ArcSkirmish skirmish, Double3 target, bool seen)
    {
        if (skirmish.Next(clock, Crawler.Foot, target, seen, _stuck) is { } place)
        {
            Go(clock, place, _profile.ChaseSpeed, 0);
            _stuck = Crawler.Blocked || _corner >= _corners.Count;
            return;
        }

        Stand();
        if (skirmish.Shoots)
        {
            Crawler.Face(target - Crawler.At, StepSeconds);
        }
    }

    // Idle: below its perch it waits to climb; it gives up on a perch it cannot get below in time.
    private void Idle(double clock)
    {
        if (_perch is not { } perch)
        {
            if (Settles)
            {
                Stand();
            }
            else
            {
                Roam(clock);
            }

            return;
        }

        _perchBy ??= clock + _profile.Perch.GiveUpSeconds;
        if (LevelLength(perch.Ground - Crawler.Foot) <= ArriveDistance)
        {
            Stand();
            ClimbsTo = Crawler.Stands ? perch : null;
        }
        else if (clock >= _perchBy)
        {
            _perch = null;
        }
        else
        {
            Go(clock, perch.Ground, _profile.AlertSpeed, 0);
        }
    }

    private void Roam(double clock)
    {
        if (_roam is { } place && clock < _roamUntil && LevelLength(place - Crawler.Foot) > ArriveDistance)
        {
            Go(clock, place, _profile.IdleSpeed, 0);
            if (!Crawler.Blocked && _corners.Count > 0)
            {
                return;
            }
        }

        Stand();
        if (_roam is not null)
        {
            (_roam, _roamUntil) = (null, clock + Between(_profile.Roam.MinPauseSeconds, _profile.Roam.MaxPauseSeconds));
        }
        else if (clock >= _roamUntil)
        {
            for (int draw = 0; draw < RoamDraws && _roam is null; draw++)
            {
                _roam = _places.Draw(_home, 0, _profile.Roam.Radius) is { } drawn && LevelLength(drawn - Crawler.Foot) >= _profile.Roam.MinDistance ? drawn : null;
            }

            _roamUntil = clock + (_roam is null ? _profile.Roam.MinPauseSeconds : _profile.Roam.MaxSeconds);
        }
    }

    private void Stand()
    {
        (_goal, _corners, _stuck) = (null, [], false);
        Crawler.Walk(StepSeconds, null, 0, 0);
    }

    // Walks toward a place along the way there, and stops some distance before it.
    private void Go(double clock, Double3 place, double top, double stop)
    {
        if (LevelLength(place - Crawler.Foot) <= stop)
        {
            Stand();
            return;
        }

        if (clock >= _planAt && (_goal is not { } last || (place - last).LengthSquared() > MovedDistance * MovedDistance || Crawler.Blocked || _corners.Count == 0))
        {
            (_goal, _corner, _planAt) = (place, 0, clock + _profile.ReplanSeconds);
            _corners = _paths is null ? [place.ToVector3D()] : _paths.Find(Crawler.Foot.ToVector3D(), place.ToVector3D());
        }

        while (_corner < _corners.Count - 1 && LevelLength(Double3.From(_corners[_corner]) - Crawler.Foot) <= ArriveDistance)
        {
            _corner++;
        }

        if (_corner >= _corners.Count)
        {
            // No way there: it stays where it is until it looks again.
            Crawler.Walk(StepSeconds, null, 0, 0);
            return;
        }

        Double3 next = Double3.From(_corners[_corner]);
        double remaining = LevelLength(next - Crawler.Foot);
        for (int corner = _corner + 1; corner < _corners.Count; corner++)
        {
            remaining += LevelLength(Double3.From(_corners[corner]) - Double3.From(_corners[corner - 1]));
        }

        Crawler.Walk(StepSeconds, next, top, remaining - stop);
    }

    // The first place it draws with a ceiling above that it can climb to.
    private ArcPerch? ChoosePerch()
    {
        if (_collision is null || _profile.Perch.Radius <= 0)
        {
            return null;
        }

        ArcPerch? perch = Crawler.PerchAbove(_home);
        for (int draw = 0; draw < PerchDraws && perch is null; draw++)
        {
            perch = _places.Draw(_home, 0, _profile.Perch.Radius) is { } ground ? Crawler.PerchAbove(ground) : null;
        }

        return perch;
    }

    private static Double3? Known(Vector3D? place) => place is { } known ? Double3.From(known) : null;

    private double Between(double least, double most) => least + ((most - least) * _random.NextDouble());

    private static double LevelLength(Double3 way) => Math.Sqrt((way.X * way.X) + (way.Y * way.Y));
}
