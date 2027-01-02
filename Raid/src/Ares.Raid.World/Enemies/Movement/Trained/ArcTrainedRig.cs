using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>
/// The body of an ARC that learned to walk (<see cref="ArcTrainedWalker"/>): physics moves it, and where its orders lead it to
/// is only what it is told. It is as slow on a slope and as far off its way as its legs make it. Without strength it drops,
/// and dead it falls apart no further than its joints go.
/// </summary>
internal sealed class ArcTrainedRig : IArcJumper
{
    private const double Degrees = 180 / Math.PI;

    // It turns on the spot toward what is farther off than this, in degrees, until it is within what it learned to call facing it.
    private const double TurnFrom = 20;

    // Ground is looked for this far below its middle, in centimetres.
    private const double GroundReach = 1000;

    // Where it is put it stands this far over the ground, in centimetres, and drops onto it.
    private const double PutRoom = 2;

    // What faces up at least this much is ground, and no wall.
    private const double LeastGround = 0.5;

    // How far from it something it only faces counts as being, in centimetres.
    private const double FocusDistance = 2000;

    // It always sways a little where it stands, as long as it may be seen. Otherwise it stops once it stood for so long, in
    // seconds, without getting farther than this from where it was (centimetres) or turning faster (radians per second).
    private const double StillSeconds = 1;
    private const double StillDistance = 20;
    private const double StillSpin = 0.5;

    // Something holds it up when it gets less far than this in so long, in centimetres and seconds.
    private const double HeldDistance = 50;
    private const double HeldSeconds = 2;

    // In the air it turns upright and to where it jumps: so fast for each radian it is off, and at most this fast, in radians per second.
    private const double UprightPull = 15;
    private const double MostUpright = 6 * Math.PI;
    private const double YawPull = 10;
    private const double MostYaw = 3 * Math.PI;

    // How it comes down: how fast it loses its speed along the ground (a share per second), and the speed downward from which
    // nothing but its weight pulls it. It has landed once its parts touched something so many times, or after so long.
    private const double JumpBraking = 3;
    private const double FallSpeed = 1000;
    private const int LandingTouches = 10;
    private const double MostLandingSeconds = 5;
    private const double LandingReach = 6000;

    // It fell out of the map when it touches nothing for so long, in seconds.
    private const double MostFallSeconds = 20;

    // A wreck lies still when it stays slower than this (centimetres and radians per second) for so long, or after so long at last.
    private const double RestSpeed = 15;
    private const double RestSpin = 0.1;
    private const double RestSeconds = 0.5;

    private readonly ArcWalkingProfile _profile;
    private readonly CollisionWorld? _collision;
    private readonly ArcWalkable _walkable;
    private readonly ArcSurroundings _surroundings;
    private readonly ArcJointedBody _body;
    private readonly ArcLeg[] _legs;
    private readonly ArcLegPose[] _poses;

    // The fastest it learned to go at its walk and at all, and how near the way to something it has learned to call facing it, in degrees.
    private readonly double _walkSpeed;
    private readonly double _mostSpeed;
    private readonly double _facing;

    private int _lost;
    private double _floor;
    private bool _turning;
    private double _quiet;
    private Double3 _quietAt;
    private Double3 _heldAt;
    private double _heldFor;
    private double _falling;
    private double _dead;
    private double _resting;
    private ArcJumpPlan _jump;
    private double _flown;
    private int _landings;

    /// <summary>Makes the body of an ARC.</summary>
    /// <param name="profile">How it is to walk.</param>
    /// <param name="gaits">The ways it learned to walk.</param>
    /// <param name="scratch">Room for its networks to work in.</param>
    /// <param name="collision">The map's collision, or null for level ground where it starts.</param>
    /// <param name="paths">The ground its size can walk on, or null when it may walk anywhere.</param>
    /// <param name="seed">Seed of where it looks.</param>
    public ArcTrainedRig(ArcWalkingProfile profile, ArcTrainedGaits gaits, ArcWalkScratch scratch, CollisionWorld? collision, IGroundPaths? paths, int seed)
    {
        (_profile, _collision, _walkable) = (profile, collision, new ArcWalkable(collision, paths, profile.BodyRadius));
        _surroundings = new ArcSurroundings(collision, 0);
        Walker = new ArcTrainedWalker(gaits, _surroundings, scratch, new Random(seed));
        _body = Walker.Body;
        IReadOnlyList<ArcWalkerBody> bodies = gaits.Frame.Walker.Bodies;
        _legs = [.. gaits.Frame.Limbs.Select(limb => new ArcLeg(bodies.First(body => body.PartId == limb.Upper), bodies.First(body => body.PartId == limb.Lower)))];
        _poses = new ArcLegPose[_legs.Length];
        (_walkSpeed, _mostSpeed) = (gaits.WalkSpeed, gaits.MostSpeed);
        Sidesteps = gaits.Choose(ArcTrainedGait.Walk, maimed: false).Walk.Senses.Any(static sense => sense is ArcPaceSense { Way: true, Facing: true });
        Neck = _body.Neck is { } neck ? new ArcNeck(_body, neck) : null;
        _facing = gaits.Choose(ArcTrainedGait.Stand, maimed: false).Walk.Senses.OfType<ArcTurnStuckSense>().Select(static sense => sense.Facing).FirstOrDefault(TurnFrom / 2);
        Place(default, 0);
    }

