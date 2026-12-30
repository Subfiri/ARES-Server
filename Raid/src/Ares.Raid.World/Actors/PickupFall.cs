using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Loot;

namespace Ares.Raid.World.Actors;

/// <summary>
/// An item falling in the raid: a rigid body with the outline of the item's pickup mesh that falls, bounces, tumbles and
/// comes to rest on the raid's collision. It touches the world with small balls at its outline points and along the lines
/// from its centre of mass to them, so an edge between two points is felt too, and its centre of mass never passes a
/// surface. An item always ends somewhere: where nothing lies below it, and when it does not come to rest in time without
/// touching anything, it lies at the feet of the character that let go of it.
/// </summary>
public sealed class PickupFall
{
    // Length of a simulation step, in seconds.
    private const double StepSeconds = 1.0 / 60;

    // World gravity, in cm/s², and the engine's default surface: friction, bounciness and the impact speed below which
    // nothing bounces.
    private const double Gravity = 980;
    private const double Friction = 0.7;
    private const double Restitution = 0.3;
    private const double BounceSpeed = 200;

    // Radius of the balls at the outline points; the points move in by it, so the balls end at the outline.
    private const double BallRadius = 1;

    // How far past a step's motion a contact is looked for, and the depth a contact may keep.
    private const double ContactMargin = 0.1;
    private const double ContactSlop = 0.1;

    // How fast a point inside a surface is pushed out: the share of its depth per second, and at most this speed.
    private const double PushOutRate = 12;
    private const double PushOutSpeed = 60;

    private const int SolverPasses = 12;

    // Share of its spin and speed a body in contact loses per second, so a round item does not roll on.
    private const double ContactSpinDamping = 4;
    private const double ContactDamping = 0.5;

    // A body that touches something and of which no point gets further than this from where it was, for this long, rests.
    // After touching for a while the distance grows, so an item that creeps on stops too; one still moving after the
    // longest fall is stopped.
    private const double RestDistance = 1;
    private const double RestSeconds = 0.25;
    private const double CreepingSeconds = 3;
    private const double CreepingGrowth = 2;
    private const double LongestFallSeconds = 10;

    // How far from a resting item's outline what it lies on or against may be.
    private const double TouchDistance = 2;

    // How far below its start an item looks for ground.
    private const double GroundDepth = 50000;

    // Ground is looked for with a ball about as wide as a character; the ground a character stands on, down to this far
    // below its feet. On a raid actor the floor reaches this far around it.
    private const double FootingRadius = 30;
    private const double FootingDepth = 25;
    private const double RaidActorFloorRadius = 200;

    // The steepest ground an item laid down follows (the cosine of its angle).
    private const double SteepestRest = 0.6;

    // The outline of an item without a known one: a box about the size of an ammo pack, standing on its origin.
    private static readonly PickupBody s_unknown = new(string.Empty, 12.5, new Vector3D(0, 0, 4),
    [
        new Vector3D(-10, -6, 0), new Vector3D(10, -6, 0), new Vector3D(-10, 6, 0), new Vector3D(10, 6, 0),
        new Vector3D(-10, -6, 8), new Vector3D(10, -6, 8), new Vector3D(-10, 6, 8), new Vector3D(10, 6, 8),
    ]);

    private readonly CollisionWorld? _collision;
    private readonly ArcRigidBody _body;
    private readonly Double3 _inertia;
    private readonly Double3 _center;
    private readonly Double3[] _points;
    private readonly double _radius;
    private readonly double _reach;
    private readonly Vector3D _feet;
    private readonly double _floorRadius;
    private readonly double _yaw;
    private readonly List<Contact> _contacts = [];

    // When the fall began, in seconds since the item was let go, and its steps since then.
    private readonly double _startedAt;
    private int _steps;

