using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Gait;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Raid.World.Navigation;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// One ARC that walks on its legs: where its body (<see cref="IArcRig"/>) goes by what it perceives. Idle it walks along
/// its spawner's route, to and fro or round and round, or stands without one. Alert it turns to what it noticed, or
/// goes there when that is near enough; in combat it goes after its target and faces it once it is near. A giant chooses all of
/// that by its own rules instead (<see cref="ArcMoveChoice"/>). A head that turns on
/// its body (<see cref="ArcHead"/>) looks at what it noticed all the while, and lets it walk on while it fires. A leg that breaks
/// falls off and it limps on; dead, it falls down.
/// </summary>
internal sealed class ArcWalking : ArcGround, IArcCharger
{
    /// <summary>Seconds a step of its body takes.</summary>
    public const double StepSeconds = 1.0 / 30;

    // Most steps one advance makes up for.
    private const int MaxSteps = 15;

    // It walks toward the place this far ahead on its way, in centimetres: near enough to keep to its way, and far enough not to cut to and fro.
    private const double LookAhead = 200;

    // One moved by forces looks at least this many seconds ahead, as it takes longer to turn.
    private const double AheadSeconds = 0.5;

    // It slows down for how its way turns as far ahead as it goes in a second, but at most this far, in centimetres.
    private const double BendAhead = 400;

    // The next stretch of its route is added when less than this is left of its way, and leads this far along the route (centimetres).
    private const double RouteAhead = 1000;
    private const double RouteStretch = 2500;

    // A shorter route is none, and one is walked in at least this many stretches.
    private const double ShortestRoute = 1000;
    private const int LeastStops = 3;

    // This near to where its way ends it is not stuck when it gets no further, and this near it stops, in centimetres.
    private const double Arrived = 50;
    private const double Reached = 5;

    // The longest piece of its route it leaves out to go on behind it, in centimetres, and how many times as long as the
    // piece of the route the way there may be.
    private const double RouteGap = 10000;
    private const double MostDetour = 2;

    // How far from what it goes after its way may end, and how far from a stop on its route, in centimetres.
    private const double ChaseReach = 5000;
    private const double StopReach = 300;

    // How far from its route the ground it walks on may be, in centimetres.
    private const double RouteReach = 2500;

    // A goal this far from the one before needs a new way, and so does being this far off the way, in centimetres.
    private const double MovedDistance = 150;
    private const double OffDistance = 300;

    // How far ahead of its head the place is that it looks at when it noticed nothing, in centimetres.
    private const double LookDistance = 1000;

    // A piece that falls off it falls as something this long, in centimetres, or off a leg as this share of that part of the leg. Estimates.
    private const double PieceLength = 20;
    private const double ArmourShare = 0.4;

    // How thick a core is that falls out of a body, in centimetres: the radius of the Leaper's.
    private const double CoreRadius = 41;

    // The way to a place is straight when it ends this near to it (centimetres) and is at most this many times longer than the straight line.
    private const double StraightTolerance = 150;
    private const double StraightShare = 1.02;

    // Slower than this it counts as standing when it chooses where to run in a fight, in centimetres per second.
    private const double MovingSpeed = 100;

    // When it finds no way, it looks again after this many seconds.
    private const double RetrySeconds = 5;

    // One that chooses by the game's own rules gives up on where it goes once it stayed this near to one place for this long, as
    // seen from above (centimetres and seconds). The game has no such rule for a giant, but one would lean on a rock for over a minute.
    private const double StuckDistance = 100;
    private const double StuckSeconds = 7;

    private readonly ArcWalkingProfile _profile;
    private readonly CollisionWorld? _collision;
    private readonly IGroundPaths? _paths;
    private readonly ArcHomePoints? _route;
    private readonly ArcWay _way = new();
    private double? _clock;

    // The goal its way leads to, and when it may look for another way.
    private Double3? _goal;
    private double _planAt;

    // Whether it found no way there because it is off the ground it can walk on.
    private bool _astray;

    // Whether that is its target in combat.
    private bool _chases;

    // How far along its route its way leads, and which way it goes along it; null when its way is not one along its route.
    private double? _along;
    private double _direction;
    private readonly double _stretch;

    private readonly ArcHead? _head;

    // The parts that sit on its body, its head or a leg, and the part its body is.
    private readonly IReadOnlyList<ArcWalkerPart> _carried;
    private readonly int _body;

    // Where each part that sits on a leg is in the space of the part of the leg it sits on and how it is turned there, by its number.
    private readonly Dictionary<int, (Double3 Place, Quaternion Turn)> _legParts;

    // How it moves about near its target, or null where it only stops there.
    private readonly ArcManeuvers? _maneuvers;

    // Where one that chooses by the game's own rules belongs, and how many of its lower legs are left.
    private readonly Double3 _home;

    private readonly ArcStuck _stuck = new(StuckDistance, StuckSeconds);
    private int _lowerLegs;

    // What its head turns to, or null while that is nothing.
    private Vector3D? _noticed;

    // The parts that fell off it, by their number.
    private readonly Dictionary<int, ArcFallingLimb> _fallen = [];

    // Whether its legs have no strength.
    private bool _limp;

    // Whether its core came loose inside its head.
    private bool _coreLoose;

    // Whether it staggers, without strength in its legs.
    private bool _weak;