    /// <inheritdoc/>
    public Double3 Location => _body.Place;

    /// <inheritdoc/>
    public Quaternion Turn => _body.Turn;

    /// <inheritdoc/>
    public Double3 Velocity => AtRest ? default : _body.Velocity;

    /// <inheritdoc/>
    public Double3 Spin => AtRest ? default : _body.Spin;

    /// <inheritdoc/>
    public Double3 Ground => _body.Place with { Z = _floor };

    /// <inheritdoc/>
    public Double3 Start => _walkable.Nearest(Ground) ?? Ground;

    /// <inheritdoc/>
    public Double3 Ahead => ArcHoverMath.SafeNormal2D(ArcHoverMath.Rotate(_body.Turn, new Double3(1, 0, 0)));

    /// <inheritdoc/>
    public bool Astray => _walkable.Astray(Ground);

    /// <inheritdoc/>
    public IReadOnlyList<ArcLeg> Legs => _legs;

    /// <inheritdoc/>
    public IReadOnlyList<ArcLegPose> Poses => _poses;

    /// <inheritdoc/>
    public bool Still => _quiet >= StillSeconds;

    /// <inheritdoc/>
    /// <remarks>It has no fixed stride.</remarks>
    public (double Phase, double Seconds) Cycle => (0, 1);

    /// <inheritdoc/>
    public bool Blocked => _heldFor >= HeldSeconds;

    /// <inheritdoc/>
    public bool Airborne { get; private set; }

    /// <inheritdoc/>
    public bool Lost => _falling > MostFallSeconds;

    /// <inheritdoc/>
    public double LegsLeft => 1 - ((double)_lost / _legs.Length);

    /// <inheritdoc/>
    public double SpeedLeft => _lost == 0 ? 1 : _profile.Limps[Math.Min(_lost, _profile.Limps.Count) - 1].Speed;

    /// <inheritdoc/>
    public double Tilt => Math.Acos(Math.Clamp(ArcHoverMath.Rotate(_body.Turn, ArcHoverMath.Up).Z, -1, 1)) * Degrees;

    /// <inheritdoc/>
    public bool AtRest => _resting >= RestSeconds || _dead >= MostFallSeconds;

    /// <summary>Whether it learned to face something else than where it walks to.</summary>
    public bool Sidesteps { get; }

    /// <summary>What holds its head, or null for an ARC whose head is part of its body.</summary>
    public ArcNeck? Neck { get; }

    /// <summary>What moves it by itself.</summary>
    public ArcTrainedWalker Walker { get; }

    /// <summary>How far ahead on its way the place is to be that it is told to walk toward.</summary>
    /// <param name="speed">How fast it is to go, in centimetres per second.</param>
    /// <returns>The distance, in centimetres.</returns>
    public double LookAhead(double speed) => Walker.WalkOf(GaitAt(speed)).Ahead.Most;

    /// <inheritdoc/>
    public bool Stands(int leg) => _body.Limbs[leg].HasLower && _body.Touches[ArcWalkerFrame.LowerOf(leg)].Touching;

    /// <inheritdoc/>
    public ArcFooting Footing(int leg) => new(_poses[leg].Foot);

    /// <inheritdoc/>
    public (Double3 Place, Quaternion Turn)? LegPart(int partId)
    {
        int body = Array.IndexOf(Walker.Frame.Parts, partId, 1, 2 * _legs.Length);
        return body > 0 ? (_body.Places[body], _body.Turns[body]) : null;
    }

    /// <inheritdoc/>
    public Double3? Standable(Double3 place, double reach) => _walkable.Standable(Ground, place, reach);

