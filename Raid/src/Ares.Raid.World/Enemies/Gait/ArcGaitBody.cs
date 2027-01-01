using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>
/// The body of a giant, moved by forces: its weight pulls it down, the feet that stand hold it up at a height, drive it to
/// where it goes and turn it there, and it moves along with its steps (<see cref="ArcGait"/>). It does so while it stands
/// too, so it is never quite still. Without strength, or with too few feet, it sinks to the ground.
/// </summary>
internal sealed partial class ArcGaitBody : IArcStomper
{
    // The shares of its speed and its spin that it loses in a second.
    private const double Drag = 0.01;
    private const double SpinDrag = 0.05;

    // Below this speed (centimetres per second) it is not on its way.
    private const double StillSpeed = 1;

    // A dead one lies still this slow (centimetres and radians per second) for so many seconds, or after falling for so many.
    private const double RestSpeed = 10;
    private const double RestSpin = 0.1;
    private const double RestSeconds = 0.5;
    private const double MostFallSeconds = 20;

    // Seconds in which a dead body comes most of the way to lie along the ground, and how fast its feet sink, in centimetres per second.
    private const double LieSeconds = 0.5;
    private const double FootFall = 600;

    private readonly ArcWalkable _walkable;
    private readonly CollisionWorld? _collision;
    private readonly ArcGait _gait;
    private readonly double _belly;
    private readonly ArcGaitFloor _floor;
    private readonly ArcGaitFeel _feel;
    private readonly ArcGaitForces _forces;
    private readonly ArcGaitTurning _turning;
    private readonly ArcGaitCycle _cycle;
    private readonly ArcGaitPosture _posture;
    private readonly ArcGaitLeg[] _gaits;
    private readonly ArcLeg[] _legs;
    private readonly ArcLegPose[] _poses;

    // The way from the end each leg is moved by to the one its shape ends at, in the body's space.
    private readonly Double3[] _ends;

    // The feet that stand, and those on their way, as they were after the last step.
    private readonly ArcGaitContact[] _standing;
    private readonly ArcGaitContact[] _landing;
    private readonly ArcGaitTiming[] _timings;
    private int _stands;
    private int _lands;

    // Where it was when it was told to stop, or null while it goes somewhere, and the speed it was told to go at last.
    private Double3? _rest;
    private double _speed;

    // Its own clock, and for how long nothing is below it, it falls and it lies still, in seconds.
    private double _now;
    private double _off;
    private double _fallen;
    private double _resting;

    /// <summary>A giant's body.</summary>
    /// <param name="profile">Its size.</param>
    /// <param name="walker">Its bodies and joints.</param>
    /// <param name="gait">How it walks.</param>
    /// <param name="collision">The map's collision, or null for level ground where it starts.</param>
    /// <param name="paths">The ground its size can walk on, or null when it may walk anywhere.</param>
    /// <exception cref="GameDataException">The walk is not for its legs.</exception>
    public ArcGaitBody(ArcWalkingProfile profile, ArcWalker walker, ArcGait gait, CollisionWorld? collision, IGroundPaths? paths = null)
    {
        (_gait, _collision, _belly, _walkable) = (gait, collision, profile.Belly, new ArcWalkable(collision, paths, profile.BodyRadius));
        (_floor, _feel, _forces) = (new ArcGaitFloor(gait, collision), new ArcGaitFeel(gait.Feelers, collision), new ArcGaitForces(gait));
        (_turning, _cycle, _posture) = (new ArcGaitTurning(gait), new ArcGaitCycle(gait), new ArcGaitPosture(gait));

        IReadOnlyList<ArcGaitLimb> limbs = gait.Legs.Limbs;
        _legs = [.. limbs.Select(limb => new ArcLeg(Part(limb.UpperPartId), Part(limb.LowerPartId)))];
        _gaits = [.. limbs.Select((limb, index) => Leg(limb, Row(index)))];
        _ends = new Double3[_legs.Length];
        (_poses, _standing, _landing) = (new ArcLegPose[_legs.Length], new ArcGaitContact[_legs.Length], new ArcGaitContact[_legs.Length]);
        _timings = new ArcGaitTiming[gait.Groups.Count];
        Measure();
        return;

        ArcWalkerBody Part(int part) =>
            walker.Bodies.FirstOrDefault(body => body.PartId == part) ?? throw new GameDataException($"The gait of {walker.ArcClass} moves part {part}, which it does not have");

        // The how many-th leg of its side it is, from the front.
        int Row(int index) => limbs.Count(other => (other.Hip.Y > 0) == (limbs[index].Hip.Y > 0) && other.Footings[0].Place.X > limbs[index].Footings[0].Place.X);

        // Legs beside and behind each other take turns.
        ArcGaitLeg Leg(ArcGaitLimb limb, int row)
        {
            int group = (row + (limb.Hip.Y > 0 ? 1 : 0)) % gait.Groups.Count;
            return new ArcGaitLeg(gait.Groups[group], group, gait.Groups[group].Stagger * row, row == 0, gait.Legs, limb, collision);
        }
    }

