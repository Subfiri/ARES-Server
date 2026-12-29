using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>Where a walking ARC is to go in a step.</summary>
/// <param name="Place">The place to walk toward, or null to stand.</param>
/// <param name="Speed">Its top speed, in centimetres per second.</param>
/// <param name="Left">How far it still has to walk before it is to stand, in centimetres.</param>
/// <param name="Face">Where it is to turn to while it stands, or null.</param>
internal readonly record struct ArcStrideOrder(Double3? Place, double Speed, double Left, Double3? Face)
{
    /// <summary>To stand, turned toward a place or as it is.</summary>
    /// <param name="face">The place, or null.</param>
    /// <returns>The order.</returns>
    public static ArcStrideOrder Stand(Double3? face = null) => new(null, 0, 0, face);
}

/// <summary>The ground a foot stands on.</summary>
/// <param name="Place">Where, in world centimetres.</param>
internal readonly record struct ArcFooting(Double3 Place)
{
    /// <summary>The way up from it (unit).</summary>
    public Double3 Normal { get; init; } = ArcHoverMath.Up;

    /// <summary>What it is made of.</summary>
    public PhysicalSurfaceType Surface { get; init; }
}

/// <summary>
/// The body of an ARC that walks on its legs (<see cref="ArcWalkingProfile"/>), without any forces: it moves over the ground
/// as it is told, a foot that stands stays where it is, and each foot in its turn swings to the ground where the body will
/// need it. The body's height and tilt follow the ground its feet stand on, and how its legs are turned follows from
/// where its feet are (<see cref="ArcLeg"/>). It gives the same walk for the same orders.
/// </summary>
internal sealed partial class ArcStride
{
    // Speeds the body turns up to its fastest turn within, in degrees per second squared, and how hard it turns toward a
    // way: this many degrees per second for each degree it is off.
    private const double TurnGain = 200;
    private const double TurnPull = 3;

    // Seconds in which its height and tilt come most of the way to those of the ground.
    private const double SettleSeconds = 0.2;

    // This near to the height (centimetres) and the rise (per centimetre) it is to have, it has settled.
    private const double Settled = 1;
    private const double SettledTilt = 0.01;

    // It turns before it walks when its way is farther off than this, in degrees.
    private const double WalkAngle = 75;

    // A foot steps again when it stands farther than this from where it belongs, once the ARC stands (centimetres).
    private const double Untidy = 25;

    // Below this speed (centimetres and degrees per second) it stands.
    private const double StillSpeed = 1;

    // Ground is looked for this far above and below where it is expected, in centimetres, and a foot stands on none steeper
    // than this, in degrees. Where the ways lead over higher steps, it is looked for from up there first.
    private const double LookDown = 500;
    private const double SteepestFoothold = 60;
    private static readonly double[] s_lookUps = [160, 80, 30];

    // When there is no ground where a foot should land, or its leg does not reach there, it lands this much of the way there instead.
    private static readonly double[] s_shorter = [1, 0.75, 0.5, 0.25, 0];

    // How far its middle may be off the ground its size can walk on, and how far that is looked for, in centimetres.
    private const double EdgeRoom = 30;
    private const double EdgeReach = 300;

    // How much room a swinging foot keeps above what is in its way, in centimetres.
    private const double FootRoom = 15;

    // The share of the room below its body (its belly) that is left at least where the ground rises too fast for it, and for how
    // many seconds of its way it sees the ground rise.
    private const double LeastBelly = 0.5;
    private const double RiseAhead = 0.3;

    // Before steps higher than usual it looks as far ahead as it is wide, at this many places, and rises bit by bit on the way there.
    // It rises and sinks no faster than this there, in centimetres per second, or this many times as fast as it walks.
    private const int RiseLooks = 3;
    private const double RiseSpeed = 300;
    private const double RiseShare = 1.5;

    // A foot steps out of its turn when its leg misses it by more than this, in centimetres, and never again before it stood
    // for this share of a stride.
    private const double Strain = 8;
    private const double LeastStand = 0.25;

    // A standing foot drags along when its leg misses it by more than this, in centimetres, most of the way within this many seconds.
    private const double DragRoom = 2;
    private const double DragSeconds = 0.05;

    // Where the ground it would drag to is this much higher or lower, such as past an edge, it steps instead, in centimetres.
    private const double DragStep = 40;

    // Share of its swing after which a foot no longer changes where it lands.
    private const double Decided = 0.7;

    // How it falls once it is dead: how fast a foot follows its leg (centimetres per second), and when it lies still: slower
    // than this for so long, or after so long at last.
    private const double FootFall = 600;
    private const double RestSpeed = 10;
    private const double RestSeconds = 0.5;
    private const double MostFallSeconds = 20;

    // How it lands from a jump: the ball that carries it through the map, how fast it loses its speed along the ground on its
    // way down (a share per second), the speed downward from which nothing but its weight pulls it, the most speed it lands
    // with, how low its feet hang (as a share of its height), and after how many seconds in the air it fell out of the map.
    private const double JumpRoom = 100;
    private const double JumpBraking = 3;
    private const double FallSpeed = 1000;
    private const double LandingSpeed = 300;

    // How far below the top of a jump it looks for the ground it lands on, in centimetres.
    private const double LandingReach = 6000;
    private const double Hanging = 0.85;
    private const double MostFlightSeconds = 20;

    // It also lands where there is no ground for its feet, once something held it up for so many steps.
    private const int HeldSteps = 10;
    private const double HeldSpeed = 200;

    private static readonly double s_leastUp = Math.Cos(SteepestFoothold * Math.PI / 180);

