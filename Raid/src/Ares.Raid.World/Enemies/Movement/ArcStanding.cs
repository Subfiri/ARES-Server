using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// One ARC that stands where it spawned, on a floor, a wall or a ceiling, and turns its gun: idle to its post's guard points
/// by turns, alert to where it last noticed something, in combat to its target. It sees along its gun. Dead, its body
/// drops from where it stood, unless its class says that it stays (<see cref="ArcClass.WreckBody"/>).
/// </summary>
internal sealed class ArcStanding : ArcGround
{
    // Longest time one advance turns the gun for, in seconds: a longer pause is not made up for.
    private const double MaxStepSeconds = 0.5;

    // Height above a target's feet the gun is turned to, in centimetres.
    private const double TargetHeight = 100;

    // How far from the post its feet are looked for along its down, and how far apart they stand, in centimetres.
    private const double MountReach = 500;
    private const double MountRadius = 50;
    private const int Feet = 3;

    // The guard points of a post without any: this far up and ahead of it, and this far to either side, in centimetres.
    private const double GuardAhead = 300;
    private const double GuardAside = 500;

    private readonly ArcStandingProfile _profile;
    private readonly ArcPieceBody? _wreckBody;
    private readonly CollisionWorld? _collision;
    private readonly ArcPose _stand;
    private readonly Quaternion _turn;
    private readonly IReadOnlyList<Vector3D> _guards;
    private readonly bool _loops;
    private Double3 _gaze;
    private int _guard;
    private bool _back;
    private double? _reachedAt;
    private double? _last;
    private ArcFallingPiece? _fall;

    /// <summary>An ARC standing at a place.</summary>
    /// <param name="profile">How it turns its gun.</param>
    /// <param name="wreckBody">How its body falls once it is dead, or null when it stays.</param>
    /// <param name="location">Where it stands, on the surface.</param>
    /// <param name="rotation">How it is turned there.</param>
    /// <param name="post">The post it stands at, for its guard points, or null for its own.</param>
    /// <param name="collision">The map's collision, or null.</param>
    public ArcStanding(ArcStandingProfile profile, ArcPieceBody? wreckBody, Vector3D location, Rotator rotation, ArcPost? post, CollisionWorld? collision)
    {
        (_profile, _wreckBody, _collision) = (profile, wreckBody, collision);
        _stand = new ArcPose(location, default, rotation.Yaw * Math.PI / 180, rotation.Pitch * Math.PI / 180, false, rotation.Roll * Math.PI / 180);
        _turn = ArcHoverMath.FromRotator(rotation);
        _gaze = Axis(1, 0, 0);
        Eye = (Double3.From(location) + (Axis(0, 0, 1) * profile.GunHeight)).ToVector3D();
        (_guards, _loops) = post is { GuardPoints.Count: > 0 } ? (post.GuardPoints, post.Loops) : (OwnGuards(location), false);
    }

    // Where its gun turns, which it sees from.
    /// <summary>Where it sees and aims from, in world centimetres.</summary>
    public Vector3D Eye { get; }

    /// <summary>The guard point it looks at while idle.</summary>
    public Vector3D GuardPoint => _guards[_guard];

    /// <summary>Where a weapon that picks its own places has the gun turn, whatever the ARC perceives; null for one that follows its target.</summary>
    public Vector3D? Shells { get; set; }

    /// <inheritdoc/>
    public override ArcPose Pose => _fall is { } fall ? _stand with { Location = fall.Location } : _stand;

    /// <summary>Its pose turned with the gun: ahead along the gaze, its up as near the body's as that allows, around <see cref="Eye"/>.</summary>
    public override ArcPose GunPose
    {
        get
        {
            Quaternion gun = ArcHoverMath.FromZx(ArcHoverMath.SafeNormal(Double3.Cross(_gaze, Aside())), _gaze);
            Rotator turn = ArcHoverMath.ToRotator(gun);
            return _stand with
            {
                Location = (Double3.From(Eye) - ArcHoverMath.Rotate(gun, new Double3(0, 0, _profile.GunHeight))).ToVector3D(),
                Yaw = turn.Yaw * Math.PI / 180,
                Pitch = turn.Pitch * Math.PI / 180,
                Roll = turn.Roll * Math.PI / 180,
            };
        }
    }