    /// <summary>A walking ARC at a place.</summary>
    /// <param name="profile">How it walks.</param>
    /// <param name="walker">Its bodies and joints.</param>
    /// <param name="location">Its middle, in world centimetres; it is put on the ground below, or on ground nearby that its route can be reached from.</param>
    /// <param name="yaw">Where it faces, in radians.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="paths">Finds ways over the map's ground for its size, or null to go straight.</param>
    /// <param name="route">The route it walks when idle, or null.</param>
    /// <param name="seed">Seed of its choices.</param>
    /// <param name="learned">The ways it learned to walk, with room for its networks to work in; null for one that walks by its profile.</param>
    public ArcWalking(ArcWalkingProfile profile, ArcWalker walker, Vector3D location, double yaw, CollisionWorld? collision, IGroundPaths? paths, ArcHomePoints? route, int seed,
        (ArcTrainedGaits Gaits, ArcWalkScratch Scratch)? learned = null)
    {
        (_profile, _collision, _paths, _route) = (profile, collision, paths, route is { Length: >= ShortestRoute } ? route : null);
        _stretch = Math.Min(RouteStretch, (_route?.Length ?? 0) / LeastStops);
        _direction = new Random(seed).Next(2) == 0 ? 1 : -1;
        Stride = learned is { } trained
            ? new ArcTrainedRig(profile, trained.Gaits, trained.Scratch, collision, paths, seed)
            : RigOf(profile, walker, collision, paths);
        _carried = walker.Carried;
        _head = profile.Head is { } head ? new ArcHead(head, walker, yaw * 180 / Math.PI, (Stride as ArcTrainedRig)?.Neck) : null;
        _maneuvers = profile.Maneuvers is { } maneuvers
            ? new ArcManeuvers(maneuvers, profile.StopDistance, new ArcStandingPlaces(new SightLines(collision, null), paths, new Random(seed)))
            : null;
        Double3 ground = Double3.From(location) - (ArcHoverMath.Up * profile.Height);
        if (walker.Moves is { } moves && Stride is IArcTreader treader)
        {
            Choice = new ArcMoveChoice(moves, new ArcTripPlaces(new SightLines(collision, null), paths, new Random(seed)), treader);
            _home = ground = ArcHomeGround.Near(moves.Calm.Places.Reach, paths, ground);
        }
        else if (_route is not null && _paths?.Start(ground.ToVector3D(), _route.Points, RouteReach) is { } start)
        {
            // Where most of its route can be reached.
            ground = Double3.From(start);
        }

        _body = walker.Bodies[0].PartId;
        _legParts = _carried.Where(part => part.BodyPartId != _body && part.BodyPartId != _head?.PartId).ToDictionary(part => part.PartId, OnLeg);
        Stride.Place(ground, yaw * 180 / Math.PI);
        _lowerLegs = Stride.Legs.Count;
    }

    /// <summary>Chooses what it does by the game's own rules; null for one that goes by its profile.</summary>
    public ArcMoveChoice? Choice { get; }

    /// <summary>Whether this walking ARC should retreat away from its combat target.</summary>
    public bool Flees { get; set; }

    /// <summary>The lower parts of its legs in the order its feet are sent in (<see cref="ArcFeetSlots"/>), or null for an ARC whose legs are sent part by part.</summary>
    public IReadOnlyList<int>? LowerLegs { get; init; }

    /// <summary>The raid clock when the server's world time began, in seconds.</summary>
    public double WorldStart { get; init; }

    /// <summary>
    /// The core inside it that its wreck is searched at, or null for an ARC without one. One in a head comes loose in there
    /// when that breaks and stays inside; one in the middle of the body falls out once the body breaks.
    /// </summary>
    public int? CorePartId { get; init; }

    /// <inheritdoc/>
    public ArcCharge? Charge { get; set; }

    Double3 IArcCharger.Middle => Stride.Location;

    Double3 IArcCharger.Velocity => Stride.Velocity;

    /// <inheritdoc/>
    public bool Moves => Stride.SpeedLeft > 0;

    /// <inheritdoc/>
    public double ChaseSpeed => _profile.ChaseSpeed;

    /// <summary>Its body.</summary>
    public IArcRig Stride { get; }

    /// <summary>The body of a walking ARC: moved by forces where the game data says how it walks, and otherwise by its profile.</summary>
    /// <param name="profile">How it walks.</param>
    /// <param name="walker">Its bodies and joints.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="paths">The ground its size can walk on, or null when it may walk anywhere.</param>
    /// <returns>The body.</returns>
    /// <exception cref="GameDataException">The walk is not for its legs.</exception>
    public static IArcRig RigOf(ArcWalkingProfile profile, ArcWalker walker, CollisionWorld? collision, IGroundPaths? paths) =>
        walker.Gait is { } gait ? new ArcGaitBody(profile, walker, gait, collision, paths) : new ArcStride(profile, walker, collision, paths);

    /// <summary>How high its middle is above the ground it stands on, in centimetres.</summary>
    public double Height => _profile.Height;

    /// <summary>Whether it is on its way, or would be if it found one from where it is.</summary>
    public bool Wants { get; private set; }