    private readonly ArcWalkingProfile _profile;
    private readonly CollisionWorld? _collision;
    private readonly IGroundPaths? _paths;
    private readonly ArcLeg[] _legs;
    private readonly ArcFootStance[] _stances;
    private readonly Foot[] _feet;
    private readonly ArcLegPose[] _poses;

    // From how far above it looks for ground, the highest first, and how far below.
    private readonly double[] _lookUps;
    private readonly double _lookDown;

    // From where a foot touches the ground up to its ankle, where its leg ends.
    private readonly Double3 _ankle;

    // Its middle on the ground (level), its turn about the vertical in degrees, and how fast both change.
    private Double3 _at;
    private double _yaw;
    private Double3 _level;
    private double _yawRate;

    // Where it is on the ground its size can walk on, which it does not walk off; null while it is somewhere else.
    private GroundSpot? _spot;

    // The height of the level ground it walks on without a map.
    private double _bottom;

    // The plane its feet stand on: its height below the middle, and how it rises ahead and to the right.
    private double _floor;
    private double _ahead;
    private double _right;

    // How far it is in its stride, from 0 to 1.
    private double _stride;

    // Its height above the plane, which changes with how many legs it has left; and since when it falls, and lies still, once it is dead.
    private double _height;

    // How far it is lifted off that height, to keep its room above what is between its feet.
    private double _lifted;
    private double _fallen;
    private double _resting;

    // The jump it is in, for how long, and for how many steps something held it up on its way down.
    private ArcJumpPlan _jump;
    private double _flown;
    private int _held;

    /// <summary>A walking body.</summary>
    /// <param name="profile">How it walks.</param>
    /// <param name="walker">Its bodies and joints.</param>
    /// <param name="collision">The map's collision, or null for level ground where it starts.</param>
    /// <param name="paths">The ground its size can walk on, or null when it may walk anywhere.</param>
    /// <exception cref="GameDataException">The profile's feet are not the ARC's.</exception>
    public ArcStride(ArcWalkingProfile profile, ArcWalker walker, CollisionWorld? collision, IGroundPaths? paths = null)
    {
        (_profile, _collision, _paths, _ankle) = (profile, collision, paths, ArcHoverMath.Up * profile.AnkleHeight);
        ArcWalkerBody[] lowers = [.. walker.Bodies.Where(body => body.Foot is not null)];
        _legs = [.. lowers.Select(lower => new ArcLeg(walker.Bodies.First(body => body.PartId == lower.Joint?.ParentPartId), lower))];
        _stances = [.. lowers.Select(lower => profile.Stance.FirstOrDefault(stance => stance.Bone == lower.Bone)
            ?? throw new GameDataException($"The ARC walker {walker.ArcClass} has a foot at {lower.Bone}, which its walk does not name"))];
        (_feet, _poses, _height) = (new Foot[_legs.Length], new ArcLegPose[_legs.Length], profile.Height + profile.Rise);
        _feetRadius = profile.FeetRadius;

        List<double> lookUps = [.. s_lookUps];
        for (double step = paths?.StepHeight ?? 0; step > s_lookUps[0]; step /= 2)
        {
            lookUps.Insert(lookUps.Count - s_lookUps.Length, step);
        }

        (_lookUps, _lookDown) = ([.. lookUps], Math.Max(LookDown, lookUps[0]));
    }

    /// <summary>Its middle, in world centimetres.</summary>
    public Double3 Location { get; private set; }

    /// <summary>How its body is turned.</summary>
    public Quaternion Turn { get; private set; } = Quaternion.Identity;

    /// <summary>How fast its middle moves, in centimetres per second.</summary>
    public Double3 Velocity { get; private set; }

    /// <summary>How fast its body turns, in radians per second.</summary>
    public Double3 Spin { get; private set; }

    /// <summary>The ground below its middle.</summary>
    public Double3 Ground => _at with { Z = _floor };

    /// <summary>Where its ways start: the place nearest its middle on the ground its size can walk on, or the ground below it elsewhere.</summary>
    public Double3 Start => _spot is { } spot ? Double3.From(spot.Place) : Ground;

    /// <summary>Whether it is off the ground its size can walk on, such as after a jump, or on a piece of it too small to walk around on.</summary>
    public bool Astray => _paths is not null && !(Own() is { } spot && _paths.IsRoomy(spot.Piece));

    /// <summary>Where it can stand near a place: on the piece of ground it is on or another it can walk around on, or else on any.</summary>
    /// <param name="place">The place, in world centimetres.</param>
    /// <param name="reach">How far from it, seen from above, in centimetres.</param>
    /// <returns>The place itself when it is on that ground, the nearest on it, or null when there is none.</returns>
    public Double3? Standable(Double3 place, double reach)
    {
        if (_paths is null)
        {
            return place;
        }

        GroundSpot? near = _paths.Spot(place.ToVector3D(), reach, null);
        if (near is { } any && !_paths.IsRoomy(any.Piece) && Own() is { } own)
        {
            // Rather not onto a small piece, though it can jump free from there.
            near = _paths.Spot(place.ToVector3D(), reach, own.Piece) ?? near;
        }

        if (near is not { } spot)
        {
            return null;
        }

        Double3 stand = Double3.From(spot.Place);
        return ((stand - place) with { Z = 0 }).Length() > EdgeRoom ? stand : place;
    }

    /// <summary>Where it faces, level.</summary>
    public Double3 Ahead => Forward(_yaw);

    /// <summary>Its legs.</summary>
    public IReadOnlyList<ArcLeg> Legs => _legs;