    /// <inheritdoc/>
    public void Place(Double3 ground, double yaw)
    {
        (_surroundings.Level, _floor) = (ground.Z, ground.Z);
        Quaternion turn = ArcHoverMath.FromRotator(new Rotator(0, yaw, 0));
        Double3 middle = ground + (ArcHoverMath.Up * _profile.Height);
        Walker.Put(middle, turn);

        // As high as the ground under its highest foot needs it.
        double lift = double.NegativeInfinity;
        for (int leg = 0; leg < _legs.Length; leg++)
        {
            Double3 foot = _body.FootOf(leg);
            lift = Math.Max(lift, GroundAt(foot, middle) - foot.Z);
        }

        Walker.Put(middle + (ArcHoverMath.Up * (lift + PutRoom)), turn);
        (_quiet, _heldFor, _falling, _dead, _resting, _heldAt, Airborne, _turning) = (0, 0, 0, 0, 0, _body.Place, false, false);
        Settle();
    }

    /// <inheritdoc/>
    public void Step(double seconds, ArcStrideOrder order)
    {
        bool rests = order is { Place: null, Weak: false, Rests: true };
        if (rests && Still)
        {
            return;
        }

        Walker.Limp = order.Weak;

        // Lost legs slow it down by themselves, until it has too few to get anywhere.
        ArcWalkGoal goal = order.Place is { } place && SpeedLeft > 0 ? Go(place, order.Speed, order.Face) : Stand(order.Face);
        Walker.Tick(goal, seconds);
        if (rests && !_turning && IsCalm(_quietAt, StillDistance, StillSpin))
        {
            _quiet += seconds;
        }
        else
        {
            (_quiet, _quietAt) = (0, _body.Place);
        }

        if (Still)
        {
            _body.Stop();
        }

        if (order.Place is null || ((_body.Place - _heldAt) with { Z = 0 }).Length() > HeldDistance)
        {
            (_heldAt, _heldFor) = (_body.Place, 0);
        }
        else
        {
            _heldFor += seconds;
        }

        _falling = Touches() > 0 ? 0 : _falling + seconds;
        Settle();
    }

    /// <inheritdoc/>
    public void Break(Func<int, bool> attached)
    {
        foreach (ArcLimb limb in _body.Limbs)
        {
            limb.HasUpper = limb.HasUpper && attached(limb.Frame.Upper);
            limb.HasLower = limb is { HasLower: true, HasUpper: true } && attached(limb.Frame.Lower);
        }

        (_lost, _quiet) = (_body.Limbs.Count(static limb => !limb.HasLower), 0);
    }

    /// <inheritdoc/>
    public bool Frees(ArcJumpPlan plan)
    {
        if (_walkable.Everywhere || _collision is null)
        {
            return true;
        }

        // It loses the rest of its speed over the ground on its way down.
        Double3 over = plan.Top + ((plan.Velocity with { Z = 0 }) * (1 / JumpBraking));
        return _collision.Raycast(over.ToVector3D(), -System.Numerics.Vector3.UnitZ, LandingReach, GameCollisionChannels.Minion, CollisionComplexity.Simple) is { Distance: > 0 } ground
            && _walkable.HasRoom(Double3.From(ground.Point))
            && (plan with { Landing = Double3.From(ground.Point) }).Fits(_collision, Location, _profile.Height);
    }

    /// <inheritdoc/>
    public void Jump(ArcJumpPlan plan)
    {
        (_jump, _flown, _landings, Airborne, _quiet, _heldFor) = (plan, 0, 0, true, 0, 0);
        _body.Velocity = plan.Velocity;
    }

    /// <summary>Pushes it: all of it goes faster at once.</summary>
    /// <param name="change">How much, and which way, in centimetres per second.</param>
    public void Push(Double3 change)
    {
        _body.Velocity += change;
        _quiet = 0;
    }

    /// <inheritdoc/>
    public void Fly(double seconds)
    {
        _flown += seconds;
        bool falls = _flown > _jump.RiseSeconds;
        Double3 velocity = _body.Velocity;
        if (falls)
        {
            double pull = velocity.Z > -FallSpeed ? 1 + _jump.FallFactor : 1;
            _body.Pull = new Double3(-JumpBraking * velocity.X, -JumpBraking * velocity.Y, -ArcJointedBody.Gravity * pull);
        }
        else
        {
            TurnUpright();
        }

        Walker.Limp = false;
        Walker.Tick(Stand(null), seconds);
        _body.Pull = new Double3(0, 0, -ArcJointedBody.Gravity);
        int touches = Touches();
        _landings += falls ? touches : 0;
        _falling = touches > 0 ? 0 : _falling + seconds;
        if (_landings >= LandingTouches || (_flown > _jump.RiseSeconds + MostLandingSeconds && touches > 0))
        {
            Airborne = false;
        }

        Settle();
    }

    /// <inheritdoc/>
    public void Fall(double seconds)
    {
        if (AtRest)
        {
            return;
        }

        Airborne = false;
        _dead += seconds;
        _body.Drives = ArcJointDrives.Slack;
        _body.Twist = default;
        foreach (ArcLimb limb in _body.Limbs)
        {
            limb.Grip = null;
        }

        Double3 from = _body.Place;
        _body.Tick(seconds);
        _resting = IsCalm(from, RestSpeed * seconds, RestSpin) ? _resting + seconds : 0;
        Settle();
    }