    /// <summary>How many times longer its way to its target is than the straight line; infinite when it has none, and 0 while it goes after no one.</summary>
    public double Detour
    {
        get
        {
            if (!_chases || _goal is not { } goal)
            {
                return 0;
            }

            return _way.Exists ? _way.Follow(Stride.Ground, 0).Left / Math.Max(Level(goal - Stride.Ground), 1) : double.PositiveInfinity;
        }
    }

    /// <inheritdoc/>
    public override ArcPose Pose
    {
        get
        {
            Rotator turn = ArcHoverMath.ToRotator(Stride.Turn);
            return new ArcPose(Stride.Location.ToVector3D(), Stride.Velocity.ToVector3D(), turn.Yaw * Math.PI / 180, turn.Pitch * Math.PI / 180, false,
                turn.Roll * Math.PI / 180, Stride.Spin.ToVector3D());
        }
    }

    /// <inheritdoc/>
    public override ArcPose GunPose
    {
        get
        {
            if (_head is null)
            {
                return Pose;
            }

            (Double3 place, Quaternion turned) = _head.Carried(Stride.Location, Stride.Turn);
            Rotator turn = ArcHoverMath.ToRotator(turned);
            return Pose with { Location = place.ToVector3D(), Yaw = turn.Yaw * Math.PI / 180, Pitch = turn.Pitch * Math.PI / 180, Roll = turn.Roll * Math.PI / 180 };
        }
    }

    /// <inheritdoc/>
    public override (Vector3D Eye, Vector3D Gaze)? Sight
    {
        get
        {
            if (_head is null)
            {
                return null;
            }

            Double3 eye = _head.Place(Stride.Location, Stride.Turn).Location;
            return (eye.ToVector3D(), (eye + _head.Gaze).ToVector3D());
        }
    }

    /// <inheritdoc/>
    public override IArcPushable? Body => null;

    /// <inheritdoc/>
    public override Vector3D? LooksAt => _head is null || Dead ? null
        : Aim ?? _noticed ?? (_head.Place(Stride.Location, Stride.Turn).Location + (_head.Gaze * LookDistance)).ToVector3D();

    /// <inheritdoc/>
    public override bool FiresOnTheMove => _head is not null;

    /// <inheritdoc/>
    public override bool AtRest => Dead && Stride.AtRest && Lie();

    /// <inheritdoc/>
    public override bool Lost => Stride.Lost;

    /// <inheritdoc/>
    public override bool NeverSettles => Choice is not null && !Dead;

    /// <inheritdoc/>
    public override void Hurt(double now, double damage) => Choice?.Hurt(now, damage);

    /// <inheritdoc/>
    public override bool Settled => Lie() && (Dead ? Stride.AtRest : Stride.Still && _head is not { Still: false });

    /// <inheritdoc/>
    public override void Die(double now)
    {
        base.Die(now);
        _head?.Fix(Stride.Turn);
        _clock = now;
    }

    /// <inheritdoc/>
    public override void Advance(double now, ArcPerception perception, bool holdsStill)
    {
        double clock = Math.Max(_clock ?? now, now - (MaxSteps * StepSeconds));
        for (; clock + StepSeconds <= now + 1e-9; clock += StepSeconds)
        {
            foreach (ArcFallingLimb limb in _fallen.Values)
            {
                limb.Step(StepSeconds);
            }

            if (Dead)
            {
                Stride.Fall(StepSeconds);
                continue;
            }

            if (Stride is IArcJumper { Airborne: true } jumper)
            {
                jumper.Fly(StepSeconds);
                _ = Stand(null);
                continue;
            }

            // A giant only sinks down while it staggers, one that learned to walk whenever it can do nothing.
            Stride.Step(StepSeconds, Next(clock + StepSeconds, perception, holdsStill) with { Weak = _weak || (_limp && Stride is ArcTrainedRig), Rests = Settles });
            Look(perception);
        }

        _clock = clock;
    }

    /// <inheritdoc/>
    public bool Straight(Vector3D place)
    {
        if (!Moves)
        {
            return false;
        }

        Double3 to = Double3.From(place);
        Double3[] way = [Stride.Start, .. Find(Stride.Start, to, StraightTolerance).Select(Double3.From)];
        double length = way.Skip(1).Zip(way, (next, last) => Level(next - last)).Sum();
        return way.Length > 1 && Level(to - way[^1]) <= StraightTolerance && length <= (Level(to - way[0]) + StraightTolerance) * StraightShare;
    }

    /// <inheritdoc/>
    public override void Wake(double now) => _clock = now;

    /// <inheritdoc/>
    public override bool DropFrom(IReadOnlyList<int> gone, double now)
    {
        bool falls = Dead && Stride.DropFrom(gone);
        int limbs = _fallen.Values.Count(limb => limb.DropFrom(gone));
        return falls || limbs > 0;
    }

    /// <inheritdoc/>
    /// <remarks>Of its legs only: how long its other parts are is not known.</remarks>
    public override Vector3D? PartMiddle(int partId)
    {
        for (int leg = 0; leg < Stride.Legs.Count; leg++)
        {
            (ArcLeg shape, ArcLegPose pose) = (Stride.Legs[leg], Stride.Poses[leg]);
            if (partId == shape.UpperPartId || partId == shape.LowerPartId)
            {
                return (_fallen.TryGetValue(partId, out ArcFallingLimb? fallen) ? fallen.Middle
                    : (pose.Knee + (partId == shape.UpperPartId ? pose.Hip : pose.Foot)) * 0.5).ToVector3D();
            }
        }

        return PartLocation(partId);
    }