    /// <summary>How its legs are, in the order of <see cref="Legs"/>.</summary>
    public IReadOnlyList<ArcLegPose> Poses => _poses;

    /// <summary>Whether it stands still with each foot where it belongs.</summary>
    public bool Still { get; private set; }

    /// <summary>Whether a foot stands, not swings.</summary>
    /// <param name="leg">The leg.</param>
    /// <returns>False while it swings.</returns>
    public bool Stands(int leg) => _feet[leg] is { Swings: false, Lost: false };

    /// <summary>Whether a foot is on its way to its next place.</summary>
    /// <param name="leg">Index in <see cref="Legs"/>.</param>
    /// <returns>True in a step; false for a leg that is gone.</returns>
    public bool Swings(int leg) => _feet[leg] is { Swings: true, Lost: false };

    /// <summary>Where the sole of a foot is, in world centimetres.</summary>
    /// <param name="leg">Index in <see cref="Legs"/>.</param>
    /// <returns>The place.</returns>
    public Double3 FootAt(int leg) => _feet[leg].At;

    /// <summary>What a foot stands on, or lands on next.</summary>
    /// <param name="leg">The leg.</param>
    /// <returns>The ground there.</returns>
    public ArcFooting Footing(int leg) => _feet[leg].Footing with { Place = _feet[leg].To };

    /// <summary>How far it is in its stride, from 0 to 1, and how many seconds one takes it now.</summary>
    public (double Phase, double Seconds) Cycle => (_stride, StepAt(_level.Length()).Seconds);

    /// <summary>Whether the edge of the ground its size can walk on holds it up: it hardly gets on the way it is to go.</summary>
    public bool Blocked { get; private set; }

    /// <summary>Whether it is in the air on a jump.</summary>
    public bool Airborne { get; private set; }

    /// <summary>Whether it fell out of the map.</summary>
    public bool Lost => Airborne && _flown > MostFlightSeconds;

    /// <summary>The share of its legs it still has.</summary>
    public double LegsLeft
    {
        get
        {
            int left = 0;
            foreach (ref readonly Foot foot in _feet.AsSpan())
            {
                left += foot.Lost ? 0 : 1;
            }

            return (double)left / _feet.Length;
        }
    }

    /// <summary>The share of its speed it has left with the legs it lost.</summary>
    public double SpeedLeft => Limp?.Speed ?? 1;

    /// <summary>How far its body is tilted, in degrees.</summary>
    public double Tilt => Math.Acos(Math.Clamp(ArcHoverMath.Rotate(Turn, ArcHoverMath.Up).Z, -1, 1)) * 180 / Math.PI;

    /// <summary>Whether it lies still, once it falls (<see cref="Fall"/>).</summary>
    public bool AtRest => _resting >= RestSeconds || _fallen >= MostFallSeconds;

    /// <summary>How it walks with the legs it lost; null while it has all of them.</summary>
    private ArcLimp? Limp
    {
        get
        {
            int lost = 0;
            foreach (ref readonly Foot foot in _feet.AsSpan())
            {
                lost += foot.Lost ? 1 : 0;
            }

            return lost == 0 ? null : _profile.Limps[Math.Min(lost, _profile.Limps.Count) - 1];
        }
    }

    /// <summary>Takes a leg away: it no longer stands on it. What is left of the leg moves as if the foot were still there.</summary>
    /// <param name="leg">The leg.</param>
    public void Lose(int leg)
    {
        _feet[leg] = _feet[leg] with { Lost = true };
        Still = false;
    }

    /// <summary>Whether a jump into the air comes down on ground with room for it to walk on, with nothing in the way.</summary>
    /// <param name="plan">The jump.</param>
    /// <returns>Whether it does; always true where it knows no ways.</returns>
    public bool Frees(ArcJumpPlan plan)
    {
        if (_paths is null || _collision is null)
        {
            return true;
        }

        // It loses the rest of its speed over the ground on its way down.
        Double3 over = plan.Top + ((plan.Velocity with { Z = 0 }) * (1 / JumpBraking));
        return _collision.Raycast(over.ToVector3D(), -System.Numerics.Vector3.UnitZ, LandingReach, GameCollisionChannels.Minion, CollisionComplexity.Simple) is { Distance: > 0 } ground
            && _paths.Spot(ground.Point, EdgeRoom, null) is { } spot && _paths.IsRoomy(spot.Piece)
            && (plan with { Landing = Double3.From(ground.Point) }).Fits(_collision, Location, _height);
    }

    /// <summary>Throws it into the air (<see cref="Fly"/>).</summary>
    /// <param name="plan">The jump.</param>
    public void Jump(ArcJumpPlan plan)
    {
        (_jump, _flown, _held, Velocity, Airborne, Still) = (plan, 0, 0, plan.Velocity, true, false);
        _lifted = 0;
        (_level, _yawRate, _stride) = (default, 0, 0);
        for (int leg = 0; leg < _feet.Length; leg++)
        {
            _feet[leg] = _feet[leg] with { Swings = true };
        }
    }