    /// <inheritdoc/>
    public bool DropFrom(IReadOnlyList<int> gone)
    {
        if (!AtRest || !Walker.Frame.Feelers.Any(Lay))
        {
            return false;
        }

        (_dead, _resting) = (0, 0);
        return true;

        bool Lay(ArcFeeler feeler) =>
            _body.Has(feeler.Body) && ArcSliding.LayOn(_collision, gone, _body.PlaceOf(feeler.Body, feeler.From), _body.PlaceOf(feeler.Body, feeler.To), feeler.Radius);
    }

    private ArcTrainedGait GaitAt(double speed) => Math.Min(speed, _mostSpeed) > _walkSpeed ? ArcTrainedGait.Sprint : ArcTrainedGait.Walk;

    private ArcWalkGoal Go(Double3 place, double speed, Double3? face)
    {
        _turning = false;
        Walker.Change(GaitAt(speed));
        Double3 middle = place + (ArcHoverMath.Up * _profile.Height);
        return new ArcWalkGoal(middle, face ?? middle, Math.Min(speed, _mostSpeed), _profile.TurnRate, false);
    }

    private ArcWalkGoal Stand(Double3? face)
    {
        Walker.Change(ArcTrainedGait.Stand);
        Double3 ahead = Ahead;
        Double3 way = face is { } place ? ArcHoverMath.SafeNormal2D(place - _body.Place) : default;
        if (way == default)
        {
            (way, _turning) = (ahead, false);
        }
        else
        {
            _turning = Math.Acos(Math.Clamp(Double3.Dot(way, ahead), -1, 1)) * Degrees > (_turning ? _facing : TurnFrom);
        }

        return new ArcWalkGoal(_body.Place, _body.Place + (way * FocusDistance), 0, _profile.TurnRate, _turning);
    }

    private void TurnUpright()
    {
        Double3 up = ArcHoverMath.Rotate(_body.Turn, ArcHoverMath.Up);
        Double3 upright = Double3.Cross(up, ArcHoverMath.Up) * UprightPull;
        double fast = upright.Length();
        upright *= fast > MostUpright ? MostUpright / fast : 1;
        Double3 way = _jump.Velocity with { Z = 0 };
        Double3 ahead = Ahead;
        double off = way.Length() > 1 ? Math.IEEERemainder(Math.Atan2(way.Y, way.X) - Math.Atan2(ahead.Y, ahead.X), 2 * Math.PI) : 0;
        _body.TurnAt(upright + (ArcHoverMath.Up * Math.Clamp(off * YawPull, -MostYaw, MostYaw)));
    }

    // Whether it touches something and hardly moved from where it was. What holds it up shows in its velocity even where it
    // stands, so that doesn't tell.
    private bool IsCalm(Double3 from, double distance, double spin) =>
        Touches() > 0 && (_body.Place - from).Length() < distance && _body.Spin.Length() < spin;

    private int Touches()
    {
        int touches = 0;
        foreach (ArcTouch touch in _body.Touches)
        {
            touches += touch.Touching ? 1 : 0;
        }

        return touches;
    }

    // How high the ground is where a foot is to be, seen from its middle. A slope that rises above the middle before it gets
    // there goes on as it is where it does.
    private double GroundAt(Double3 foot, Double3 middle)
    {
        Double3 over = (foot - middle) with { Z = 0 };
        double far = over.Length();
        Double3 way = ArcHoverMath.SafeNormal2D(over);
        return _surroundings.Look(middle, way, far, out ArcSighting slope) && slope.Normal.Z > LeastGround
            ? middle.Z - ((far - slope.Distance) * Double3.Dot(way, slope.Normal) / slope.Normal.Z)
            : GroundBelow(foot with { Z = middle.Z }) ?? middle.Z - _profile.Height;
    }

    private double? GroundBelow(Double3 place) => _surroundings.Look(place, new Double3(0, 0, -1), GroundReach, out ArcSighting seen) ? place.Z - seen.Distance : null;

    // Works out what others ask for from where the parts are now.
    private void Settle()
    {
        _floor = GroundBelow(_body.Place) ?? _body.Place.Z - _profile.Height;
        for (int leg = 0; leg < _legs.Length; leg++)
        {
            (int upper, int lower) = (ArcWalkerFrame.UpperOf(leg), ArcWalkerFrame.LowerOf(leg));
            _poses[leg] = new ArcLegPose(_body.Places[upper], _body.Turns[upper], _body.Places[lower], _body.Turns[lower], _body.FootOf(leg));
        }
    }
}