    /// <inheritdoc/>
    public override void Broke(Func<int, bool> attached, Func<int, bool> broken)
    {
        Stride.Break(attached);
        for (int leg = 0; leg < Stride.Legs.Count; leg++)
        {
            (ArcLeg shape, ArcLegPose pose) = (Stride.Legs[leg], Stride.Poses[leg]);
            if (_fallen.ContainsKey(shape.LowerPartId) || attached(shape.LowerPartId))
            {
                // A leg without its lower part may still lose its upper one.
                if (_fallen.ContainsKey(shape.LowerPartId) && !attached(shape.UpperPartId))
                {
                    Drop(shape.UpperPartId, pose.Hip, pose.Knee, pose.Upper);
                }

                continue;
            }

            Drop(shape.LowerPartId, pose.Knee, pose.Foot, pose.Lower);
            if (!attached(shape.UpperPartId))
            {
                Drop(shape.UpperPartId, pose.Hip, pose.Knee, pose.Upper);
            }
        }

        Stride.Break(attached);
        _lowerLegs = Stride.Legs.Count(leg => !_fallen.ContainsKey(leg.LowerPartId));

        bool dead = broken(_body);
        if (CorePartId is { } core && (dead || !attached(core)))
        {
            _coreLoose = _carried.Any(part => part.PartId == core);
            if (!_coreLoose)
            {
                Drop(core, Stride.Location, Stride.Location + (ArcHoverMath.Up * PieceLength), Stride.Turn, CoreRadius);
            }
        }

        // What sits on a part that falls goes along with it, until it breaks itself. When the whole ARC breaks, clients choose
        // by chance which of the parts nothing is found in come off: all of them stay on the wreck here.
        foreach (ArcWalkerPart part in _carried.Where(part => part.PartId != CorePartId))
        {
            bool gone = part.Empty ? !dead && broken(part.PartId)
                : _fallen.ContainsKey(part.BodyPartId) ? broken(part.PartId) : !attached(part.PartId);
            if (gone && Seat(part) is { } seat)
            {
                Drop(part.PartId, seat.Place, seat.Place + Length(part), seat.Turn);
            }
        }
    }

    /// <summary>A bullet does not move it: it is too heavy.</summary>
    /// <param name="direction">The way the bullet flew.</param>
    /// <param name="magnitude">The bullet's force class.</param>
    /// <returns>False.</returns>
    public override bool Hit(Vector3D direction, ForceMagnitude magnitude) => false;

    /// <inheritdoc/>
    public override void ShakeHead(double degrees, double seconds) => _head?.Shake(degrees, seconds);

    /// <inheritdoc/>
    public override void Slump(bool hangs)
    {
        _weak = hangs;
        _head?.Slump(hangs);
    }

    /// <inheritdoc/>
    public override void Limp(bool limp) => _limp = limp;

    /// <inheritdoc/>
    public override PendulumQuaternion Rotation(PendulumQuaternionField field) => Wire(Stride.Turn, field);

    /// <inheritdoc/>
    public override bool HoldsFire(Vector3D muzzle, Vector3D point, double within) =>
        _head is not null && (!Points(_head, Double3.From(point) - Double3.From(muzzle), within) || Barred(_head, Double3.From(muzzle)));

    /// <inheritdoc/>
    public override Vector3D AimPoint(Vector3D muzzle, Vector3D point, double within)
    {
        Double3 way = Double3.From(point) - Double3.From(muzzle);
        if (_head is null || Points(_head, way, within))
        {
            return point;
        }

        Double3 ahead = Double3.From(muzzle) + (_head.Gaze * Math.Max(Level(way), LookDistance));
        return new Vector3D(ahead.X, ahead.Y, point.Z);
    }

    /// <inheritdoc/>
    public override (ArcFeet Feet, ArcStepCycle Cycle)? Steps => LowerLegs is not null && Stride is IArcTreader treader
        ? (new ArcFeet([.. LowerLegs.Select(part => Foot(treader, Enumerable.Range(0, Stride.Legs.Count).First(leg => Stride.Legs[leg].LowerPartId == part)))]), new ArcStepCycle(Stride.Cycle.Phase, Stride.Cycle.Seconds))
        : null;

    /// <inheritdoc/>
    /// <remarks>
    /// Clients leave a searchable or large part that broke where it was until they are told where it falls. Those come after
    /// the head, and after the legs of an ARC that sends its legs anyway. The body of a wreck is such a part too: it no longer
    /// goes where the ARC's own transform is.
    /// </remarks>
    public override ArcPartPoses PartPoses(IReadOnlyList<int> gone) =>
        new([.. (LowerLegs is null ? Enumerable.Range(0, Stride.Legs.Count).SelectMany(Leg) : [])
            .Concat(Head())
            .Concat(Wreck())
            .Concat(_fallen.Where(part => LowerLegs is not null || part.Key == CorePartId || _carried.Any(carried => carried.PartId == part.Key)).Select(static part => Lying(part.Key, part.Value)))
            .Select(part => gone.Contains(part.PartId) ? part with { State = ArcPartPose.Gone } : part)]);

