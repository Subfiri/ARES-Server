using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// An ARC reacting to hits (see <see cref="ArcPhysicsProfile"/>): its rigid body under its hover controller
/// (<see cref="ArcHoverController"/>), run in the controller's fixed steps. It starts from the pose of the movement it takes
/// over from and heads for its destination at its recovery speed; each hit is an impulse at its impact point, after which
/// its controller rights it and holds it where it was hit (with its speed's extra push until it is back there when
/// <see cref="ArcPhysicsProfile.RecoveryPush"/>), turning back to the heading it had when it took over. Its collision sphere stops at what it flies into and slides along it. Where it
/// starts inside foliage it flies on through it, as its idle movement does; what else it starts inside pushes it out and never lets it deeper. Its pose lags one step behind, so that poses read
/// at any times follow it evenly; it carries its body's velocities, its thrusters' force levels (each thruster's force
/// as a share of the strongest thruster force of the last moments) and its hit alertness. Its thrusters can break
/// (<see cref="BreakThruster(string)"/>): it then keeps flying on the rest toward where it was heading or holding, never
/// calm again, and with too few left it falls. Without power (<see cref="PowerOff"/>, a wreck) it falls and tumbles under
/// gravity until it comes to rest, then sleeps where it lies (<see cref="Asleep"/>) until a hit wakes it. Once damaged it rubs on what it touches instead of sliding freely. Each advance lists
/// the impacts of its collision sphere (<see cref="Impacts"/>) and it keeps time of how long it has been stuck against
/// something and upside down, from its first broken thruster on once it has one. A pilot (<see cref="Pilot"/>) can steer it
/// instead of its hold, so that an engaged ARC flies on the same body and hits push it the same way. It is deterministic
/// for its seed.
/// </summary>
public sealed partial class ArcHitFlight
{
    private const double ToRadians = Math.PI / 180;
    private const double ToDegrees = 180 / Math.PI;

    // Most steps one advance runs, so a stalled server does not spend the next tick catching up.
    private const int MaxStepsPerAdvance = 90;

    // The strongest thruster force it measures its thrusters' force levels against starts at this (kg·cm/s²), takes any
    // stronger force a thruster pushes with, and fades by this factor each step; below the least it measures nothing.
    private const double InitialHighestForce = 10;
    private const double HighestForceFade = 0.993;
    private const double LeastHighestForce = 1e-4;

    // Each thruster's force share before its first step: that of its idle flight.
    private const double IdleThrusterShare = 0.5;

    // Sweeps of one step's move: to a surface, then sliding along up to two more; the gap kept from surfaces (centimetres).
    private const int SlidePasses = 3;
    private const double ContactGap = 1;

    // Sweeps of a step's move while it overlaps something (it may lean into several surfaces at once), and how fast it is
    // pushed out of what it overlaps (cm/s).
    private const int OverlappedPasses = 8;
    private const double PushOutSpeed = 100;

    // Back within its arrive distance of where it was hit and slower than this (cm/s), it holds there by its lean alone: the
    // extra push would keep it in place while its lean controller's accumulated error winds up a lean the other way, and it
    // would swing back and forth.
    private const double HoldingBelow = 50;

    private const CollisionChannel Channel = GameCollisionChannels.Minion;

    // Least speed into a surface that counts as an impact (cm/s).
    private const double LeastImpactSpeed = 1;

    // Friction of a damaged ARC against what it touches: the speed along a surface it loses is this share of the speed
    // into the surface it is stopped from.
    private const double Friction = 0.6;

    // Staying within the stuck radius (centimetres) of where it came to touch something counts as stuck, through breaks in
    // the touching of up to the stuck grace (seconds), so a broken ARC thrashing on the ground is stuck too. Touching
    // something slower than the rest speed (cm/s) and turning slower than the rest spin (degrees per second) for the rest
    // time (seconds) counts as at rest.
    private const double StuckRadius = 100;
    private const double StuckGrace = 0.5;
    private const double RestSpeed = 5;
    private const double RestSpin = 5;
    private const double RestSeconds = 0.5;

