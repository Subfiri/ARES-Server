using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The way of a missile that finds its target by itself (<see cref="ArcHoming"/>). It climbs the way it left until it falls,
/// locks on to its target and homes in on it, faster than it climbed. It explodes at the first thing or player in its way. One
/// that passed its target, or flew too long, goes on without one.
/// </summary>
internal sealed class ArcHomingFlight : IArcMissileFlight
{
    private const double StepSeconds = MissileSteering.StepSeconds;

    private readonly ArcHoming _homing;
    private readonly ArcTargetBody _body;
    private readonly CollisionWorld? _collision;
    private readonly ulong _target;
    private readonly MissileSteering _steering;

    // Where its target was when it was last perceivable, and where it was last seen when the missile was fired.
    private Double3 _known;
    private readonly Double3 _lastSeen;
    private Double3 _at;
    private int _steps;

    // Time since its highest point, since it last looked for a free way, and since it locked on.
    private double _falling;
    private double _looksIn;
    private double _locked;

    // Where it homes in on once it no longer follows its target; null while it does.
    private Double3? _place;
    private bool _shot;

    /// <summary>Launches a missile.</summary>
    /// <param name="homing">How it finds its target.</param>
    /// <param name="speed">How fast it leaves, and the fastest it flies before it locks on, in centimetres per second.</param>
    /// <param name="gravityScale">Gravity scale (1 = world gravity).</param>
    /// <param name="body">The size of a player's capsule.</param>
    /// <param name="start">Where from, in world centimetres.</param>
    /// <param name="direction">Which way (unit).</param>
    /// <param name="target">The target component.</param>
    /// <param name="lastSeen">Where its ARC knows the middle of the target to be.</param>
    /// <param name="collision">The map's collision; null for nothing in the way.</param>
    public ArcHomingFlight(ArcHoming homing, double speed, double gravityScale, ArcTargetBody body, Vector3D start, Vector3D direction, ulong target, Vector3D lastSeen, CollisionWorld? collision)
    {
        (_homing, _body, _target, _collision) = (homing, body, target, collision);
        _at = Double3.From(start);
        _known = _lastSeen = Double3.From(lastSeen);
        _steering = new MissileSteering(ArcHoverTuning.GravityZ * gravityScale, homing.ReachedDistance)
        {
            Push = homing.Acceleration,
            Correction = homing.Acceleration * ArcHomingDefaults.CorrectionShare,
            MaxSpeed = speed,
        };
        _steering.Launch(Double3.From(direction) * speed);
    }

    /// <inheritdoc />
    public Vector3D Location => _at.ToVector3D();

    /// <inheritdoc />
    public Vector3D Velocity => _steering.Velocity.ToVector3D();

    /// <summary>The fastest it flies now, in centimetres per second.</summary>
    public double MaxSpeed => _steering.MaxSpeed;

    /// <summary>Whether it locked on to its target.</summary>
    public bool Locked { get; private set; }

    /// <summary>Someone shot it: it explodes where it is.</summary>
    public void Shoot() => _shot = true;

    /// <inheritdoc />
    public MissileEnd? Advance(double seconds, IReadOnlyList<ArcSensedPlayer> players)
    {
        if (_shot)
        {
            return new MissileEnd(_steps * StepSeconds, Location, ArcHoverMath.Up.ToVector3D(), MissileEnding.Exploded);
        }

        foreach (ArcSensedPlayer found in players.Where(player => player.Target == _target && player.Perceivable))
        {
            _known = Double3.From(found.Location with { Z = found.Location.Z + _body.MiddleHeight });
        }

        int due = (int)((Math.Min(seconds, ArcWeaponDefaults.MissileLifetime) / StepSeconds) + 1e-6);
        for (; _steps < due; _steps++)
        {
            Steer();
            Double3 next = _at + (_steering.Velocity * StepSeconds);
            if (Met(next, players) is { } met)
            {
                double length = (next - _at).Length();
                double share = length > 0 ? ArcRoutes.Distance(Location, met.Point) / length : 0;
                _at = Double3.From(met.Point);
                return new MissileEnd((_steps + Math.Min(share, 1)) * StepSeconds, met.Point, met.Normal, MissileEnding.Exploded);
            }

            _at = next;
        }

        return seconds >= ArcWeaponDefaults.MissileLifetime ? new MissileEnd(ArcWeaponDefaults.MissileLifetime, Location, default, MissileEnding.Gone) : null;
    }

