using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>What the lightning of a trail does to a player or an ARC at a place.</summary>
/// <param name="Place">The place.</param>
/// <param name="Share">How much of the trail's damage that is, to compare two of them.</param>
/// <param name="Explosion">The damage.</param>
/// <param name="Player">The player it touches, or null.</param>
/// <param name="Body">The ARC it touches, or null.</param>
internal sealed record ArcTrailHit(Vector3D Place, double Share, ArcExplosion Explosion, ArcBlastPlayerHit? Player, ArcBlastArcHit? Body);

/// <summary>
/// One of the seekers a pod bursts into. It flies fast, turns toward its target and away from what is in its way, and leaves
/// a trail of points behind. After a while lightning runs along the trail, from its start to where the seeker is by then.
/// </summary>
public sealed class ArcSeekerItem : WorldArcHazard
{
    private const double StepSeconds = BouncingBall.StepSeconds;
    private const double Gravity = 980;

    // How far off a surface it stays, in centimetres.
    private const double Skin = 0.1;

    private readonly ArcTrailSeeker _seeker;
    private readonly ArcStrikeProfile _profile;
    private readonly CollisionWorld? _collision;
    private readonly ulong _target;
    private readonly Double3 _aside;
    private readonly List<Vector3D> _trail;

    // Whom the lightning touched and has not passed yet, with the worst it did to them.
    private readonly Dictionary<ulong, ArcTrailHit> _touches = [];
    private Double3 _at;
    private Double3 _velocity;
    private Double3 _goal;
    private int _steps;

    // Since its last point: how far and how long it flew.
    private double _flown;
    private double _sincePoint;
    private bool _reached;
    private bool _stopped;

    // How far the lightning has run, and the points of the trail it has passed.
    private int _passed;

    /// <summary>A seeker that starts.</summary>
    /// <param name="number">Its number in the raid.</param>
    /// <param name="pod">The pod it comes from.</param>
    /// <param name="profile">How it flies.</param>
    /// <param name="velocity">Its velocity, in centimetres per second.</param>
    /// <param name="aside">How far beside its target it goes.</param>
    /// <param name="targetAt">Where its target is, on the ground.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="now">Raid clock.</param>
    internal ArcSeekerItem(int number, ArcPodItem pod, ArcStrikeProfile profile, Vector3D velocity, Double3 aside, Vector3D targetAt, CollisionWorld? collision, double now)
        : base(number, pod.Arc, pod.Strike.SeekerClass, now)
    {
        (Strike, _seeker, _profile, _collision, _target, _aside) = (pod.Strike, pod.Strike.Seeker, profile, collision, pod.Target, aside);
        (_at, _velocity) = (Double3.From(pod.Location), Double3.From(velocity));
        _goal = Double3.From(targetAt) + aside + (ArcHoverMath.Up * profile.TargetHeight);
        _trail = [pod.Location];
    }

    /// <inheritdoc/>
    public override string ActorClass => ClassPaths.TrailblazerWorldItem;

    /// <inheritdoc/>
    public override Vector3D Location => _at.ToVector3D();

    /// <inheritdoc/>
    public override Rotator Rotation => Along(_velocity.ToVector3D());

    /// <inheritdoc/>
    public override Vector3D Velocity => _stopped || IgnitedAt is not null ? default : _velocity.ToVector3D();

    /// <inheritdoc/>
    public override bool Flies => !_stopped && IgnitedAt is null;

    /// <summary>The points of its trail, the first one first.</summary>
    public IReadOnlyList<Vector3D> Trail => _trail;

    /// <summary>Raid clock when lightning started to run along its trail; null before that.</summary>
    public double? IgnitedAt { get; private set; }

    /// <summary>What it is part of.</summary>
    internal ArcTrailStrike Strike { get; }

    /// <summary>Who was struck by the lightning already, by their network id, since it strikes everybody once.</summary>
    internal HashSet<ulong> Struck { get; } = [];

    /// <summary>Who the lightning touches where it is now.</summary>
    internal HashSet<ulong> Touched { get; } = [];

    /// <summary>Remembers whom the lightning touches: of all it does to them on its way only the worst counts.</summary>
    /// <param name="who">Their network id.</param>
    /// <param name="hit">What it does to them here.</param>
    internal void Remember(ulong who, ArcTrailHit hit)
    {
        if (Struck.Contains(who))
        {
            return;
        }

        Touched.Add(who);
        if (!_touches.TryGetValue(who, out ArcTrailHit? worst) || hit.Share > worst.Share)
        {
            _touches[who] = hit;
        }
    }

    /// <summary>Those the lightning touched and is past now, who are struck with that.</summary>
    /// <param name="everybody">Whether it is at its end, so that it is past all of them.</param>
    /// <returns>What it does to each.</returns>
    internal IReadOnlyList<ArcTrailHit> Passed(bool everybody)
    {
        if (_touches.Count == 0)
        {
            return [];
        }

        KeyValuePair<ulong, ArcTrailHit>[] passed = [.. _touches.Where(touch => everybody || !Touched.Contains(touch.Key))];
        foreach ((ulong who, _) in passed)
        {
            _touches.Remove(who);
            Struck.Add(who);
        }

        return [.. passed.Select(touch => touch.Value)];
    }