    /// <inheritdoc/>
    public override Vector3D? PartLocation(int partId) =>
        Carrier(partId) is { } own ? own.Place.ToVector3D()
        : partId == _head?.PartId ? _head.Place(Stride.Location, Stride.Turn).Location.ToVector3D()
        : _carried.FirstOrDefault(part => part.PartId == partId) is { } carried ? Seat(carried)?.Place.ToVector3D()
        : null;

    /// <inheritdoc/>
    public override bool Lies(int partId) => _fallen.TryGetValue(partId, out ArcFallingLimb? fallen) && fallen.AtRest;

    // Where a part is that sits on its head, its body or a leg, and how it is turned; null for one on anything else.
    private (Double3 Place, Quaternion Turn)? Seat(ArcWalkerPart part)
    {
        if (_legParts.TryGetValue(part.PartId, out (Double3 Place, Quaternion Turn) onLeg))
        {
            return Carrier(part.BodyPartId) is { } carrier
                ? (carrier.Place + ArcHoverMath.Rotate(carrier.Turn, onLeg.Place), ArcHoverMath.Multiply(carrier.Turn, onLeg.Turn))
                : null;
        }

        (Double3 place, Quaternion turned) = part.BodyPartId == _head?.PartId ? _head.Carried(Stride.Location, Stride.Turn) : (Stride.Location, Stride.Turn);
        return (place + ArcHoverMath.Rotate(turned, Double3.From(part.Location)), ArcHoverMath.Multiply(turned, part.Rotation ?? Quaternion.Identity));
    }

    // From where a part sits to its other end, to fall as: armour lies along its leg.
    private Double3 Length(ArcWalkerPart part)
    {
        for (int leg = 0; leg < Stride.Legs.Count; leg++)
        {
            (ArcLeg shape, ArcLegPose pose) = (Stride.Legs[leg], Stride.Poses[leg]);
            if (part.BodyPartId == shape.UpperPartId || part.BodyPartId == shape.LowerPartId)
            {
                return (part.BodyPartId == shape.UpperPartId ? pose.Knee - pose.Hip : pose.Foot - pose.Knee) * ArmourShare;
            }
        }

        return ArcHoverMath.Up * PieceLength;
    }

    // Where a part of a leg or a part that fell is, and how it is turned; null for any other part.
    private (Double3 Place, Quaternion Turn)? Carrier(int partId)
    {
        if (_fallen.TryGetValue(partId, out ArcFallingLimb? fallen))
        {
            return (fallen.Location, fallen.Turn);
        }

        for (int leg = 0; leg < Stride.Legs.Count; leg++)
        {
            if (Within(Stride.Legs[leg], Stride.Poses[leg], partId) is { } carrier)
            {
                return carrier;
            }
        }

        return null;
    }

    private static (Double3 Place, Quaternion Turn)? Within(ArcLeg shape, ArcLegPose pose, int partId) =>
        partId == shape.UpperPartId ? (pose.Hip, pose.Upper)
        : partId == shape.LowerPartId ? (pose.Knee, pose.Lower)
        : null;

    // Where a part sits on the part of a leg that carries it and how it is turned, in that part's space: they keep the place
    // they have in the reference pose. One whose turn is not known counts as turned like the leg.
    private (Double3 Place, Quaternion Turn) OnLeg(ArcWalkerPart part)
    {
        foreach (ArcLeg shape in Stride.Legs)
        {
            if (Within(shape, shape.Reach(default, Quaternion.Identity, shape.Rest), part.BodyPartId) is { } carrier)
            {
                return (ArcHoverMath.RotateInverse(carrier.Turn, Double3.From(part.Location) - carrier.Place),
                    part.Rotation is { } turn ? ArcHoverMath.Multiply(ArcHoverMath.Inverse(carrier.Turn), turn) : Quaternion.Identity);
            }
        }

        throw new GameDataException($"The part {part.PartId} sits on {part.BodyPartId}, which is no part of a leg");
    }

    // Whether its gun points where a shot has to go, with its head turned as it is and as far as the gun tilts.
    private bool Points(ArcHead head, Double3 way, double within)
    {
        double level = Level(way);
        return Double3.Dot(head.Gaze, way) >= level * Math.Cos(within * Math.PI / 180)
            && Math.Abs(way.Z) <= level * Math.Tan(_profile.Head!.GunTilt * Math.PI / 180);
    }

    // Whether something is between its head and the muzzle, such as a wall the barrel sticks through.
    private bool Barred(ArcHead head, Double3 muzzle)
    {
        Double3 eye = head.Place(Stride.Location, Stride.Turn).Location;
        Double3 barrel = muzzle - eye;
        return _collision?.Raycast(eye.ToVector3D(), barrel.Normalized().ToVector3(), barrel.Length(), ArcWeaponDefaults.BulletTraceChannel, CollisionComplexity.Complex) is not null;
    }

    private IEnumerable<ArcPartPose> Head()
    {
        if (_head is null)
        {
            yield break;
        }

        if (LowerLegs is not null && !Dead)
        {
            (Double3 place, Quaternion turn) = _head.OnBody(Stride.Turn);
            yield return new ArcPartPose(_head.PartId, Wire(turn, ArcPartPoses.RotationField), place.ToVector3D(), ArcPartPose.InBody);
            yield break;
        }

        (Double3 head, Quaternion turned) = _head.Place(Stride.Location, Stride.Turn);
        yield return new ArcPartPose(_head.PartId, Wire(turned, ArcPartPoses.RotationField), head.ToVector3D());
    }