    /// <inheritdoc/>
    public override IArcPushable? Body => null;

    /// <inheritdoc/>
    public override bool AtRest => Dead && (_wreckBody is null || _fall is { AtRest: true });

    /// <inheritdoc/>
    public override (Vector3D Eye, Vector3D Gaze)? Sight => (Eye, (Double3.From(Eye) + _gaze).ToVector3D());

    /// <summary>The place an ARC stands at a post: where the surface behind the post is, with its up away from it.</summary>
    /// <param name="post">The post.</param>
    /// <param name="rise">How far off the post the surface is looked for from, in centimetres, for a post that may be below it.</param>
    /// <param name="collision">The map's collision, or null to stand at the post itself.</param>
    /// <returns>The place, in world centimetres, and the rotation.</returns>
    public static (Vector3D Location, Rotator Rotation) Mount(ArcPost post, double rise, CollisionWorld? collision)
    {
        if (collision is null)
        {
            return (post.Location, post.Rotation);
        }

        Quaternion turn = ArcHoverMath.FromRotator(post.Rotation);
        Double3 up = ArcHoverMath.Rotate(turn, ArcHoverMath.Up);
        System.Numerics.Vector3 down = new((float)-up.X, (float)-up.Y, (float)-up.Z);
        Double3[] feet = new Double3[Feet];
        for (int foot = 0; foot < Feet; foot++)
        {
            Double3 from = Double3.From(post.Location) + (up * rise) + ArcHoverMath.Rotate(turn, ArcHoverMath.RotateAngleAxis(new Double3(MountRadius, 0, 0), 360.0 / Feet * foot, ArcHoverMath.Up));
            CollisionHit? found = collision.Raycast(from.ToVector3D(), down, MountReach, GameCollisionChannels.Minion, CollisionComplexity.Simple);
            if (found is not { } hit)
            {
                // Nothing behind part of it: it stands at the post as it is.
                return (post.Location, post.Rotation);
            }

            feet[foot] = Double3.From(hit.Point);
        }

        Double3 normal = ArcHoverMath.SafeNormal(Double3.Cross(feet[1] - feet[0], feet[2] - feet[0]));
        if (Double3.Dot(normal, up) < 0)
        {
            normal *= -1;
        }

        Rotator rotation = ArcHoverMath.ToRotator(ArcHoverMath.FromZx(normal, ArcHoverMath.Rotate(turn, new Double3(1, 0, 0))));
        return (((feet[0] + feet[1] + feet[2]) * (1.0 / Feet)).ToVector3D(), rotation);
    }

    /// <inheritdoc/>
    public override void Advance(double now, ArcPerception perception, bool holdsStill)
    {
        double elapsed = _last is { } last ? Math.Clamp(now - last, 0, MaxStepSeconds) : 0;
        _last = now;
        if (Dead)
        {
            _ = _fall?.Advance(now);
            return;
        }

        if (Shells is not null)
        {
            Turn(Shells, 0, _profile.CombatTurnRate * elapsed);
            return;
        }

        perception = perception.AimedAbove(TargetHeight);
        switch (perception.Alertness)
        {
            case ArcAiState.Combat:
                Turn(perception.TargetLocation ?? perception.LastKnownLocation, TargetHeight, _profile.CombatTurnRate * elapsed);
                break;
            case ArcAiState.Idle:
                Guard(now, _profile.IdleTurnRate * elapsed);
                break;
            default:
                Turn(perception.TargetLocation ?? perception.LastKnownLocation ?? (perception.Investigate ? perception.Stimulus : null), TargetHeight, _profile.AlertTurnRate * elapsed);
                break;
        }
    }

    /// <summary>It stays where it stands, so it may sleep at any time.</summary>
    public override bool Settled => true;

    /// <inheritdoc/>
    public override void Wake(double now) => _last = now;

    /// <inheritdoc/>
    public override bool DropFrom(IReadOnlyList<int> gone, double now) => _fall?.DropFrom(gone, now) == true;

    /// <inheritdoc/>
    public override void Die(double now)
    {
        base.Die(now);
        if (_wreckBody is not null)
        {
            _fall ??= new ArcFallingPiece(_wreckBody, _stand, default, default, _collision, now);
        }
    }