    /// <summary>Moves it on through the air, until its feet are on the ground again: up, then down hard, its legs hanging below it.</summary>
    /// <param name="seconds">For how long.</param>
    public void Fly(double seconds)
    {
        _flown += seconds;
        bool falls = _flown > _jump.RiseSeconds;
        Double3 velocity = Velocity;
        if (falls)
        {
            double kept = Math.Exp(-JumpBraking * seconds);
            velocity = new Double3(velocity.X * kept, velocity.Y * kept, velocity.Z);
        }

        double pull = 1 + (falls && velocity.Z > -FallSpeed ? _jump.FallFactor : 0);
        velocity += ArcHoverMath.Up * (ArcHoverTuning.GravityZ * pull * seconds);
        (Double3 before, Double3 at) = (Location, Location);
        bool touches = ArcSliding.Move(_collision, JumpRoom, ref at, (Velocity + velocity) * (seconds / 2), ref velocity);
        _held += falls && touches && velocity.Z > -HeldSpeed ? 1 : 0;
        double share = 1 - Math.Exp(-seconds / SettleSeconds);
        (_ahead, _right, _roll) = (_ahead * (1 - share), _right * (1 - share), _roll * (1 - share));
        Quaternion turn = Rolled();
        Spin = Between(Turn, turn) * (1 / seconds);
        (Location, Turn, Velocity, _at, _floor) = (at, turn, velocity, at with { Z = 0 }, at.Z - _height);
        // Thrown at something far below, it still has the ground it left under it at first.
        if (velocity.Z <= 0 && (falls || touches) && Floor(at, at.Z - _height) is { } floor && at.Z - floor <= _height)
        {
            Land(floor);
        }
        else if (_held >= HeldSteps)
        {
            Land(at.Z - JumpRoom);
        }
        else
        {
            for (int leg = 0; leg < _feet.Length; leg++)
            {
                Double3 foot = _feet[leg].At + (at - before);
                foot += ((Home(leg, _at, _yaw) with { Z = at.Z - (_height * Hanging) }) - foot) * share;
                _feet[leg] = _feet[leg] with { At = foot, To = foot };
            }
        }

        Pose();
    }

    // The ground its size can walk on where it is, if any.
    private GroundSpot? Own() => _spot ?? _paths?.Spot(Ground.ToVector3D(), EdgeRoom, null);

    // It stands where it came down, its body as low as it came; it rises on its legs again as it goes on.
    private void Land(double floor)
    {
        (Airborne, _spot, _floor, _ahead, _right) = (false, null, floor, 0, 0);
        _height = Math.Max(Location.Z - floor, _profile.Belly);
        Double3 level = Velocity with { Z = 0 };
        _level = level * Math.Min(1, LandingSpeed / Math.Max(level.Length(), 1));
        for (int leg = 0; leg < _feet.Length; leg++)
        {
            Double3 home = Home(leg, _at, _yaw);
            _feet[leg] = new Foot(FirstFoothold(leg, home) ?? new ArcFooting(home with { Z = floor })) { Lost = _feet[leg].Lost };
        }
    }

    /// <summary>Lets a wreck that lies still fall on, when it lay on placed bodies that are gone.</summary>
    /// <param name="gone">The bodies, by index in the map's placements.</param>
    /// <returns>Whether it falls.</returns>
    public bool DropFrom(IReadOnlyList<int> gone)
    {
        if (!AtRest || !ArcSliding.LayOn(_collision, gone, Location, Location, _profile.Belly))
        {
            return false;
        }

        (_fallen, _resting) = (0, 0);
        return true;
    }

    /// <summary>Lets it fall, once it is dead: its body drops and slides until it lies on the ground, and its feet slide to where its legs leave them.</summary>
    /// <param name="seconds">For how long.</param>
    public void Fall(double seconds)
    {
        if (AtRest)
        {
            (Velocity, Spin) = (default, default);
            return;
        }

        Airborne = false;
        _fallen += seconds;
        Double3 at = Location;
        Double3 velocity = Velocity + (ArcHoverMath.Up * (ArcHoverTuning.GravityZ * seconds));
        bool touches = ArcSliding.Move(_collision, _profile.Belly, ref at, velocity * seconds, ref velocity);
        if (_collision is null && at.Z < _bottom + _profile.Belly)
        {
            (at, velocity, touches) = (at with { Z = _bottom + _profile.Belly }, ArcSliding.Rub(velocity, ArcHoverMath.Up), true);
        }

        (Location, Velocity, _at) = (at, velocity, at with { Z = 0 });
        _floor = Floor(at, at.Z - _profile.Belly) ?? _floor;
        for (int leg = 0; leg < _feet.Length; leg++)
        {
            // Where the leg puts it, on the ground there.
            Double3 foot = _feet[leg].At;
            Double3 end = _poses[leg].Foot - _ankle;
            Double3 way = end with { Z = Floor(end, _floor) ?? end.Z } - foot;
            double far = way.Length();
            foot += far > FootFall * seconds ? way * (FootFall * seconds / far) : way;
            _feet[leg] = _feet[leg] with { At = foot, To = foot, Swings = false };
        }

        double share = 1 - Math.Exp(-seconds / SettleSeconds);
        (_, double ahead, double right) = Plane();
        (_ahead, _right, _roll) = (_ahead + ((ahead - _ahead) * share), _right + ((right - _right) * share), _roll * (1 - share));
        Quaternion turn = Rolled();
        Spin = Between(Turn, turn) * (1 / seconds);
        Turn = turn;
        _resting = touches && velocity.Length() < RestSpeed && Spin.Length() < 0.1 ? _resting + seconds : 0;
        Pose();
    }

    /// <summary>How far a foot is from where its step puts it, because the leg does not reach there.</summary>
    /// <param name="leg">The leg.</param>
    /// <returns>The distance, in centimetres.</returns>
    public double Misses(int leg) => (_poses[leg].Foot - _ankle - _feet[leg].At).Length();