    // Where the body was when it last moved on, the steps since then and whether it touched something in them; and the
    // steps it touched something in all.
    private Double3 _stoodAt;
    private Quaternion _stoodTurned;
    private int _stoodFor;
    private bool _stoodTouching;
    private int _touching;

    private PickupFall(CollisionWorld? collision, PickupBody outline, PickupRelease release, Vector3D start, Rotator rotation, double startedAt)
    {
        _collision = collision;
        _feet = release.Feet;
        _yaw = release.Yaw;
        _floorRadius = FloorRadius(collision, release, start);
        _startedAt = startedAt;
        _center = Double3.From(outline.CenterOfMass);
        Double3 lowest = new(double.MaxValue, double.MaxValue, double.MaxValue);
        Double3 highest = -lowest;
        foreach (Vector3D point in outline.Points)
        {
            lowest = Double3.Min(lowest, Double3.From(point));
            highest = Double3.Max(highest, Double3.From(point));
        }

        Double3 size = highest - lowest;
        _radius = Math.Clamp(Math.Min(size.X, Math.Min(size.Y, size.Z)) / 4, 0.1, BallRadius);
        _points = [.. outline.Points.Select(point => Inward(Double3.From(point) - _center, _radius))];
        _reach = _points.Max(point => point.Length());

        // A box of the outline's size, one kilogram: the mass cancels out against surfaces that never move.
        _inertia = new Double3(
            Math.Max(1, ((size.Y * size.Y) + (size.Z * size.Z)) / 12),
            Math.Max(1, ((size.X * size.X) + (size.Z * size.Z)) / 12),
            Math.Max(1, ((size.X * size.X) + (size.Y * size.Y)) / 12));
        Quaternion orientation = ArcHoverMath.FromRotator(rotation);
        _body = new ArcRigidBody(1, _inertia.ToVector3D(), 0, 0, 0, (Double3.From(start) + ArcHoverMath.Rotate(orientation, _center)).ToVector3D(), orientation);
        Location = start;
        Rotation = rotation;
    }

    /// <summary>Where the pickup actor is.</summary>
    public Vector3D Location { get; private set; }

    /// <summary>The pickup actor's rotation.</summary>
    public Rotator Rotation { get; private set; }

    /// <summary>Its velocity, in cm/s.</summary>
    public Vector3D Velocity => Resting ? default : _body.Velocity;

    /// <summary>Its angular velocity, in degrees per second.</summary>
    public Vector3D AngularVelocity => Resting ? default : (_body.AngularVelocityVector * (180 / Math.PI)).ToVector3D();

    /// <summary>Whether the item came to rest; this fall is then over.</summary>
    public bool Resting { get; private set; }

    /// <summary>
    /// Lets go of an item: it starts <see cref="Pickups.DropDistance"/> ahead of the character at the height of its capsule's
    /// centre, turned with it, or at the capsule's centre when something stands in the way of a ball around the item.
    /// </summary>
    /// <param name="collision">The raid's collision; without one the item lands at the height of the character's feet.</param>
    /// <param name="outline">The item's outline, or null when none is known.</param>
    /// <param name="release">Who lets go of it where.</param>
    /// <returns>The fall.</returns>
    public static PickupFall Start(CollisionWorld? collision, PickupBody? outline, PickupRelease release)
    {
        PickupBody known = outline is { Points.Length: > 0 } ? outline : s_unknown;
        Vector3D center = release.Center;
        Vector3D ahead = release.Ahead;
        bool blocked = release.Blocked || collision?.SweepSphere(center, ahead, known.BoundsRadius, CollisionChannel.WorldDynamic, CollisionComplexity.Simple) is not null;
        return new PickupFall(collision, known, release, Whole(blocked ? center : ahead), new Rotator(0, release.Yaw, 0), 0);
    }