    private readonly ArcPhysicsProfile _physics;
    private readonly ArcHoverController _controller;
    private readonly ArcHoverSpeed _speed;
    private readonly Double3 _centerOfMass;
    private readonly double _radius;
    private readonly double _arriveDistance;
    private readonly double _stepSeconds;
    private readonly double _facing;
    private readonly CollisionWorld? _collision;

    private readonly double[] _thrusterShares;
    private readonly Double3 _destination;
    private readonly IReadOnlyList<ArcThruster> _thrusters;
    private readonly List<ArcImpact> _impacts = [];

    private Double3? _hold;
    private Double3 _previousLocation;
    private Quaternion _previousOrientation;
    private Double3 _previousVelocity;
    private Double3 _previousSpin;
    private double _highestForce = InitialHighestForce;
    private double _time;
    private double _lastHitAt;
    private double? _clock;
    private double _now;
    private double _restingSeconds;
    private Double3? _stuckAt;
    private double _untouchedSeconds;

    /// <summary>Takes over an ARC at a pose.</summary>
    /// <param name="profile">How it moves; its <see cref="ArcMovementProfile.Physics"/> shapes its body and controller.</param>
    /// <param name="pose">Where it is and how it moves: its location, rotation, velocity and angular velocity.</param>
    /// <param name="destination">Where it heads, as a location of the actor, in world centimetres.</param>
    /// <param name="collision">The map's collision, or null to fly through everything.</param>
    /// <param name="clock">Raid clock at the pose, in seconds, or null to take the time of the first <see cref="Advance"/>.</param>
    /// <param name="seed">Seed of its thrust noise.</param>
    public ArcHitFlight(ArcMovementProfile profile, ArcPose pose, Vector3D destination, CollisionWorld? collision, double? clock, int seed)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _physics = profile.Physics;
        ArcHoverTuning tuning = ArcHoverTuning.From(_physics);
        _stepSeconds = tuning.StepSeconds;
        _speed = new ArcHoverSpeed(_physics.RecoverySpeed.MaxLean, _physics.RecoverySpeed.RotationSpeed, _physics.RecoverySpeed.AdditionalForce);
        _centerOfMass = Double3.From(_physics.CenterOfMass);
        _radius = profile.BodyRadius;
        _corners = ArcBodyCorners.Of(_physics, wreck: false);
        _arriveDistance = profile.ArriveDistance;
        _collision = collision;
        _facing = pose.Yaw * ToDegrees;
        _controller = new ArcHoverController(tuning, pose.Location, _facing, seed);
        ArcRigidBody body = _controller.Body;
        body.Orientation = ArcHoverMath.FromRotator(new Rotator(pose.Pitch * ToDegrees, pose.Yaw * ToDegrees, pose.Roll * ToDegrees));
        body.Position = (Double3.From(pose.Location) + ArcHoverMath.Rotate(body.Orientation, _centerOfMass)).ToVector3D();
        body.Velocity = pose.Velocity;
        body.AngularVelocity = pose.AngularVelocity;
        _destination = Double3.From(destination);
        _previousLocation = Location();
        _previousOrientation = body.Orientation;
        _previousVelocity = Double3.From(pose.Velocity);
        _previousSpin = Double3.From(pose.AngularVelocity);
        _thrusters = tuning.Thrusters;
        _thrusterShares = new double[tuning.Thrusters.Count];
        Array.Fill(_thrusterShares, IdleThrusterShare);
        (_clock, _now) = (clock, clock ?? 0);
        _lastHitAt = double.NegativeInfinity;
    }

    /// <summary>
    /// What steers it each step in place of holding where it was hit or heading for its destination (an engaged flight,
    /// <see cref="ArcEngagedFlight"/>), or null. A hit still pushes it; its pilot then steers it on from where it was pushed.
    /// </summary>
    internal IArcPilot? Pilot { get; set; }

    /// <summary>Its rigid body: where it is and how it moves now (its centre of mass, not its actor's location).</summary>
    public ArcRigidBody Body => _controller.Body;

    /// <summary>Hits it has taken.</summary>
    public int Hits { get; private set; }

    /// <summary>How many thrusters it has.</summary>
    public int Thrusters => _thrusters.Count;

    /// <summary>How many of its thrusters are broken.</summary>
    public int BrokenThrusters => _controller.BrokenThrusters;

    /// <summary>Whether its thrusters still push (until <see cref="PowerOff"/>).</summary>
    public bool Powered => _controller.Powered;

    /// <summary>The share of its thrusters' force it has: less than 1 while it is stunned, when it is not calm either.</summary>
    public double Thrust
    {
        get => _controller.Thrust;
        internal set => _controller.Thrust = value;
    }

    /// <summary>
    /// The impacts of its collision sphere during the last <see cref="Advance"/>, in order; each step's impacts with a speed
    /// into the surface of at least 1 cm/s.
    /// </summary>
    public IReadOnlyList<ArcImpact> Impacts => _impacts;

    /// <summary>Whether its collision sphere touched something in its last step.</summary>
    public bool Touching { get; private set; }

    /// <summary>
    /// What its collision sphere overlapped deepest at the start of its last step, foliage aside, or null. It is pushed out
    /// of it, and flies into nothing else meanwhile.
    /// </summary>
    public ArcOverlap? Overlap { get; private set; }

    /// <summary>
    /// How long it has stayed within a metre of where it came to touch something, touching it but for breaks of at most half
    /// a second, in seconds (0 when it is not).
    /// </summary>
    public double StuckSeconds { get; private set; }

    /// <summary>Whether it is upside down: its up axis points below the horizon.</summary>
    public bool UpsideDown => _controller.Body.Up.Z < 0;

    /// <summary>How long it has been upside down without a break, in seconds (0 when it is not).</summary>
    public double UpsideDownSeconds { get; private set; }

    /// <summary>How far it tilts from level, in degrees (0 level, 180 upside down).</summary>
    public double Tilt => Math.Acos(Math.Clamp(_controller.Body.Up.Z, -1, 1)) * ToDegrees;

    /// <summary>
    /// Whether it has come to rest: for half a second it has touched something while moving slower than 5 cm/s and turning
    /// slower than 5 degrees per second.
    /// </summary>
    public bool AtRest => _restingSeconds >= RestSeconds;

    /// <summary>
    /// Whether it sleeps: without power it came to rest, so it lies still where it is, its pose and velocities frozen and
    /// at nothing, until a hit wakes it. Its stuck, upside-down and rest times run on while it sleeps.
    /// </summary>
    public bool Asleep { get; private set; }

    /// <summary>
    /// Whether it may go back to its idle movement: none of its thrusters is broken and it has power, no hit for
    /// <see cref="ArcPhysicsProfile.CalmSeconds"/>, and it turns slower than <see cref="ArcPhysicsProfile.SettledSpin"/> and
    /// tilts less than <see cref="ArcPhysicsProfile.SettledTilt"/>.
    /// </summary>
    public bool Calm
    {
        get
        {
            if (Damaged || Thrust < 1)
            {
                return false;
            }

            ArcRigidBody body = _controller.Body;
            double spin = body.AngularVelocityVector.Length() * ToDegrees;
            double tilt = Math.Acos(Math.Clamp(body.Up.Z, -1, 1)) * ToDegrees;
            return _time - _lastHitAt >= _physics.CalmSeconds && spin < _physics.SettledSpin && tilt < _physics.SettledTilt;
        }
    }

    /// <summary>
    /// Where it is at the time of its last <see cref="Advance"/>: between its last two steps, one step behind, with its body's
    /// velocities between those steps, its thrusters' force levels and its hit alertness.
    /// </summary>
    public ArcPose Pose
    {
        get
        {
            double share = _clock is { } clock ? Math.Clamp((_now - clock) / _stepSeconds, 0, 1) : 1;
            Double3 location = _previousLocation + ((Location() - _previousLocation) * share);
            ArcRigidBody body = _controller.Body;
            Rotator rotation = ArcHoverMath.ToRotator(Blend(_previousOrientation, body.Orientation, share));
            Double3 velocity = _previousVelocity + ((body.VelocityVector - _previousVelocity) * share);
            Double3 spin = _previousSpin + ((body.AngularVelocityVector - _previousSpin) * share);
            return new ArcPose(location.ToVector3D(), velocity.ToVector3D(), rotation.Yaw * ToRadians, rotation.Pitch * ToRadians, true, rotation.Roll * ToRadians,
                spin.ToVector3D(), ArcTransform.ThrusterForces(_thrusterShares));
        }
    }

    /// <summary>
    /// A hit: an impulse at a point, at once; from then on it holds where it was hit. A point farther from its centre of
    /// mass than its body radius is taken at that radius. A hit wakes it when it sleeps.
    /// </summary>
    /// <param name="point">Where it was hit, in world centimetres.</param>
    /// <param name="direction">The way the hit pushes (any length).</param>
    /// <param name="impulse">The impulse, in kg·cm/s.</param>
    /// <returns>False when the hit has no direction or no impulse and so does nothing.</returns>
    public bool Hit(Vector3D point, Vector3D direction, double impulse)
    {
        Double3 along = ArcHoverMath.SafeNormal(Double3.From(direction));
        if (along.LengthSquared() == 0 || !(impulse > 0) || !double.IsFinite(impulse))
        {
            return false;
        }

        ArcRigidBody body = _controller.Body;
        Double3 center = body.PositionVector;
        Double3 offset = Double3.From(point) - center;
        if (offset.Length() > _radius)
        {
            offset *= _radius / offset.Length();
        }

        Asleep = false;
        body.AddImpulseAtLocation((along * impulse).ToVector3D(), (center + offset).ToVector3D());
        _hold = center;
        _lastHitAt = _time;
        Hits++;
        return true;
    }

    /// <summary>Wakes it up, when it slept on placed bodies that are gone: it falls.</summary>
    /// <param name="gone">The bodies, by index in the map's placements.</param>
    /// <returns>Whether it falls.</returns>
    public bool DropFrom(IReadOnlyList<int> gone)
    {
        Double3 at = _controller.Body.PositionVector;
        if (!Asleep || !ArcSliding.LayOn(_collision, gone, at, at, _radius))
        {
            return false;
        }

        (Asleep, _restingSeconds) = (false, 0);
        return true;
    }

    // Whether a thruster is broken or it has no power.
    private bool Damaged => _controller.BrokenThrusters > 0 || !_controller.Powered;

    /// <summary>
    /// Breaks the thruster on a bone for good: from the next step it pushes no more, the others share its work, and the ARC
    /// stays under this flight.
    /// </summary>
    /// <param name="bone">The bone of the thruster's part.</param>
    /// <returns>False when no thruster sits on that bone or it was broken already.</returns>
    public bool BreakThruster(string bone)
    {
        ArgumentNullException.ThrowIfNull(bone);
        for (int i = 0; i < _thrusters.Count; i++)
        {
            if (string.Equals(_thrusters[i].Bone, bone, StringComparison.Ordinal))
            {
                return BreakThruster(i);
            }
        }

        return false;
    }

    /// <summary>
    /// Breaks a thruster for good (see <see cref="BreakThruster(string)"/>); the first one to break starts its stuck and
    /// upside-down times over.
    /// </summary>
    /// <param name="index">The thruster, in the order of <see cref="ArcPhysicsProfile.Thrusters"/>.</param>
    /// <returns>False when it was broken already.</returns>
    public bool BreakThruster(int index)
    {
        bool first = _controller.BrokenThrusters == 0;
        if (!_controller.BreakThruster(index))
        {
            return false;
        }

        if (first)
        {
            StartTimesOver();
        }

        return true;
    }

    /// <summary>Starts its stuck and upside-down times over.</summary>
    internal void StartTimesOver() => (_stuckAt, StuckSeconds, UpsideDownSeconds) = (null, 0, 0);

    /// <summary>Whether a thruster is broken.</summary>
    /// <param name="index">The thruster, in the order of <see cref="ArcPhysicsProfile.Thrusters"/>.</param>
    public bool IsThrusterBroken(int index) => _controller.IsBroken(index);

    /// <summary>
    /// Cuts its power for good (a wreck): from the next step its thrusters push no more and it falls and tumbles under
    /// gravity, rubbing on what it hits, until it comes to rest (<see cref="AtRest"/>) on what is left of its body.
    /// </summary>
    public void PowerOff()
    {
        _controller.PowerOff();
        _corners = ArcBodyCorners.Of(_physics, wreck: true);
    }

    /// <summary>Moves it on to a time on the raid clock; without a clock, the first call only sets it.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Advance(double now)
    {
        _now = now;
        _impacts.Clear();
        if (_clock is not { } clock)
        {
            _clock = now;
            return;
        }

        int steps = 0;
        while (clock + _stepSeconds <= now && steps < MaxStepsPerAdvance)
        {
            clock += _stepSeconds;
            Step(clock);
            steps++;
        }

        _stepsAdvanced = steps;
        _clock = steps == MaxStepsPerAdvance ? now : clock;
    }

    private void Step(double clock)
    {
        if (Asleep)
        {
            _time += _stepSeconds;
            KeepTime();
            return;
        }

        ArcRigidBody body = _controller.Body;
        Double3 startVelocity = body.VelocityVector;
        _previousLocation = Location();
        _previousOrientation = body.Orientation;
        _previousVelocity = body.VelocityVector;
        _previousSpin = body.AngularVelocityVector;
        Double3 before = body.PositionVector;
        Stepping(before);
        _controller.Step(Steering(before, clock));
        Touching = false;
        Lie(before, Collide(before, startVelocity, clock), clock);
        MeasureThrusters();
        _time += _stepSeconds;
        KeepTime();
        if (!_controller.Powered && AtRest)
        {
            Sleep();
        }
    }

    // What steers it this step: its pilot, else where it holds or heads. A pilot's destination is a location of the actor,
    // taken to its centre of mass.
    private ArcHoverInput Steering(Double3 before, double clock)
    {
        ArcRigidBody body = _controller.Body;
        Double3 centerOffset = ArcHoverMath.Rotate(body.Orientation, _centerOfMass);
        if (Pilot is { } pilot)
        {
            ArcHoverInput steer = pilot.Steer(new ArcPilotState(before - centerOffset, body.VelocityVector, body.Rotation.Yaw, clock));
            return steer with { MoveDestination = (Double3.From(steer.MoveDestination) + centerOffset).ToVector3D() };
        }

        if (_hold is { } hold)
        {
            Double3 toHold = hold - before;
            Double3 velocity = body.VelocityVector;
            bool returning = Math.Sqrt((toHold.X * toHold.X) + (toHold.Y * toHold.Y)) > _arriveDistance
                || Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y)) > HoldingBelow;
            return new ArcHoverInput(hold.ToVector3D(), _facing, _speed, _physics.RecoveryPush && returning);
        }

        Double3 destination = _destination + centerOffset;
        Double3 toDestination = destination - before;
        bool moving = Math.Sqrt((toDestination.X * toDestination.X) + (toDestination.Y * toDestination.Y)) > _arriveDistance;
        return new ArcHoverInput(destination.ToVector3D(), _facing, _speed, moving);
    }

    // Falls asleep where it lies: still, its pose no longer blending from the step before.
    private void Sleep()
    {
        ArcRigidBody body = _controller.Body;
        body.Velocity = default;
        body.AngularVelocity = default;
        (_previousLocation, _previousOrientation, _previousVelocity, _previousSpin) = (Location(), body.Orientation, default, default);
        Asleep = true;
    }

    // How long it has been stuck, upside down and at rest.
    private void KeepTime()
    {
        ArcRigidBody body = _controller.Body;
        double speed = body.VelocityVector.Length();
        Double3 at = body.PositionVector;
        _untouchedSeconds = Touching ? 0 : _untouchedSeconds + _stepSeconds;
        if (_untouchedSeconds > StuckGrace || (Touching && (_stuckAt is not { } since || (at - since).Length() > StuckRadius)))
        {
            (_stuckAt, StuckSeconds) = (Touching ? at : null, 0);
        }
        else if (_stuckAt is not null)
        {
            StuckSeconds += _stepSeconds;
        }
        UpsideDownSeconds = UpsideDown ? UpsideDownSeconds + _stepSeconds : 0;
        bool resting = (Touching || Leaning) && RestingSpeed(speed) < RestSpeed && body.AngularVelocityVector.Length() * ToDegrees < RestSpin;
        _restingSeconds = resting ? _restingSeconds + _stepSeconds : 0;
    }

    // Each thruster's force as a share of the strongest thruster force of the last moments, which then fades.
    private void MeasureThrusters()
    {
        IReadOnlyList<double> forces = _controller.ThrusterForces;
        for (int i = 0; i < _thrusterShares.Length; i++)
        {
            _highestForce = Math.Max(forces[i], _highestForce);
            if (_highestForce > LeastHighestForce)
            {
                _thrusterShares[i] = forces[i] / _highestForce;
            }
        }

        _highestForce *= HighestForceFade;
    }

    // Takes back the part of the step's move that went into the world, and the velocity into what it touched (with friction
    // once damaged); each surface it meets is an impact at the speed into it it came in with at the start of the step. What
    // no surface stopped of that velocity is left.
    private Double3 Collide(Double3 before, Double3 startVelocity, double clock)
    {
        ArcRigidBody body = _controller.Body;
        Double3 rest = body.PositionVector - before;
        if (_collision is null || rest.LengthSquared() < 1e-6)
        {
            return startVelocity;
        }

        Double3 total = default;
        Double3 at = before;
        Double3 velocity = body.VelocityVector;
        Double3 incoming = startVelocity;
        bool rubs = Damaged;
        if (Overlapped(before) is { } overlapped)
        {
            // What it overlaps pushes it out, gently.
            Double3 away = Double3.From(overlapped.Normal);
            rest -= away * Math.Min(0, Double3.Dot(rest, away));
            rest += away * Math.Min(overlapped.PenetrationDepth + ContactGap, PushOutSpeed * _stepSeconds);
        }

        int passes = Overlap is null ? SlidePasses : OverlappedPasses;
        for (int pass = 0; pass < passes && rest.LengthSquared() > 1e-6; pass++)
        {
            if (Meets(_collision, at, at + rest) is not { } hit)
            {
                total += rest;
                break;
            }

            Double3 normal = Double3.From(hit.Normal);
            double length = rest.Length();
            Double3 travel = rest * (Math.Max(0, hit.Distance - ContactGap) / length);
            (total, at, rest) = (total + travel, at + travel, rest - travel);
            double into = Double3.Dot(rest, normal);
            if (into < 0)
            {
                rest -= normal * into;
            }

            Touching = true;
            double impact = -Double3.Dot(incoming, normal);
            if (!hit.StartPenetrating && impact >= LeastImpactSpeed)
            {
                _impacts.Add(new ArcImpact(clock, (at - (normal * Girth)).ToVector3D(), normal.ToVector3D(), impact, _collision.HitName(hit)));
                incoming += normal * impact;
            }

            double against = Double3.Dot(velocity, normal);
            if (against >= 0)
            {
                continue;
            }

            velocity -= normal * against;
            if (rubs)
            {
                velocity = Rub(velocity, normal, -against);
            }
        }

        body.Position = (before + total).ToVector3D();
        body.Velocity = velocity.ToVector3D();
        return incoming;
    }

    // What it overlaps deepest where it is (foliage aside), or null; noted in its overlap.
    private CollisionHit? Overlapped(Double3 at)
    {
        CollisionHit? found = _collision is null || !Starts(_collision, at, Girth) ? null
            : _collision.WithoutFoliage.SweepSphere(at.ToVector3D(), (at + ArcHoverMath.Up).ToVector3D(), Girth, Channel, CollisionComplexity.Simple);
        CollisionHit? deepest = found is { StartPenetrating: true } ? found : null;
        Overlap = deepest is { } hit ? new ArcOverlap(hit.PenetrationDepth, _collision!.HitName(hit)) : null;
        return deepest;
    }

    // Whether a sphere overlaps something at a point.
    private static bool Starts(CollisionWorld world, Double3 at, double radius) =>
        world.SweepSphere(at.ToVector3D(), (at + ArcHoverMath.Up).ToVector3D(), radius, Channel, CollisionComplexity.Simple) is { StartPenetrating: true };

    // The first thing that stops its collision sphere on a straight move, or null. Where it already overlaps something, it
    // flies on through foliage, and a surface it overlaps only stops it from going deeper; everything else stops it as
    // always, so that leaning into one thing never lets it through another.
    private CollisionHit? Meets(CollisionWorld world, Double3 from, Double3 to)
    {
        CollisionHit? found = world.SweepSphere(from.ToVector3D(), to.ToVector3D(), Girth, Channel, CollisionComplexity.Simple);
        return found is { StartPenetrating: true }
            ? world.WithoutFoliage.SweepSphereOut(from.ToVector3D(), to.ToVector3D(), Girth, Channel, CollisionComplexity.Simple)
            : found;
    }

    // The velocity after rubbing along a surface: its part along the surface loses the friction share of the speed it was
    // stopped from going into it, down to nothing.
    private static Double3 Rub(Double3 velocity, Double3 normal, double stopped)
    {
        Double3 along = velocity - (normal * Double3.Dot(velocity, normal));
        double speed = along.Length();
        double loss = Math.Min(speed, Friction * stopped);
        return speed > 0 ? velocity - (along * (loss / speed)) : velocity;
    }

    // Its actor's location: its centre of mass less its offset.
    private Double3 Location()
    {
        ArcRigidBody body = _controller.Body;
        return body.PositionVector - ArcHoverMath.Rotate(body.Orientation, _centerOfMass);
    }

    // The rotation a share of the way from one to another (normalized linear blend along the shorter way).
    private static Quaternion Blend(Quaternion from, Quaternion to, double share)
    {
        double sign = (from.X * to.X) + (from.Y * to.Y) + (from.Z * to.Z) + (from.W * to.W) < 0 ? -1 : 1;
        return ArcHoverMath.Normalize(new Quaternion(
            from.X + (((sign * to.X) - from.X) * share),
            from.Y + (((sign * to.Y) - from.Y) * share),
            from.Z + (((sign * to.Z) - from.Z) * share),
            from.W + (((sign * to.W) - from.W) * share)));
    }
}