    /// <summary>Puts it somewhere, standing.</summary>
    /// <param name="ground">The ground below its middle, in world centimetres.</param>
    /// <param name="yaw">Where it faces, in degrees.</param>
    public void Place(Double3 ground, double yaw)
    {
        (_at, _yaw, _level, _yawRate, _stride) = (ground, yaw, default, 0, 0);
        (_bottom, _floor, _ahead, _right, _spot) = (ground.Z, ground.Z, 0, 0, null);
        Turn = ArcHoverMath.FromZx(ArcHoverMath.Up, Forward(yaw));
        for (int leg = 0; leg < _legs.Length; leg++)
        {
            Double3 home = Home(leg, _at, _yaw);
            _feet[leg] = new Foot(FirstFoothold(leg, home) ?? new ArcFooting(home)) { Stood = double.PositiveInfinity };
        }

        (_floor, _ahead, _right) = Plane();
        _lifted = 0;
        _lifted = Math.Max(0, Lack(Body(new ArcStrideStep(0, 1, 1, 0, 0, 0)).Location, _profile.Belly));
        (Location, Turn) = Body(new ArcStrideStep(0, 1, 1, 0, 0, 0));
        (Velocity, Spin, Still) = (default, default, true);
        Pose();
    }

    /// <summary>Moves it on.</summary>
    /// <param name="seconds">For how long.</param>
    /// <param name="order">Where it is to go.</param>
    public void Step(double seconds, ArcStrideOrder order)
    {
        if (Still && order.Place is null && (order.Face is not { } face || Math.Abs(Off(face)) < 1))
        {
            (Velocity, Spin) = (default, default);
            return;
        }

        Drive(seconds, Array.Exists(_feet, foot => foot.Stomps) ? ArcStrideOrder.Stand() : order);
        double speed = _level.Length();
        ArcStrideStep step = StepAt(speed);
        Tread(seconds, step);

        double share = 1 - Math.Exp(-seconds / SettleSeconds);
        (double floor, double ahead, double right) = Plane();
        if (Limp is { Speed: 0 } || Legless)
        {
            // Too few legs are left to stand on: the ground below it holds it, wherever its feet were.
            floor = Top(Location, _spot?.Place.Z ?? _floor) ?? floor;
        }

        // The floor below the middle moves on with the slope, and settles on what the feet say.
        _height += (Rides() - _height) * share;
        _floor += ((_ahead * Double3.Dot(_level, Forward(_yaw))) + (_right * Double3.Dot(_level, Forward(_yaw + 90)))) * seconds;
        (_floor, _ahead, _right) = (_floor + ((floor - _floor) * share), _ahead + ((ahead - _ahead) * share), _right + ((right - _right) * share));

        (Double3 location, Quaternion turn) = Body(step);
        double lack = Lack(location, _profile.Belly);
        double lift = _lifted + Math.Max(lack, Lack(location + (_level * RiseAhead), _profile.Belly));
        for (int look = 1; look <= RiseLooks && _lookUps[0] > s_lookUps[0] && speed > StillSpeed; look++)
        {
            Double3 further = _level * (_profile.BodyRadius * look / (RiseLooks * speed));
            lift = Math.Max(lift, (_lifted + Lack(location + further, _profile.Belly)) * (1 - (look / (RiseLooks + 1.0))));
        }

        double most = _lookUps[0] > s_lookUps[0] ? Math.Max(RiseSpeed, speed * RiseShare) * seconds : double.PositiveInfinity;
        double lifted = Math.Max(0, _lifted + Math.Clamp((lift - _lifted) * share, -most, most));
        lifted = Math.Max(lifted, _lifted + lack - (_profile.Belly * (1 - LeastBelly)));
        location += ArcHoverMath.Up * (lifted - _lifted);
        bool high = Math.Abs(Math.Max(lift, 0) - lifted) < Settled;
        _lifted = lifted;
        Velocity = (location - Location) * (1 / seconds);
        Spin = Between(Turn, turn) * (1 / seconds);
        (Location, Turn) = (location, turn);
        Still = order.Place is null && speed < StillSpeed && Math.Abs(_yawRate) < StillSpeed && Array.TrueForAll(_feet, foot => !foot.Swings) && Tidy() && high && Settles(floor, ahead, right);
        Pose();
        Drag(seconds);
    }

    // Whether its body is as high and as level as its feet put it: it may just have lost a leg or landed.
    private bool Settles(double floor, double ahead, double right) =>
        Math.Abs(Rides() - _height) < Settled && Math.Abs(floor - _floor) < Settled
        && Math.Abs(ahead - _ahead) < SettledTilt && Math.Abs(right - _right) < SettledTilt;

    private static Double3 Forward(double yaw)
    {
        (double sine, double cosine) = Math.SinCos(yaw * Math.PI / 180);
        return new Double3(cosine, sine, 0);
    }

    // The way from one turn to another, as an axis times an angle in radians.
    private static Double3 Between(Quaternion from, Quaternion to)
    {
        Quaternion way = ArcHoverMath.Multiply(to, new Quaternion(-from.X, -from.Y, -from.Z, from.W));
        Double3 axis = new Double3(way.X, way.Y, way.Z) * (way.W < 0 ? -1 : 1);
        double sine = axis.Length();
        return sine < 1e-9 ? axis * 2 : axis * (2 * Math.Atan2(sine, Math.Abs(way.W)) / sine);
    }

    // How far to the right a place is off its heading, in degrees.
    private double Off(Double3 place) =>
        ArcHoverMath.NormalizeAxis((Math.Atan2(place.Y - _at.Y, place.X - _at.X) * 180 / Math.PI) - _yaw);