    /// <summary>Lets an item fall that appears somewhere by itself, turned as it is.</summary>
    /// <param name="collision">The raid's collision; without one the item lands where it appears.</param>
    /// <param name="outline">The item's outline, or null when none is known.</param>
    /// <param name="location">Where the pickup actor is.</param>
    /// <param name="rotation">Its rotation.</param>
    /// <returns>The fall.</returns>
    public static PickupFall At(CollisionWorld? collision, PickupBody? outline, Vector3D location, Rotator rotation) =>
        new(collision, outline is { Points.Length: > 0 } ? outline : s_unknown, new PickupRelease(location, 0, rotation.Yaw), Whole(location), rotation, 0);

    /// <summary>Lets a resting item fall from where it lies, when it lay on or against placed bodies that are gone.</summary>
    /// <param name="collision">The raid's collision.</param>
    /// <param name="outline">The item's outline, or null when none is known.</param>
    /// <param name="location">Where the pickup actor is.</param>
    /// <param name="rotation">Its rotation.</param>
    /// <param name="gone">The bodies, by index in the map's placements.</param>
    /// <param name="seconds">Seconds since the item was let go, or since any time <see cref="Advance"/> counts from.</param>
    /// <returns>The fall, or null when the item touched none of them.</returns>
    public static PickupFall? From(CollisionWorld collision, PickupBody? outline, Vector3D location, Rotator rotation, IReadOnlyList<int> gone, double seconds)
    {
        ArgumentNullException.ThrowIfNull(collision);
        PickupBody known = outline is { Points.Length: > 0 } ? outline : s_unknown;

        // No point of the outline is farther from another than its bounding sphere is wide.
        Vector3D center = (Double3.From(location) + ArcHoverMath.Rotate(ArcHoverMath.FromRotator(rotation), Double3.From(known.CenterOfMass))).ToVector3D();
        if (!collision.Touches(gone, center, center, (2 * known.BoundsRadius) + TouchDistance))
        {
            return null;
        }

        PickupFall fall = new(collision, known, new PickupRelease(location, 0, rotation.Yaw), location, rotation, seconds);
        return fall.Touches(gone) ? fall : null;
    }

    /// <summary>
    /// Throws an object out of a character's hands: it starts where they hold it, or at the centre of their capsule when
    /// something stands in between, so it never starts behind a wall.
    /// </summary>
    /// <param name="collision">The raid's collision; without one the object lands at the height of the character's feet.</param>
    /// <param name="outline">The object's outline, or null when none is known.</param>
    /// <param name="release">Who throws it, and the yaw it leaves with.</param>
    /// <param name="hands">Where they hold it.</param>
    /// <param name="velocity">The velocity it leaves with, in cm/s.</param>
    /// <returns>The fall.</returns>
    public static PickupFall Throw(CollisionWorld? collision, PickupBody? outline, PickupRelease release, Vector3D hands, Vector3D velocity)
    {
        PickupBody known = outline is { Points.Length: > 0 } ? outline : s_unknown;
        Vector3D center = release.Center;
        bool blocked = release.Blocked || collision?.SweepSphere(center, hands, known.BoundsRadius, CollisionChannel.WorldDynamic, CollisionComplexity.Simple) is not null;
        Vector3D start = Whole(blocked ? center : hands);
        return new PickupFall(collision, known, release, start, new Rotator(0, release.Yaw, 0), 0) { _body = { Velocity = velocity } };
    }

    /// <summary>Lays an item on the ground: its lowest side on the surface, tilted with it unless the surface is steep.</summary>
    /// <param name="ground">The ground.</param>
    /// <param name="yaw">The item's yaw, in degrees.</param>
    /// <param name="outline">The item's outline; without one its origin lies on the ground.</param>
    /// <returns>Where the pickup actor stands and its rotation.</returns>
    public static (Vector3D Location, Rotator Rotation) Lay(CollisionHit ground, double yaw, PickupBody? outline)
    {
        if (outline is not { Points.Length: > 0 })
        {
            return (ground.Point, new Rotator(0, yaw, 0));
        }

        Double3 normal = Double3.From(ground.Normal);
        Double3 up = normal.Z >= SteepestRest ? normal.Normalized() : ArcHoverMath.Up;
        Quaternion orientation = ArcHoverMath.Multiply(ArcHoverMath.FindBetween(ArcHoverMath.Up, up), ArcHoverMath.FromRotator(new Rotator(0, yaw, 0)));
        Double3 location = Double3.From(ground.Point) - (up * outline.Points.Min(point => point.Z));
        return (location.ToVector3D(), ArcHoverMath.ToRotator(orientation));
    }