    /// <summary>Nothing moves it.</summary>
    /// <param name="direction">The way the bullet flew.</param>
    /// <param name="magnitude">The bullet's force class.</param>
    /// <returns>False.</returns>
    public override bool Hit(Vector3D direction, ForceMagnitude magnitude) => false;

    /// <inheritdoc/>
    public override PendulumQuaternion Rotation(PendulumQuaternionField field)
    {
        Quaternion turn = _fall?.Turned ?? _turn;
        return PendulumRotations.FromComponents(turn.X, turn.Y, turn.Z, turn.W, field);
    }

    /// <inheritdoc/>
    public override bool PointsAt(Vector3D point, double within) => Angle(_gaze, Toward(point)) <= within;

    /// <inheritdoc/>
    public override Vector3D AimPoint(Vector3D muzzle, Vector3D point, double within)
    {
        double distance = (Double3.From(point) - Double3.From(Eye)).Length();
        return PointsAt(point, within) ? point : (Double3.From(Eye) + (_gaze * distance)).ToVector3D();
    }

    // Turns toward the guard point; once it has looked at it long enough, goes on to the next.
    private void Guard(double now, double most)
    {
        Turn(GuardPoint, 0, most);
        if (_reachedAt is { } reached)
        {
            if (now <= reached + _profile.GuardSeconds)
            {
                return;
            }

            (_guard, _back) = Next();
            _reachedAt = null;
        }
        else if (PointsAt(GuardPoint, _profile.GuardAngle))
        {
            _reachedAt = now;
        }
    }

    // The next guard point: round and round, or there and back again.
    private (int Guard, bool Back) Next()
    {
        int last = _guards.Count - 1;
        if (last == 0)
        {
            return (0, false);
        }

        if (_loops)
        {
            return ((_guard + 1) % _guards.Count, false);
        }

        bool back = _guard == last || (_guard > 0 && _back);
        return (_guard + (back ? -1 : 1), back);
    }

    // Turns the gun toward a point above a place, by at most some degrees; without a place it stays as it is.
    private void Turn(Vector3D? place, double height, double most)
    {
        if (place is not { } at)
        {
            return;
        }

        Double3 wanted = Toward(at with { Z = at.Z + height });
        double angle = Angle(_gaze, wanted);
        if (angle <= most)
        {
            _gaze = wanted;
            return;
        }

        // Straight behind it, it turns around the way its body stands.
        Double3 axis = Double3.Cross(_gaze, wanted);
        axis = axis.LengthSquared() > 1e-9 ? ArcHoverMath.SafeNormal(axis) : ArcHoverMath.SafeNormal(Double3.Cross(_gaze, Aside()));
        _gaze = ArcHoverMath.SafeNormal(ArcHoverMath.RotateAngleAxis(_gaze, most, axis));
    }

    // Toward a point from its gun; along the gun when the point is on it.
    private Double3 Toward(Vector3D point)
    {
        Double3 way = Double3.From(point) - Double3.From(Eye);
        return way.LengthSquared() > 1 ? ArcHoverMath.SafeNormal(way) : _gaze;
    }

    // A direction square to the gaze, to the gun's right as its body stands.
    private Double3 Aside()
    {
        Double3 aside = Double3.Cross(Axis(0, 0, 1), _gaze);
        return aside.LengthSquared() > 1e-9 ? ArcHoverMath.SafeNormal(aside) : Axis(0, 1, 0);
    }

    private Double3 Axis(double x, double y, double z) => ArcHoverMath.Rotate(_turn, new Double3(x, y, z));

    private Vector3D[] OwnGuards(Vector3D location)
    {
        Double3 ahead = Double3.From(location) + ((Axis(0, 0, 1) + Axis(1, 0, 0)) * GuardAhead);
        Double3 aside = Axis(0, 1, 0) * GuardAside;
        return [(ahead - aside).ToVector3D(), (ahead + aside).ToVector3D()];
    }

    private static double Angle(Double3 from, Double3 to) => Math.Acos(Math.Clamp(Double3.Dot(from, to), -1, 1)) * 180 / Math.PI;
}