    /// <summary>Flies it on until its trail ignites.</summary>
    /// <param name="now">Raid clock.</param>
    /// <param name="players">The players.</param>
    internal void Fly(double now, IReadOnlyList<ArcSensedPlayer> players)
    {
        if (IgnitedAt is not null)
        {
            return;
        }

        foreach (ArcSensedPlayer player in players)
        {
            if (player.Target == _target && player is { Perceivable: true, Cloaked: false })
            {
                _goal = Double3.From(player.Location) + (Double3.From(player.Velocity) * _seeker.LeadSeconds) + _aside + (ArcHoverMath.Up * _profile.TargetHeight);
            }
        }

        int due = BouncingBall.Steps(Math.Min(now - Since, _seeker.IgnitionSeconds));
        for (; _steps < due && !_stopped; _steps++)
        {
            Step();
        }

        if (now - Since >= _seeker.IgnitionSeconds)
        {
            Ignite();
        }
    }

    /// <summary>Runs the lightning on.</summary>
    /// <param name="now">Raid clock.</param>
    /// <returns>The points it came to since the last time, and whether it is at the end of the trail.</returns>
    internal (IReadOnlyList<Vector3D> Points, bool AtEnd) Burn(double now)
    {
        double left = (now - IgnitedAt!.Value) * _seeker.IgnitionSpeed;
        int reached = 1;
        for (; reached < _trail.Count; reached++)
        {
            left -= ArcRoutes.Distance(Point(reached - 1), Point(reached));
            if (left < 0)
            {
                break;
            }
        }

        Vector3D[] points = [.. Enumerable.Range(_passed, Math.Max(reached - _passed, 0)).Select(Point)];
        _passed = reached;
        return (points, reached == _trail.Count);
    }

    // A point of the trail in the order lightning runs along it.
    private Vector3D Point(int index) => _trail[_seeker.Backwards ? ^(index + 1) : index];

    private void Ignite()
    {
        // Clients run the lightning from one point to the next, so there have to be two that are not the same.
        if (_trail.Count < 2 || ArcRoutes.Distance(_trail[^1], Location) > 1)
        {
            _trail.Add(ArcRoutes.Distance(_trail[^1], Location) > 1 ? Location : Location with { Z = Location.Z + 1 });
        }

        IgnitedAt = Since + _seeker.IgnitionSeconds;
    }

    private void Step()
    {
        Steer();
        Double3 from = _at;
        double left = StepSeconds;
        for (int contact = 0; contact < 2 && left > 0; contact++)
        {
            Double3 next = _at + (_velocity * left);
            double length = (next - _at).Length();
            if (length <= 0 || _collision?.SweepSphereOut(Location, next.ToVector3D(), _profile.SeekerRadius, GameCollisionChannels.Minion, CollisionComplexity.Simple) is not { } hit)
            {
                _at = next;
                break;
            }

            double share = Math.Clamp(hit.Distance / length, 0, 1);
            Double3 normal = Double3.From(hit.Normal);
            _at += (_velocity * (left * share)) + (normal * Skin);
            if ((_goal - _at).Length() < _profile.StopDistance)
            {
                _stopped = true;
                break;
            }

            _velocity = Double3.From(BouncingBall.Bounced(_velocity.ToVector3D(), hit.Normal, 0));
            left *= 1 - share;
        }

        LeavePoint((_at - from).Length());
    }

    private void LeavePoint(double flown)
    {
        (_flown, _sincePoint) = (_flown + flown, _sincePoint + StepSeconds);
        if (_trail.Count >= _seeker.MaxPoints || ArcRoutes.Distance(_trail[^1], Location) < _seeker.MinPointDistance
            || (_flown < _seeker.PointDistance && _sincePoint < _seeker.PointSeconds))
        {
            return;
        }

        _trail.Add(Location);
        (_flown, _sincePoint) = (0, 0);
    }

    // It turns toward its target and, when something nearer is in the way, off that. Once it was at its target, it only falls.
    private void Steer()
    {
        Double3 toward = _goal - _at;
        double distance = toward.Length();
        _reached |= distance < _profile.ReachedDistance;
        if (_reached)
        {
            _velocity += new Double3(0, 0, -Gravity * StepSeconds);
            return;
        }

        double speed = Math.Min(Math.Max(_velocity.Length(), Strike.SeekerSpeed), _seeker.MaxSpeed);
        Double3 way = ArcHoverMath.SafeNormal(_velocity);
        way += (ArcHoverMath.SafeNormal(toward) - way) * (1 - Math.Exp(-_seeker.TrackingSpeed * StepSeconds));
        double ahead = Math.Min(_profile.AvoidDistance, distance);
        if (_collision?.SweepSphereOut(Location, (_at + (ArcHoverMath.SafeNormal(way) * ahead)).ToVector3D(), _profile.SeekerRadius, GameCollisionChannels.Minion, CollisionComplexity.Simple) is { } hit)
        {
            double near = 1 - (hit.Distance / ahead);
            way += Double3.From(hit.Normal) * (_seeker.AvoidanceStrength * near * near * speed / _profile.AvoidDistance * StepSeconds);
        }

        _velocity = ArcHoverMath.SafeNormal(way) * speed;
    }
}