    /// <summary>Simulates the fall up to a time after its start, at most a number of steps at once.</summary>
    /// <param name="seconds">Seconds since the item was let go.</param>
    /// <param name="mostSteps">Most steps to take; time beyond them is caught up by later calls.</param>
    public void Advance(double seconds, int mostSteps)
    {
        int due = (int)Math.Min((seconds - _startedAt) / StepSeconds, _steps + mostSteps);
        while (!Resting && _steps < due)
        {
            Step();
            _steps++;
        }

        if (!Resting)
        {
            Place();
        }
    }

    // How far around the character's feet the item finds a floor the collision does not have: everywhere when nothing lies
    // below the item, near the feet when the character stands on a raid actor, else nowhere.
    private static double FloorRadius(CollisionWorld? collision, PickupRelease release, Vector3D start)
    {
        if (collision?.SweepSphere(start, start with { Z = start.Z - GroundDepth }, FootingRadius, CollisionChannel.WorldDynamic, CollisionComplexity.Simple) is null)
        {
            return double.PositiveInfinity;
        }

        Vector3D below = release.Feet with { Z = release.Feet.Z + FootingRadius - FootingDepth };
        return release.OnRaidActor && collision.SweepSphere(release.Center, below, FootingRadius, CollisionChannel.WorldDynamic, CollisionComplexity.Simple) is null
            ? RaidActorFloorRadius
            : 0;
    }

    private static Double3 Inward(Double3 offset, double radius) => new(Toward(offset.X, radius), Toward(offset.Y, radius), Toward(offset.Z, radius));

    private static double Toward(double value, double radius) => Math.CopySign(Math.Max(0, Math.Abs(value) - radius), value);

    private static Vector3D Whole(Vector3D value) => new(Math.Round(value.X), Math.Round(value.Y), Math.Round(value.Z));

    private void Step()
    {
        _body.Velocity = (_body.VelocityVector - new Double3(0, 0, Gravity * StepSeconds)).ToVector3D();
        FindContacts();
        Solve();
        if (_contacts.Count > 0)
        {
            _body.Velocity = (_body.VelocityVector * (1 - (ContactDamping * StepSeconds))).ToVector3D();
            _body.AngularVelocity = (_body.AngularVelocityVector * (1 - (ContactSpinDamping * StepSeconds))).ToVector3D();
        }

        StopAtSurfaces();
        _body.Step(StepSeconds);
        if (Stands())
        {
            Rest();
        }
        else if (_steps * StepSeconds >= LongestFallSeconds)
        {
            if (_contacts.Count == 0)
            {
                _body.Orientation = ArcHoverMath.FromRotator(new Rotator(0, _yaw, 0));
                _body.Position = _feet with { Z = _feet.Z + _radius - _points.Min(point => point.Z) };
            }

            Rest();
        }
    }

    // Whether the body stood still long enough, trembling on its contacts aside.
    private bool Stands()
    {
        _touching += _contacts.Count > 0 ? 1 : 0;
        Quaternion turned = _body.Orientation;
        double alike = Math.Abs((turned.X * _stoodTurned.X) + (turned.Y * _stoodTurned.Y) + (turned.Z * _stoodTurned.Z) + (turned.W * _stoodTurned.W));
        double moved = (_body.PositionVector - _stoodAt).Length() + (2 * Math.Acos(Math.Min(1, alike)) * _reach);
        if (moved > RestDistance + (Math.Max(0, (_touching * StepSeconds) - CreepingSeconds) * CreepingGrowth))
        {
            (_stoodAt, _stoodTurned, _stoodFor, _stoodTouching) = (_body.PositionVector, turned, 0, false);
            return false;
        }

        _stoodFor++;
        _stoodTouching |= _contacts.Count > 0;
        return _stoodTouching && _stoodFor * StepSeconds >= RestSeconds;
    }