    // Turns and moves the body as told.
    private void Drive(double seconds, ArcStrideOrder order)
    {
        Double3? goal = order.Place ?? order.Face;
        double off = goal is { } place && ((place - _at) with { Z = 0 }).Length() > 1 ? Off(place) : 0;
        double fastest = _profile.TurnRate * (Limp?.Speed ?? 1);
        double rate = Math.Clamp(off * TurnPull, -fastest, fastest);
        _yawRate += Math.Clamp(rate - _yawRate, -TurnGain * seconds, TurnGain * seconds);
        _yaw = ArcHoverMath.NormalizeAxis(_yaw + (_yawRate * seconds));

        Double3 wanted = default;
        if (order.Place is { } next && Math.Abs(off) < WalkAngle)
        {
            Double3 way = ArcHoverMath.SafeNormal2D(next - _at);
            double slope = Math.Atan((_ahead * Double3.Dot(way, Forward(_yaw))) + (_right * Double3.Dot(way, Forward(_yaw + 90)))) * 180 / Math.PI;
            double top = order.Speed * Climb(slope) * Math.Cos(off * Math.PI / 180) * (Limp?.Speed ?? 1);
            wanted = way * Math.Min(top, Math.Sqrt(2 * _profile.Acceleration * Math.Max(order.Left, 0)));
        }

        Double3 change = wanted - _level;
        double most = _profile.Acceleration * seconds;
        _level += change.Length() > most ? change * (most / change.Length()) : change;
        Double3 before = _at;
        double speed = _level.Length();
        _at = Keep(_at + (_level * seconds));
        _level = (_at - before) * (1 / seconds);
        Blocked = speed > StillSpeed && _level.Length() < speed / 2;
    }

    // It slides along the edge of the ground its size can walk on and around standing arrivals (such as landed extractors);
    // one that came from elsewhere, such as from a jump, walks freely until it is back there.
    private Double3 Keep(Double3 place)
    {
        if (_paths is null)
        {
            return KeepOutOfArrivals(place);
        }

        Double3 kept = place;
        // Looked for at the height of that ground, which the map's collision lies a little off.
        if (_paths.Spot((place with { Z = _spot?.Place.Z ?? _floor }).ToVector3D(), EdgeReach, _spot?.Piece) is not { } near)
        {
            _spot = null;
        }
        else
        {
            Double3 outward = (place - Double3.From(near.Place)) with { Z = 0 };
            double off = outward.Length();
            if (off <= EdgeRoom)
            {
                _spot = near;
            }
            else if (_spot is not null)
            {
                _spot = near;
                kept = place - (outward * (1 - (EdgeRoom / off)));
            }
        }

        return KeepOutOfArrivals(kept);
    }

    // Stops and slides a walking ARC along any standing arrival (such as a landed extractor) in its way.
    private Double3 KeepOutOfArrivals(Double3 target)
    {
        if (_collision is null)
        {
            return target;
        }

        double centerZ = _floor + _height;
        Double3 start = _at with { Z = centerZ };
        Double3 end = target with { Z = centerZ };
        Double3 move = end - start;
        double length = move.Length();
        if (length <= 0 || _collision.SweepArrivals(start.ToVector3D(), end.ToVector3D(), _profile.BodyRadius, GameCollisionChannels.Minion) is not { } hit)
        {
            return target;
        }

        Double3 normal = ArcHoverMath.SafeNormal2D(Double3.From(hit.Normal));
        if (hit.StartPenetrating)
        {
            // Already inside: allow moving away from the hit normal, block moving deeper.
            double into = Double3.Dot(move, normal);
            return into < 0 ? _at + ((move - (normal * into)) with { Z = 0 }) : target;
        }

        double frac = Math.Clamp(hit.Distance / length, 0, 1);
        Double3 contact = _at + (move * frac) with { Z = 0 };
        Double3 remaining = move * (1 - frac);
        double against = Double3.Dot(remaining, normal);
        Double3 slide = against < 0 ? remaining - (normal * against) : remaining;
        return contact + (slide with { Z = 0 });
    }

    // Moves the stride and the feet on.
    private void Tread(double seconds, ArcStrideStep step)
    {
        bool moves = _level.Length() >= StillSpeed || Math.Abs(_yawRate) >= StillSpeed;
        if (!moves && Array.TrueForAll(_feet, foot => !foot.Swings) && Tidy())
        {
            _stride = 0;
            return;
        }

        _stride = (_stride + (seconds / step.Seconds)) % 1;
        double swing = 1 - step.Standing;
        // While one stomps, the others stand once they have done the step they were on.
        bool stomps = Array.Exists(_feet, foot => foot.Stomps);
        for (int leg = 0; leg < _feet.Length; leg++)
        {
            ref Foot foot = ref _feet[leg];
            if (foot.Stomps)
            {
                MoveStomp(seconds, ref foot);
                continue;
            }

            if (!foot.Swings)
            {
                foot = foot with { Stood = foot.Stood + seconds, Kept = foot.Kept && !moves };
                double turn = ((_stride - _stances[leg].Phase + 1) % 1) / swing;
                bool due = turn <= 0.5 && foot.Stood >= LeastStand * step.Seconds && (moves || !Near(leg));
                double miss = foot.Lost ? 0 : Misses(leg);
                if (stomps || (!due && !(miss > Strain && !foot.Kept && Standing() > (miss > 2 * Strain ? 1 : 2))))
                {
                    continue;
                }

                foot = foot with { Swings = true, From = foot.At, To = foot.At, Through = 0, Lift = step.Lift, Kept = !moves };
            }

            foot = foot with { Through = foot.Through + (seconds / Math.Max(swing * step.Seconds, foot.Takes)), Kept = foot.Kept && !moves };
            if (foot.Through >= 1)
            {
                foot = new Foot(foot.Footing with { Place = foot.To }) { Lost = foot.Lost, Kept = foot.Kept };
                continue;
            }

            Swing(leg, ref foot, step);
        }
    }