    // The body of a wreck, and the core that lies loose in its head.
    private IEnumerable<ArcPartPose> Wreck()
    {
        if (Dead)
        {
            yield return new ArcPartPose(_body, Wire(Stride.Turn, ArcPartPoses.RotationField), Stride.Location.ToVector3D());
        }

        if (_coreLoose && Seat(_carried.First(part => part.PartId == CorePartId)) is { } core)
        {
            yield return new ArcPartPose(CorePartId!.Value, Wire(core.Turn, ArcPartPoses.RotationField), core.Place.ToVector3D());
        }
    }

    // What clients work out a leg from: its foot flat on the ground and pointing away from the hip, and the side the knee is on.
    private ArcFoot Foot(IArcTreader treader, int leg)
    {
        (ArcLegPose pose, ArcFooting footing, Double3 end) = (Stride.Poses[leg], Stride.Footing(leg), treader.EndAt(leg));
        Double3 way = end - pose.Hip;
        Double3 line = ArcHoverMath.SafeNormal(way);
        Double3 knee = pose.Knee - pose.Hip;
        Double3 bend = pose.Hip + (way * 0.5) + (ArcHoverMath.SafeNormal(knee - (line * Double3.Dot(knee, line))) * ArcFeet.BendDistance);
        (double Ago, double Seconds)? forced = treader.OutOfTurn(leg);
        return new ArcFoot(Wire(ArcHoverMath.FromZx(footing.Normal, way with { Z = 0 }), ArcFeet.RotationField), end.ToVector3D(),
            ArcHoverMath.RotateInverse(Stride.Turn, bend - Stride.Location).ToVector3D(), footing.Place.ToVector3D(), Stride.Stands(leg), footing.Surface)
        {
            Destroyed = treader.Sole(leg) is null,
            Sole = treader.Sole(leg) ?? 0,
            ForcedStart = forced is { } step ? (_clock ?? WorldStart) - WorldStart - step.Ago : ArcFoot.NoTime,
            ForcedLength = forced is { } length ? (int)Math.Round(length.Seconds / ArcFoot.ForcedUnit) : 0,
        };
    }

    private IEnumerable<ArcPartPose> Leg(int leg)
    {
        (ArcLeg shape, ArcLegPose pose) = (Stride.Legs[leg], Stride.Poses[leg]);
        yield return Part(shape.UpperPartId, pose.Upper, pose.Hip);
        yield return Part(shape.LowerPartId, pose.Lower, pose.Knee);
    }

    // A part of a leg: where the leg has it, or where it fell.
    private ArcPartPose Part(int part, Quaternion turn, Double3 place) => _fallen.TryGetValue(part, out ArcFallingLimb? limb)
        ? Lying(part, limb)
        : new ArcPartPose(part, Wire(turn, ArcPartPoses.RotationField), place.ToVector3D());

    private static ArcPartPose Lying(int part, ArcFallingLimb limb) => new(part, Wire(limb.Turn, ArcPartPoses.RotationField), limb.Location.ToVector3D());

    private void Drop(int part, Double3 start, Double3 end, Quaternion turn, double thickness = ArcFallingLimb.LimbThickness) =>
        _fallen.TryAdd(part, new ArcFallingLimb(start, end, turn, Stride.Velocity, _collision, Stride.Ground.Z, thickness));

    // Whether every part that fell off it lies still.
    private bool Lie() => _fallen.Count == 0 || _fallen.Values.All(static limb => limb.AtRest);

    private static PendulumQuaternion Wire(Quaternion turn, PendulumQuaternionField field) => PendulumRotations.FromComponents(turn.X, turn.Y, turn.Z, turn.W, field);

    private static double Level(Double3 way) => Math.Sqrt((way.X * way.X) + (way.Y * way.Y));

    // Its head turns to what it noticed, and ahead while there is nothing.
    private void Look(ArcPerception perception)
    {
        if (_head is null)
        {
            return;
        }

        _noticed = perception.Alertness == ArcAiState.Idle ? null : perception.TargetLocation ?? perception.LastKnownLocation ?? perception.Stimulus;
        Double3 way = (Aim ?? _noticed) is { } place ? Double3.From(place) - Stride.Location : default;
        _head.Turn(Level(way) > 1 ? Math.Atan2(way.Y, way.X) * 180 / Math.PI : ArcHoverMath.ToRotator(Stride.Turn).Yaw, StepSeconds);
    }