    // The surfaces the body touches, or reaches within the step.
    private void FindContacts()
    {
        _contacts.Clear();
        Double3 position = _body.PositionVector;
        Double3 velocity = _body.VelocityVector;
        Double3 motion = velocity * StepSeconds;
        double floor = FloorBelow(position);
        bool near = Sweep(position, position + motion, _reach + _radius + ContactMargin) is not null;
        if (!near && position.Z + motion.Z - _reach - _radius - ContactMargin > floor)
        {
            return;
        }

        foreach (Double3 point in _points)
        {
            Double3 arm = ArcHoverMath.Rotate(_body.Orientation, point);
            Double3 end = position + arm;
            Double3 speed = velocity + Double3.Cross(_body.AngularVelocityVector, arm);
            double height = end.Z - _radius - floor;
            if (height < (-speed.Z * StepSeconds) + ContactMargin)
            {
                Add(arm, ArcHoverMath.Up, height);
            }

            if (!near)
            {
                continue;
            }

            // From the centre of mass to where the point gets in the step: what is in between is touched or reached.
            double length = speed.Length();
            Double3 reach = arm + (length > 0 ? speed * (StepSeconds + (ContactMargin / length)) : ArcHoverMath.Up * -ContactMargin);
            if (Sweep(position, position + reach, _radius) is not { } hit)
            {
                continue;
            }

            Double3 normal = Double3.From(hit.Normal);
            if (hit.StartPenetrating)
            {
                Add(default, normal, -hit.PenetrationDepth);
                continue;
            }

            // The point's distance from the surface; behind it, the body touches where the line to the point passes it.
            Double3 touching = reach.Normalized() * hit.Distance;
            double separation = Double3.Dot(arm - touching, normal);
            Add(separation < -_radius ? touching : arm, normal, separation);
        }
    }

    private void Add(Double3 arm, Double3 normal, double separation)
    {
        double approach = Double3.Dot(PointVelocity(arm), normal);
        double target = separation > 0
            ? -separation / StepSeconds
            : Math.Min(PushOutSpeed, Math.Max(0, -separation - ContactSlop) * PushOutRate);
        if (approach < -BounceSpeed)
        {
            target = Math.Max(target, -approach * Restitution);
        }

        _contacts.Add(new Contact(arm, normal, target));
    }

    // Changes the velocities until no contact closes faster than it may, with friction along the surfaces.
    private void Solve()
    {
        for (int pass = 0; pass < SolverPasses; pass++)
        {
            for (int index = 0; index < _contacts.Count; index++)
            {
                Contact contact = _contacts[index];
                double wanted = (contact.Target - Double3.Dot(PointVelocity(contact.Arm), contact.Normal)) / Response(contact.Arm, contact.Normal);
                double push = Math.Max(0, contact.Push + wanted);
                Apply(contact.Arm, contact.Normal * (push - contact.Push));

                Double3 velocity = PointVelocity(contact.Arm);
                Double3 slide = velocity - (contact.Normal * Double3.Dot(velocity, contact.Normal));
                double speed = slide.Length();
                Double3 drag = contact.Drag;
                if (speed > 1e-6)
                {
                    Double3 direction = slide * (1 / speed);
                    drag -= direction * (speed / Response(contact.Arm, direction));
                    double most = Friction * push;
                    double strength = drag.Length();
                    drag = strength > most ? drag * (most / strength) : drag;
                    Apply(contact.Arm, drag - contact.Drag);
                }

                _contacts[index] = contact with { Push = push, Drag = drag };
            }
        }
    }