    /// <inheritdoc/>
    public Double3 Location { get; private set; }

    /// <inheritdoc/>
    public Quaternion Turn { get; private set; } = Quaternion.Identity;

    /// <inheritdoc/>
    public Double3 Velocity { get; private set; }

    /// <inheritdoc/>
    public Double3 Spin { get; private set; }

    /// <inheritdoc/>
    public Double3 Ground => Location - (ArcHoverMath.Up * _floor.Height);

    /// <inheritdoc/>
    public Double3 Start => _walkable.Spot ?? Ground;

    /// <inheritdoc/>
    public Double3 Ahead => ArcHoverMath.SafeNormal2D(ArcHoverMath.Rotate(Turn, new Double3(1, 0, 0)));

    /// <inheritdoc/>
    public bool Astray => _walkable.Astray(Ground);

    /// <inheritdoc/>
    public IReadOnlyList<ArcLeg> Legs => _legs;

    /// <inheritdoc/>
    public IReadOnlyList<ArcLegPose> Poses => _poses;

    /// <inheritdoc/>
    /// <remarks>Never: it moves a little all the time.</remarks>
    public bool Still => false;

    /// <inheritdoc/>
    public (double Phase, double Seconds) Cycle => (_cycle.Phase, _cycle.Seconds);

    /// <inheritdoc/>
    public bool Blocked { get; private set; }

    /// <inheritdoc/>
    /// <remarks>Never: a giant does not jump.</remarks>
    public bool Airborne => false;

    /// <inheritdoc/>
    public bool Lost => _off >= MostFallSeconds;

    /// <inheritdoc/>
    public double LegsLeft => (double)_gaits.Count(leg => leg.Sole == 0) / _gaits.Length;

    /// <inheritdoc/>
    /// <remarks>What is left of its legs pushes it as fast as it can, so it does not go slower than that by itself.</remarks>
    public double SpeedLeft => Array.Exists(_gaits, leg => leg.Sole is not null) ? 1 : 0;

    /// <inheritdoc/>
    public double Tilt => ArcHoverMath.Angle(ArcHoverMath.Up, ArcHoverMath.Rotate(Turn, ArcHoverMath.Up));

    /// <inheritdoc/>
    public bool AtRest => _resting >= RestSeconds || _fallen >= MostFallSeconds;

    /// <inheritdoc/>
    public bool Stands(int leg) => _gaits[leg].Does == ArcGaitFoot.Stands || (_stomp is { Down: true } stomp && stomp.Leg == leg);

    /// <inheritdoc/>
    public bool Swings(int leg) => _gaits[leg].Does != ArcGaitFoot.Gone && !Stands(leg);

    /// <inheritdoc/>
    public Double3 FootAt(int leg) => _gaits[leg].Bottom;

    /// <inheritdoc/>
    public Double3 EndAt(int leg) => _gaits[leg].At;

    /// <inheritdoc/>
    public ArcFooting Footing(int leg) => _gaits[leg].Ground;

    /// <inheritdoc/>
    public int? Sole(int leg) => _gaits[leg].Sole;

    /// <inheritdoc/>
    public (double Ago, double Seconds)? OutOfTurn(int leg) => _gaits[leg].OutOfTurn is { } step ? (_now - step.From, step.To - step.From) : null;

    /// <inheritdoc/>
    public Double3? Standable(Double3 place, double reach) => _walkable.Standable(Ground, place, reach);