    private int Standing()
    {
        int standing = 0;
        foreach (ref readonly Foot foot in _feet.AsSpan())
        {
            standing += foot.Swings || foot.Lost ? 0 : 1;
        }

        return standing;
    }

    private void Swing(int leg, ref Foot foot, ArcStrideStep step)
    {
        double done = foot.Through;
        if (done < Decided)
        {
            // Where the foot belongs when the ARC is halfway through standing on it.
            double landing = (1 - done) * (1 - step.Standing) * step.Seconds;
            double middle = landing + (step.Standing * step.Seconds / 2);
            Double3 home = Home(leg, _at + (_level * middle), _yaw + (_yawRate * middle));
            Double3 under = Home(leg, _at, _yaw);
            double least = double.PositiveInfinity;
            // Its leg is to reach there from where the body is when it lands on it, and still when it leaves it.
            (Double3 lands, Double3 leaves) = (Location + (_level * landing), Location + (_level * (middle + (middle - landing))));
            foreach (double share in s_shorter)
            {
                if (Foothold(leg, Ground, under + ((home - under) * share), lands, leaves, out double miss) is not { } hold)
                {
                    continue;
                }

                if (miss < least)
                {
                    (foot, least) = (foot with { To = hold.Place, Footing = hold }, miss);
                }

                if (miss <= Strain)
                {
                    break;
                }
            }

            Double3 half = (foot.From + foot.To) * 0.5;
            double rise = Top(half, Math.Max(foot.From.Z, foot.To.Z)) is { } between ? between - half.Z + FootRoom : 0;
            foot = foot with { Lift = Math.Max(step.Lift, rise) };
        }

        double eased = done * done * (3 - (2 * done));
        foot = foot with { At = foot.From + ((foot.To - foot.From) * eased) + (ArcHoverMath.Up * (4 * foot.Lift * done * (1 - done))) };
    }

    // Where a foot belongs for a place and a turn of the ARC, on the plane it stands on.
    private Double3 Home(int leg, Double3 at, double yaw)
    {
        ArcFootStance stance = _stances[leg];
        return at + (Forward(yaw) * stance.Forward) + (Forward(yaw + 90) * stance.Right);
    }

    // Ground a foot can stand on at a place, looked for around the plane the ARC stands on: the highest there that its leg reaches
    // from both places of the body, or else the one it misses by the least.
    private ArcFooting? Foothold(int leg, Double3 ground, Double3 place, Double3 lands, Double3 leaves, out double miss)
    {
        Double3 way = place - ground;
        double expected = ground.Z + (_ahead * Double3.Dot(way, Forward(_yaw))) + (_right * Double3.Dot(way, Forward(_yaw + 90)));
        if (_collision is null)
        {
            Double3 level = place with { Z = _bottom };
            miss = Miss(level);
            return new ArcFooting(level);
        }

        ArcFooting? best = null;
        miss = double.PositiveInfinity;
        for (int look = 0; look < _lookUps.Length; look++)
        {
            if (Below(place, expected, _lookUps[look]) is not { } hit)
            {
                continue;
            }

            Double3 at = Double3.From(hit.Point);
            if (hit.Normal.Z >= s_leastUp && Miss(at) is var off && off < miss)
            {
                (best, miss) = (new ArcFooting(at) { Normal = Double3.From(hit.Normal), Surface = hit.Surface }, off);
            }

            // Looked for from lower, it would be the same ground.
            if (miss <= Strain || _lookUps[look] <= s_lookUps[0] || at.Z < expected + _lookUps[look + 1])
            {
                break;
            }
        }

        return best;

        double Miss(Double3 at) => Math.Max(_legs[leg].Miss(lands, Turn, at + _ankle), _legs[leg].Miss(leaves, Turn, at + _ankle));
    }

    // Where a foot is put down when it did not step there: where it belongs, or nearer the middle when there is nothing to stand on, such as past an edge.
    private ArcFooting? FirstFoothold(int leg, Double3 home)
    {
        Double3 body = Ground + (ArcHoverMath.Up * _profile.Height);
        foreach (double share in s_shorter)
        {
            if (Foothold(leg, Ground, Ground + ((home - Ground) * share), body, body, out _) is { } hold)
            {
                return hold;
            }
        }

        return null;
    }

    // How high the ground is at a place near where it is expected, and what it can step on there.
    private double? Floor(Double3 place, double expected) => Floor(place, expected, s_lookUps);

    private double? Top(Double3 place, double expected) => Floor(place, expected, _lookUps);

    // Looked for from lower when there is something solid right where the look starts, such as a roof.
    private double? Floor(Double3 place, double expected, double[] lookUps)
    {
        if (_collision is null)
        {
            return _bottom;
        }

        foreach (double above in lookUps)
        {
            if (Below(place, expected, above) is { } hit)
            {
                return hit.Point.Z;
            }
        }

        return null;
    }

    // The ground below a place, looked for from this far above where it is expected; null when that is inside something.
    private CollisionHit? Below(Double3 place, double expected, double above) =>
        _collision?.Raycast(new Vector3D(place.X, place.Y, expected + above), -System.Numerics.Vector3.UnitZ, above + _lookDown, GameCollisionChannels.Minion, CollisionComplexity.Simple)
            is { Distance: > 0 } hit ? hit : null;