    // Whatever the contacts left: the centre of mass stops before a surface instead of passing it.
    private void StopAtSurfaces()
    {
        Double3 position = _body.PositionVector;
        Double3 velocity = _body.VelocityVector;
        double length = velocity.Length() * StepSeconds;
        if (length > 0 && Sweep(position, position + (velocity * StepSeconds), _radius) is { StartPenetrating: false } hit)
        {
            _body.Velocity = (velocity * (Math.Max(0, hit.Distance - ContactMargin) / length)).ToVector3D();
        }
    }

    // Comes to rest: raised until no outline point is inside the ground, at whole centimetres as clients get it.
    private void Rest()
    {
        double lift = 0;
        Double3 position = _body.PositionVector;
        double floor = FloorBelow(position);
        foreach (Double3 point in _points)
        {
            Double3 arm = ArcHoverMath.Rotate(_body.Orientation, point);
            lift = Math.Max(lift, floor + _radius - position.Z - arm.Z);
            if (Sweep(position, position + arm, _radius) is not { StartPenetrating: false } hit || hit.Normal.Z < SteepestRest)
            {
                continue;
            }

            double depth = -Double3.Dot(arm.Normalized(), Double3.From(hit.Normal)) * (arm.Length() - hit.Distance);
            lift = Math.Max(lift, depth / hit.Normal.Z);
        }

        _body.Position = (position + new Double3(0, 0, lift)).ToVector3D();
        Place();
        Location = Whole(Location);
        Resting = true;
    }

    // Whether the body touches one of some placed bodies where it is, at an outline point or on the way to one.
    private bool Touches(IReadOnlyList<int> placements)
    {
        Double3 position = _body.PositionVector;
        return _points.Any(point => _collision!.Touches(placements, _body.Position, (position + ArcHoverMath.Rotate(_body.Orientation, point)).ToVector3D(), _radius + TouchDistance));
    }

    private void Place()
    {
        Location = (_body.PositionVector - ArcHoverMath.Rotate(_body.Orientation, _center)).ToVector3D();
        Rotation = _body.Rotation;
    }

    // Height of the floor the collision does not have under a place, or negative infinity.
    private double FloorBelow(Double3 position)
    {
        (double x, double y) = (position.X - _feet.X, position.Y - _feet.Y);
        return position.Z >= _feet.Z && Math.Sqrt((x * x) + (y * y)) <= _floorRadius ? _feet.Z : double.NegativeInfinity;
    }

    private CollisionHit? Sweep(Double3 from, Double3 to, double radius) =>
        _collision?.SweepSphere(from.ToVector3D(), to.ToVector3D(), radius, CollisionChannel.WorldDynamic, CollisionComplexity.Simple);

    private Double3 PointVelocity(Double3 arm) => _body.VelocityVector + Double3.Cross(_body.AngularVelocityVector, arm);

    private void Apply(Double3 arm, Double3 impulse) => _body.AddImpulseAtLocation(impulse.ToVector3D(), (_body.PositionVector + arm).ToVector3D());

    // How much a unit impulse along a direction at a point changes the point's speed along it.
    private double Response(Double3 arm, Double3 direction)
    {
        Double3 turn = ArcHoverMath.RotateInverse(_body.Orientation, Double3.Cross(arm, direction));
        return 1 + (turn.X * turn.X / _inertia.X) + (turn.Y * turn.Y / _inertia.Y) + (turn.Z * turn.Z / _inertia.Z);
    }

    // A touched surface: where it touches from the centre of mass, its normal, the least speed along the normal the point
    // may have, and the impulses applied so far along the normal and the surface.
    private readonly record struct Contact(Double3 Arm, Double3 Normal, double Target, double Push = 0, Double3 Drag = default);
}