    /// <inheritdoc/>
    public (Double3 Place, Quaternion Turn)? LegPart(int partId)
    {
        for (int leg = 0; leg < _legs.Length; leg++)
        {
            (ArcLeg shape, ArcLegPose pose) = (_legs[leg], _poses[leg]);
            if (partId == shape.UpperPartId)
            {
                return (pose.Hip, pose.Upper);
            }

            if (partId == shape.LowerPartId)
            {
                return (pose.Knee, pose.Lower);
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public void Place(Double3 ground, double yaw)
    {
        ArcGaitHeights heights = _gait.Heights;
        Location = ground + (ArcHoverMath.Up * ArcHoverMath.Lerp(heights.Least, heights.Most, _gait.Suspension.Favourite));
        Turn = ArcHoverMath.FromRotator(new Rotator(0, yaw, 0));
        (Velocity, Spin, Blocked, _fallen, _resting, _stomp) = (default, default, false, 0, 0, null);
        (_rest, _speed) = (null, _gait.Speeds.VerySlow);
        _walkable.Leave();
        _floor.Clear();
        _forces.Clear();
        _turning.Clear();
        _floor.Bottom = ground.Z;
        foreach (ArcGaitLeg leg in _gaits)
        {
            leg.Bed = ground.Z;
            leg.Place(MomentOf(leg, 0));
        }

        Count();
        Look(0);
        Follow();
        Pose();
    }

    /// <inheritdoc/>
    public void Step(double seconds, ArcStrideOrder order)
    {
        _now += seconds;
        Follow();
        Look(seconds);
        _off = _floor.Airborne ? _off + seconds : 0;

        ReadOnlySpan<ArcGaitContact> feet = _standing.AsSpan(0, _stands);
        ArcGaitBalance balance = ArcGaitBalance.Of(Location, feet, _gait.Legs, _gait.Ground.Margin);
        ArcGaitHeight height = ArcGaitHeight.Of(_floor.Height, _posture.Heights, balance.Reaches, _gait.Ground);
        ArcGaitStand stand = new(_floor.Normal, height, balance);
        ArcGaitPose? pose = Posed(seconds);
        ArcGaitMoment moment = MomentOf(seconds, pose is null ? order : order with { Place = null }, pose);
        Double3 force = ArcHoverMath.Up * ArcHoverTuning.GravityZ;
        Double3 spin = Spin;
        if (!order.Weak)
        {
            force += _forces.Hold(moment, stand) + _forces.Drive(moment, stand);
            spin += _turning.Turn(moment, stand, _cycle, _forces.Wanted, 0, pose?.Turn);
            force += _forces.Bob(moment, stand, _cycle, pose);
        }

        force += _forces.Push(Velocity, balance.Support, _feel);
        Move(seconds, force, spin);

        Double3 along = Velocity - (_floor.Normal * Double3.Dot(Velocity, _floor.Normal));
        _posture.Step(_now, along.Length(), _stomp is { Ended: false }, dies: false);
        if (_posture.Stepping is { StepHeight: { } high } stepping)
        {
            foreach (ArcGaitLeg leg in _gaits)
            {
                if (leg.Does == ArcGaitFoot.Stands || stepping.StepsAgain)
                {
                    leg.StepNext(high);
                }
            }
        }

        _cycle.Step(seconds, order.Weak ? 0 : _forces.Wanted.Length(), Math.Abs(Spin.Z));
        Tread(seconds);
        _feel.Look(Location, Turn, _floor.Bottom);
        Pose();
    }

    /// <inheritdoc/>
    public void Break(Func<int, bool> attached)
    {
        int changed = _gaits.Count(leg => leg.Break(attached));
        if (changed == 0)
        {
            return;
        }

        Measure();
        Count();
    }

    /// <inheritdoc/>
    public void Fall(double seconds)
    {
        if (AtRest)
        {
            (Velocity, Spin) = (default, default);
            return;
        }

        _now += seconds;
        _fallen += seconds;
        _stomp = null;
        (Double3 at, Double3 velocity) = (Location, Velocity + (ArcHoverMath.Up * (ArcHoverTuning.GravityZ * seconds)));
        bool touches = Slide(ref at, velocity * seconds, ref velocity);
        (Location, Velocity) = (at, velocity);

        // It comes to lie along the ground, and its feet sink onto that.
        double share = 1 - Math.Exp(-seconds / LieSeconds);
        Quaternion lying = ArcHoverMath.FromZx(_floor.Normal, Ahead);
        Quaternion turn = ArcHoverMath.Slerp(Turn, lying, share);
        Spin *= Math.Exp(-seconds / LieSeconds);
        Turn = touches ? turn : Turned(Turn, Spin * seconds);
        foreach (ArcGaitLeg leg in _gaits)
        {
            leg.Sink(MomentOf(leg, seconds), FootFall * seconds);
        }

        _resting = touches && velocity.Length() < RestSpeed && Spin.Length() < RestSpin ? _resting + seconds : 0;
        Pose();
    }

    /// <inheritdoc/>
    public bool DropFrom(IReadOnlyList<int> gone)
    {
        if (!AtRest || !ArcSliding.LayOn(_collision, gone, Location, Location, _belly))
        {
            return false;
        }

        (_fallen, _resting) = (0, 0);
        return true;
    }

    // Moves the body by a force, for a mass of one.
    private void Move(double seconds, Double3 force, Double3 spin)
    {
        Double3 velocity = (Velocity + (force * seconds)) * (1 - (Drag * seconds));
        Double3 before = Location;
        double wanted = (velocity with { Z = 0 }).Length();
        Double3 at = before;
        Slide(ref at, velocity * seconds, ref velocity);
        at = _walkable.Keep(before, at, Ground.Z);
        Double3 moved = (at - before) * (1 / seconds);
        double level = (moved with { Z = 0 }).Length();
        if (level < (velocity with { Z = 0 }).Length())
        {
            velocity = moved with { Z = velocity.Z };
        }

        Blocked = wanted > StillSpeed && _forces.Wanted.Length() > StillSpeed && level < wanted / 2;
        Spin = spin * (1 - (SpinDrag * seconds));
        (Location, Velocity, Turn) = (at, velocity, Turned(Turn, Spin * seconds));
    }

    // Its belly rubs along what it touches.
    private bool Slide(ref Double3 at, Double3 way, ref Double3 velocity)
    {
        if (_collision is not null)
        {
            return ArcSliding.Move(_collision, _belly, ref at, way, ref velocity);
        }

        at += way;
        if (at.Z >= _floor.Bottom + _belly)
        {
            return false;
        }

        (at, velocity) = (at with { Z = _floor.Bottom + _belly }, ArcSliding.Rub(velocity, ArcHoverMath.Up));
        return true;
    }

    private void Tread(double seconds)
    {
        for (int group = 0; group < _timings.Length; group++)
        {
            _timings[group] = _cycle.Of(group);
        }

        foreach (ArcGaitLeg leg in _gaits)
        {
            leg.Step(MomentOf(leg, seconds), _timings[leg.Group].Later(leg.Later));
        }

        MoveStomp(seconds);
        Count();
    }

    // Goes by where the feet and the ground were at the end of the last step.
    private void Follow() => _floor.Follow(Location, Going() ?? Ahead, _landing.AsSpan(0, _lands), _standing.AsSpan(0, _stands), _feel.Highest);

    private void Look(double seconds) => _floor.Look(Location, Velocity, Going() ?? default, Ahead, seconds);

    private Double3? Going() => _forces.Wanted.Length() > StillSpeed ? ArcHoverMath.SafeNormal2D(_forces.Wanted) : null;

    private ArcGaitMoment MomentOf(double seconds, ArcStrideOrder order, ArcGaitPose? pose)
    {
        if (order.Place is not null)
        {
            (_rest, _speed) = (null, order.Speed);
        }

        // Told to stop, it is too heavy to do so at once: it swings back to where it was then, without turning round to that.
        Double3 goal = order.Place ?? (_rest ??= Location);
        Double3 facing = ((order.Face ?? order.Place ?? Location) - Location) with { Z = 0 };
        double left = order.Place is null ? ((goal - Location) with { Z = 0 }).Length() : Math.Max(0, order.Left);
        goal = pose is { } move ? Pulled(goal, move) : goal;
        return new ArcGaitMoment(seconds, Location, Turn, Velocity, Spin, goal, left, order.Bend, _speed, facing.Length() > StillSpeed ? facing.Normalized() : Ahead);
    }

    // It is pulled to where its move needs it, as hard as it is far from where it stopped.
    private static Double3 Pulled(Double3 stopped, ArcGaitPose move)
    {
        Double3 away = ArcHoverMath.SafeNormal2D(stopped - move.Place);
        return move.Place + ((away.LengthSquared() > 0 ? away : new Double3(1, 0, 0)) * move.Distance);
    }

    private ArcGaitLegMoment MomentOf(ArcGaitLeg leg, double seconds)
    {
        Double3 up = _floor.Normal;
        return new ArcGaitLegMoment(_now, seconds, Location, Turn, Velocity - (up * Double3.Dot(Velocity, up)), Spin, up, leg.Front ? _posture.Front : _posture.Others);
    }

    private void Count()
    {
        (_stands, _lands) = (0, 0);
        foreach (ArcGaitLeg leg in _gaits)
        {
            if (!leg.Counts)
            {
                continue;
            }

            if (leg.Carries)
            {
                _standing[_stands++] = leg.Contact;
            }
            else
            {
                _landing[_lands++] = leg.Contact;
            }
        }
    }

    // Where the legs' shapes end, seen from the ends they stand on.
    private void Measure()
    {
        for (int leg = 0; leg < _legs.Length; leg++)
        {
            _ends[leg] = _gaits[leg].Stump ? default : _legs[leg].Rest - _gaits[leg].Rest;
        }
    }

    private void Pose()
    {
        for (int leg = 0; leg < _legs.Length; leg++)
        {
            Double3 end = _gaits[leg].At + ArcHoverMath.Rotate(Turn, _ends[leg]);
            _poses[leg] = _gaits[leg].Stump ? _legs[leg].Aim(Location, Turn, end) : _legs[leg].Reach(Location, Turn, end);
        }
    }

    private static Quaternion Turned(Quaternion turn, Double3 by)
    {
        double angle = by.Length();
        if (angle < 1e-12)
        {
            return turn;
        }

        Double3 axis = by * (Math.Sin(angle / 2) / angle);
        return ArcHoverMath.Normalize(ArcHoverMath.Multiply(new Quaternion(axis.X, axis.Y, axis.Z, Math.Cos(angle / 2)), turn));
    }
}