    private bool Tidy()
    {
        for (int leg = 0; leg < _feet.Length; leg++)
        {
            if (!Near(leg))
            {
                return false;
            }
        }

        return true;
    }

    private bool Near(int leg) => _feet[leg].Kept || ((_feet[leg].At - Home(leg, _at, _yaw)) with { Z = 0 }).Length() <= Untidy;

    // The plane through where the feet stand or will land, with the least squares off it: its height at the middle and its rise ahead and to the right.
    private (double Floor, double Ahead, double Right) Plane()
    {
        (Double3 forward, Double3 right) = (Forward(_yaw), Forward(_yaw + 90));

        // Where a leg is gone, the body sags.
        double sag = Limp?.Sag ?? 0;
        Double3 middle = default;
        foreach (ref readonly Foot foot in _feet.AsSpan())
        {
            middle += (foot.Bears - (ArcHoverMath.Up * (foot.Lost ? sag : 0))) * (1.0 / _feet.Length);
        }

        (double xx, double xy, double yy, double xz, double yz) = (0, 0, 0, 0, 0);
        foreach (ref readonly Foot foot in _feet.AsSpan())
        {
            Double3 way = foot.Bears - (ArcHoverMath.Up * (foot.Lost ? sag : 0)) - middle;
            (double x, double y) = (Double3.Dot(way, forward), Double3.Dot(way, right));
            (xx, xy, yy, xz, yz) = (xx + (x * x), xy + (x * y), yy + (y * y), xz + (x * way.Z), yz + (y * way.Z));
        }

        double size = (xx * yy) - (xy * xy);
        (double ahead, double aside) = size > 1 ? (((xz * yy) - (yz * xy)) / size, ((yz * xx) - (xz * xy)) / size) : (0, 0);
        Double3 back = _at - middle;
        return (middle.Z + (ahead * Double3.Dot(back, forward)) + (aside * Double3.Dot(back, right)), ahead, aside);
    }

    // A foot that stands where its leg does not reach drags along the ground after it, until its next step: it would hang in the air or be in the ground.
    // One that just landed does so at once, and so does one whose leg holds it inside a rock it stands beside.
    private void Drag(double seconds)
    {
        double share = 1 - Math.Exp(-seconds / DragSeconds);
        for (int leg = 0; leg < _feet.Length; leg++)
        {
            ref Foot foot = ref _feet[leg];
            if (foot.Swings || foot.Lost || foot.Stomps || Misses(leg) <= DragRoom)
            {
                continue;
            }

            Double3 held = _poses[leg].Foot - _ankle;
            Double3 at = foot.At + ((held - foot.At) * (foot.Stood > 0 && !(Floor(held, foot.At.Z) - held.Z > FootRoom) ? share : 1));
            if (Floor(at, foot.At.Z) is not { } ground)
            {
                continue;
            }

            if (!Still && Math.Abs(ground - at.Z) > DragStep && Standing() > 1)
            {
                foot = foot with { Swings = true, At = held, From = held, To = held, Through = 0, Lift = 0, Kept = false };
                continue;
            }

            at = at with { Z = ground };
            foot = foot with { At = at, To = at };
            _poses[leg] = _legs[leg].Reach(Location, Turn, at + _ankle);
        }
    }

    // How much a place of its middle lacks of a room above the ground, less than nothing when it has more. The ground its size
    // can walk on tells how high that is where it rises between the feet.
    private double Lack(Double3 middle, double room) =>
        Top(middle, _spot?.Place.Z ?? _floor) is { } ground ? ground + room - middle.Z : double.NegativeInfinity;

    private void Pose()
    {
        for (int leg = 0; leg < _legs.Length; leg++)
        {
            _poses[leg] = _legs[leg].Reach(Location, Turn, _feet[leg].At + _ankle);
        }
    }

    // How it steps at a speed; slower than its slowest step it takes shorter ones of the same kind.
    private ArcStrideStep StepAt(double speed)
    {
        IReadOnlyList<ArcStrideStep> strides = _profile.Strides;
        int above = 0;
        while (above < strides.Count && strides[above].Speed < speed)
        {
            above++;
        }

        if (above == 0)
        {
            double calm = speed / strides[0].Speed;
            return strides[0] with { Bob = strides[0].Bob * calm, Sway = strides[0].Sway * calm };
        }

        if (above == strides.Count)
        {
            return strides[^1];
        }

        (ArcStrideStep a, ArcStrideStep b) = (strides[above - 1], strides[above]);
        double share = (speed - a.Speed) / (b.Speed - a.Speed);
        return new ArcStrideStep(speed, Mix(a.Seconds, b.Seconds), Mix(a.Standing, b.Standing), Mix(a.Lift, b.Lift), Mix(a.Bob, b.Bob), Mix(a.Sway, b.Sway));

        double Mix(double from, double to) => ArcHoverMath.Lerp(from, to, share);
    }

    private double Climb(double slope)
    {
        IReadOnlyList<ArcClimb> climbs = _profile.Climbs;
        for (int index = 0; index < climbs.Count; index++)
        {
            if (slope <= climbs[index].Slope)
            {
                return index == 0 ? climbs[0].Share
                    : ArcHoverMath.Lerp(climbs[index - 1].Share, climbs[index].Share, (slope - climbs[index - 1].Slope) / (climbs[index].Slope - climbs[index - 1].Slope));
            }
        }

        return climbs[^1].Share;
    }
}