    // Where it goes in its next step.
    private ArcStrideOrder Next(double clock, ArcPerception perception, bool holdsStill)
    {
        Vector3D? known = perception.TargetLocation ?? perception.LastKnownLocation;
        Double3? target = known is { } place ? Double3.From(place) : null;
        _chases = perception.Alertness == ArcAiState.Combat;
        if (Charge is { } charge)
        {
            // Straight there, whatever its way was.
            _ = Stand(null);
            _maneuvers?.Drop();
            Double3 end = Double3.From(charge.Destination);
            return new ArcStrideOrder(end, charge.Gait.Speed, Level(end - Stride.Ground), null);
        }

        if (holdsStill)
        {
            if (_weak)
            {
                Choice?.Drop(clock);
            }

            Choice?.Watch();

            return Stand(target);
        }

        if (Flees && perception.Alertness == ArcAiState.Combat && target is { } threatened)
        {
            Double3 away = ArcHoverMath.SafeNormal2D(Stride.Ground - threatened);
            if (away.Length() < 1e-6)
            {
                away = ArcHoverMath.SafeNormal2D(Stride.Ahead);
            }

            const double FleeDistance = 3000;
            return Go(clock, Stride.Ground + (away * FleeDistance), _profile.ChaseSpeed, 0);
        }

        if (Choice is not null && !(Settles && perception.Alertness == ArcAiState.Idle))
        {
            return Choose(clock, perception, target ?? (perception.Stimulus is { } heard ? Double3.From(heard) : null), Choice);
        }

        if (_chases && target is not null && _maneuvers is not null)
        {
            return Maneuver(clock, perception, target.Value, _maneuvers);
        }

        _maneuvers?.Drop();
        switch (perception.Alertness)
        {
            case ArcAiState.Combat when target is { } prey:
                return Go(clock, prey, _profile.ChaseSpeed, _profile.StopDistance);
            case ArcAiState.Idle:
                return Settles ? Stand(null) : Patrol(clock);
            default:
                Double3? noticed = target ?? (perception.Stimulus is { } stimulus ? Double3.From(stimulus) : null);
                return noticed is { } spot && (target is not null || perception.Investigate) ? Go(clock, spot, _profile.AlertSpeed, _profile.StopDistance) : Stand(noticed);
        }
    }

    // What it chose to do, turned to what it noticed all the while.
    private ArcStrideOrder Choose(double clock, ArcPerception perception, Double3? noticed, ArcMoveChoice choice)
    {
        Double3? face = perception.Alertness == ArcAiState.Idle ? null : noticed;
        Double3? before = choice.Goal;
        bool stuck = _stuck.Update(clock, Stride.Location with { Z = 0 }, Wants);
        ArcMoveState state = new(_lowerLegs, stuck || (_goal is not null && !Wants))
        {
            Stays = !Moves,
            Seeker = new ArcPlaceSeeker(Stride.Ground, Stride.Start, ArcHoverMath.SafeNormal2D(Stride.Ahead), _home, noticed, perception.LastSeenVelocity is { } velocity ? Double3.From(velocity) : default),
        };
        if (!choice.Next(clock, perception, state) || choice is not { Goal: { } goal, Trip: { } trip })
        {
            return Stand(face);
        }

        if (goal != before)
        {
            LookAgain(clock);
        }

        return Go(clock, goal, trip.Speed, trip.Arrives) with { Face = face };
    }

    // Near its target it goes where it sees it from, and may draw back.
    private ArcStrideOrder Maneuver(double clock, ArcPerception perception, Double3 target, ArcManeuvers maneuvers)
    {
        if (!Moves)
        {
            maneuvers.Drop();
            return Stand(target);
        }

        Double3? before = maneuvers.Goal;
        double eyes = Sight is { } sight ? sight.Eye.Z - Stride.Ground.Z : _profile.Height;
        double speed = Level(Stride.Velocity);
        Double3 heading = speed > MovingSpeed ? Stride.Velocity with { Z = 0 } * (1 / speed) : default;
        ArcFooted self = new(Stride.Ground, Stride.Start, heading, eyes, _profile.ChaseSpeed * Stride.SpeedLeft, _goal is not null && !Wants);
        ArcManeuver next = maneuvers.Next(clock, perception, target, self);
        if (next == ArcManeuver.Move && maneuvers.Goal != before)
        {
            LookAgain(clock);
        }

        return next switch
        {
            ArcManeuver.Move when maneuvers.Goal is { } place => Go(clock, place, _profile.ChaseSpeed, 0),
            ArcManeuver.Approach => Go(clock, maneuvers.Target, _profile.ChaseSpeed, _profile.StopDistance),
            _ => Stand(maneuvers.Target),
        };
    }

    // Forgets its way and looks for the next one at once.
    private void LookAgain(double clock)
    {
        _ = Stand(null);
        _planAt = clock;
    }

    private ArcStrideOrder Stand(Double3? face)
    {
        _way.Clear();
        (_goal, _along, Wants) = (null, null, false);
        return ArcStrideOrder.Stand(face);
    }

    // To a place, up to some distance before it.
    private ArcStrideOrder Go(double clock, Double3 place, double speed, double stop)
    {
        if (Level(place - Stride.Ground) <= stop)
        {
            return Stand(place);
        }

        if (clock >= _planAt && (_goal is not { } last || Level(place - last) > MovedDistance || !_way.Exists || Strayed() || Stride.Blocked))
        {
            (_goal, _along) = (place, null);
            _way.Begin(Stride.Ground, Find(Stride.Start, place, ChaseReach));
            _astray = !_way.Exists && Stride.Astray;
            _planAt = clock + (_way.Exists ? _profile.ReplanSeconds : RetrySeconds);
        }

        if (!_way.Exists)
        {
            // Off its ground it is stuck; on it, there is only no way there.
            Wants = _astray;
            return ArcStrideOrder.Stand(place);
        }

        // Its way may end before the place, which is too near a wall for its size. It stops less far before that end then.
        double before = Math.Max(0, stop - Level(place - _way.End));
        double left = Level(_way.End - Stride.Ground) - before;
        // Where it can get no nearer on a small piece of ground, it is stuck there.
        Wants = left > Arrived || (Level(place - _way.End) > stop + Arrived && Stride.Astray);
        return (left > Reached ? Follow(speed, before) : null) ?? ArcStrideOrder.Stand(place);
    }