/// <summary>Steers a hovering ARC's body (<see cref="ArcHitFlight.Pilot"/>), asked once per step of its controller.</summary>
internal interface IArcPilot
{
    /// <summary>What steers it this step; its destination is a location of the actor, in world centimetres.</summary>
    /// <param name="state">Where it is at the start of the step.</param>
    ArcHoverInput Steer(ArcPilotState state);
}

/// <summary>Where a piloted ARC is at the start of a step of its controller.</summary>
/// <param name="Location">Its actor's location, in world centimetres.</param>
/// <param name="Velocity">Its body's velocity, in cm/s.</param>
/// <param name="Yaw">Its body's heading, in degrees.</param>
/// <param name="Clock">Raid clock at the end of the step, in seconds.</param>
internal readonly record struct ArcPilotState(Double3 Location, Double3 Velocity, double Yaw, double Clock);

/// <summary>What a flying ARC's collision sphere overlaps.</summary>
/// <param name="Depth">How deep it overlaps it, in centimetres.</param>
/// <param name="Name">What it is (see <see cref="CollisionWorld.HitName"/>).</param>
public readonly record struct ArcOverlap(double Depth, string Name);

/// <summary>An impact of a flying ARC's collision sphere on the world.</summary>
/// <param name="Time">Raid clock at the end of the step it happened in, in seconds.</param>
/// <param name="Point">Where its collision sphere touched, in world centimetres.</param>
/// <param name="Normal">The surface's normal there (unit length, away from the surface).</param>
/// <param name="Speed">How fast it came into the surface along the normal, in cm/s.</param>
/// <param name="Struck">What it hit (see <see cref="CollisionWorld.HitName"/>).</param>
public readonly record struct ArcImpact(double Time, Vector3D Point, Vector3D Normal, double Speed, string Struck);