    // One step of its movement: whether it locks on or lets go of its target, then its velocity.
    private void Steer()
    {
        if (Locked)
        {
            Follow();
        }
        else if (_steering.Velocity.Z <= 0)
        {
            _falling += StepSeconds;
            _looksIn -= StepSeconds;
            LockOn();
        }

        _steering.Step(_at, _place ?? _known);
    }

    // What pushes it, and how much of what does not lead to its target it takes back with that.
    private void Drive(double push) => (_steering.Push, _steering.Correction) = (push, push * ArcHomingDefaults.CorrectionShare);

    // Past its highest point it locks on when it is low, to where its target was last seen, or once it has a free way.
    private void LockOn()
    {
        if (_falling < _homing.LockSeconds)
        {
            return;
        }

        if (_collision is not null)
        {
            if (_collision.GroundHeight(_at.X, _at.Y, _at.Z, _homing.LockHeight, CollisionChannelMask.Of(GameCollisionChannels.Minion)) is not null
                || (_falling > ArcHomingDefaults.LookSeconds && _at.Z - _known.Z < _homing.LockHeightOverTarget))
            {
                _place = _lastSeen;
            }
            else if (_looksIn > 0)
            {
                return;
            }
            else
            {
                _looksIn = ArcHomingDefaults.LookSeconds;
                Double3 way = _known - _at;
                Double3 from = _known - (way.Normalized() * Math.Min(way.Length(), ArcHomingDefaults.LookDistance));
                if (_collision.SweepSphereOut(from.ToVector3D(), _known.ToVector3D(), ArcHomingDefaults.LookRadius, ArcWeaponDefaults.BulletTraceChannel, CollisionComplexity.Simple) is not null)
                {
                    return;
                }
            }
        }

        (Locked, _steering.HasTarget, _steering.MaxSpeed) = (true, true, _homing.LockSpeed);
        Drive(_homing.LockAcceleration);
    }

    // Shortly before it arrives it no longer follows its target; after a while it no longer turns back and its push fades.
    private void Follow()
    {
        _locked += StepSeconds;
        if (_place is null && _locked > ArcHomingDefaults.FollowSeconds)
        {
            Double3 way = _known - _at;
            if (way.Length() / Math.Max(Math.Abs(Double3.Dot(way.Normalized(), _steering.Velocity)), 1) < _homing.FinalSeconds)
            {
                _place = _known;
            }
        }

        _steering.TurnsBack &= _locked <= ArcHomingDefaults.TurnBackSeconds;
        if (_locked <= ArcHomingDefaults.FadeAfterSeconds)
        {
            return;
        }

        double faded = Math.Min((_locked - ArcHomingDefaults.FadeAfterSeconds) / ArcHomingDefaults.FadeSeconds, 1);
        Drive(_homing.LockAcceleration * (1 - faded));
        _steering.HasTarget &= faded < 1;
    }

    // The first thing or player on its way to a place.
    private (Vector3D Point, Vector3D Normal)? Met(Double3 next, IReadOnlyList<ArcSensedPlayer> players)
    {
        Double3 way = next - _at;
        double nearest = way.Length();
        (Vector3D Point, Vector3D Normal)? met = null;
        if (nearest > 0 && _collision?.Raycast(Location, way.ToVector3(), nearest, ArcWeaponDefaults.BulletTraceChannel, CollisionComplexity.Complex) is { } hit)
        {
            nearest = hit.Distance;
            met = (hit.Point, new Vector3D(hit.Normal.X, hit.Normal.Y, hit.Normal.Z));
        }

        foreach (ArcSensedPlayer player in players.Where(static player => player.Perceivable))
        {
            if (ArcGunnery.CapsuleEntry(Location, next.ToVector3D(), player.Location with { Z = player.Location.Z + _body.MiddleHeight }, _body.Radius, _body.HalfHeight) is not { } entry)
            {
                continue;
            }

            double distance = ArcRoutes.Distance(Location, entry.Point);
            if (distance > nearest)
            {
                continue;
            }

            nearest = distance;
            met = (entry.Point, entry.Normal);
        }

        return met;
    }
}