    // Along its route: it always knows its way a good piece ahead, so it does not stop between two stretches.
    private ArcStrideOrder Patrol(double clock)
    {
        if (_route is null)
        {
            return Stand(null);
        }

        bool blocked = Stride.Blocked && clock >= _planAt;
        if (_along is null || !_way.Exists || Strayed() || blocked)
        {
            _way.Clear();
            _along ??= _route.Distances[_route.Nearest(Stride.Ground.ToVector3D())];
        }

        if (clock >= _planAt && (!_way.Exists || _way.Follow(Stride.Ground, 0).Left < RouteAhead))
        {
            Lengthen(clock, _route, _along.Value);
            _planAt = blocked ? Math.Max(_planAt, clock + _profile.ReplanSeconds) : _planAt;
        }

        // Somewhere it cannot get to its route from, such as a roof it jumped onto, it is as stuck as in a hollow.
        Wants = true;
        return Follow(_profile.IdleSpeed, 0) ?? ArcStrideOrder.Stand();
    }

    // Adds the next stretch of its route to its way. It leaves out what it cannot reach, such as a part of the route it is
    // too wide for. Where that is a long piece, or the way around it is, it turns back and walks the part it is on.
    private void Lengthen(double clock, ArcHomePoints route, double from)
    {
        double direction = _direction;
        if (Extend(route, from, RouteGap, MostDetour))
        {
            return;
        }

        _direction = -direction;
        if (Extend(route, from, RouteGap, MostDetour) || Extend(route, from, 2 * route.Length, double.PositiveInfinity))
        {
            return;
        }

        // It can reach none of it: it looks again later.
        _planAt = clock + RetrySeconds;
    }

    // Goes on to the first stop within a distance along the route that it can reach by a way at most so many times as long as that.
    private bool Extend(ArcHomePoints route, double from, double most, double detour)
    {
        Double3 start = _way.Exists ? _way.End : Stride.Start;
        for (double tried = _stretch; tried <= most; tried += _stretch)
        {
            from = NextStop(route, from);
            if (Near(route.PointAt(from)) is not { } place || Level(place - start) < LookAhead || Find(start, place, StopReach) is not { Count: > 0 } corners
                || Length(start, corners) > tried * detour)
            {
                continue;
            }

            _along = from;
            if (_way.Exists)
            {
                _way.Append(corners);
            }
            else
            {
                _way.Begin(Stride.Ground, corners);
            }

            return true;
        }

        return false;
    }

    private static double Length(Double3 from, IReadOnlyList<Vector3D> corners)
    {
        double length = 0;
        foreach (Vector3D corner in corners)
        {
            Double3 to = Double3.From(corner);
            (length, from) = (length + Level(to - from), to);
        }

        return length;
    }

    // The next stop on its route; at the end of a route that is no loop it turns back.
    private double NextStop(ArcHomePoints route, double from)
    {
        double to = from + (_stretch * _direction);
        if (route.Closed || (to >= 0 && to <= route.Length))
        {
            return to;
        }

        double end = Math.Clamp(to, 0, route.Length);
        _direction = -_direction;

        // Not to the very end and straight back when it is nearly there already.
        return Math.Abs(end - from) > LookAhead ? end : Math.Clamp(from + (_stretch * _direction), 0, route.Length);
    }

    private ArcStrideOrder? Follow(double speed, double stop)
    {
        if (!_way.Exists)
        {
            return null;
        }

        // Beside its way it still has to go at least the straight line. One moved by forces is told its speed and how the way
        // turns, and slows down by itself: for the end of its way, although it is told to stop before that. One that learned to
        // walk sees farther ahead, and slows down in a bend by itself too.
        bool heavy = Stride is ArcGaitBody;
        ArcTrainedRig? trained = Stride as ArcTrainedRig;
        double pace = Level(Stride.Velocity);
        (Double3 place, double left, _) = _way.Follow(Stride.Ground, heavy ? Math.Max(LookAhead, pace * AheadSeconds) : trained?.LookAhead(speed) ?? LookAhead);
        left = Math.Max(left, Level(_way.End - Stride.Ground));
        return heavy
            ? new ArcStrideOrder(place, speed, left, null) { Bend = _way.Bend(Stride.Ground, Math.Clamp(pace, LookAhead, BendAhead)) }
            : new ArcStrideOrder(place, trained is null ? _way.Pace(Stride.Ground, _profile.TurnRate, _profile.Acceleration, speed) : speed, left - stop,
                trained is { Sidesteps: true } && _noticed is { } noticed ? Double3.From(noticed) : null);
    }

    private bool Strayed() => _way.Exists && _way.Follow(Stride.Ground, 0).Off > OffDistance;

    private Double3? Near(Vector3D place) => _paths is null ? Double3.From(place) : _paths.Nearest(place, RouteReach) is { } near ? Double3.From(near) : null;

    private IReadOnlyList<Vector3D> Find(Double3 from, Double3 to, double reach) => _paths is null ? [to.ToVector3D()] : _paths.Approach(from.ToVector3D(), to.ToVector3D(), reach);
}
