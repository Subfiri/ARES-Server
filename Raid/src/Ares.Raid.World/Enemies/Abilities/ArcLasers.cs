using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>An ARC's laser hurts a player.</summary>
/// <param name="Arc">The ARC.</param>
/// <param name="Target">The player's target component.</param>
/// <param name="Laser">The laser.</param>
/// <param name="Muzzle">Where the beam starts, in world centimetres.</param>
/// <param name="Impact">Where it touches the player, in world centimetres.</param>
/// <param name="Normal">The way out of the player there (unit).</param>
/// <param name="Doses">How many times it hurts them.</param>
public sealed record ArcLaserLanding(WorldArc Arc, ulong Target, ArcLaser Laser, Vector3D Muzzle, Vector3D Impact, Vector3D Normal, int Doses);

/// <summary>Where the part of an ARC's laser points.</summary>
/// <param name="PartId">The part.</param>
/// <param name="Tracks">Whether it follows the target by itself.</param>
/// <param name="Place">The place it points at otherwise, in world centimetres.</param>
/// <param name="Target">The target component.</param>
internal readonly record struct ArcLaserAim(int PartId, bool Tracks, Vector3D Place, ulong Target);

/// <summary>
/// The lasers an ARC fires from its head, one at a time (<see cref="ArcLaserProfile"/>). One that chases its target points at
/// where the target was when it winds up, and goes after it at its own speed from then on. One that sweeps follows the target
/// while it winds up and then goes over the place it was at. One of several beams fires each near the target. It starts one
/// only with a clear line to a target it sees, unless its grenades suit the target better. An ARC that chooses its attacks among
/// its moves (<see cref="ArcSituation.Choice"/>) fires the one it chose.
/// </summary>
/// <param name="options">The lasers it has.</param>
/// <param name="profile">When it fires which.</param>
/// <param name="body">The players' bodies.</param>
/// <param name="gun">Its launcher; null for none.</param>
/// <param name="ground">What moves it on the ground; null for a flying ARC.</param>
/// <param name="log">The ARC's log.</param>
/// <param name="seed">Seed of where its beams go.</param>
/// <param name="flight">What moves it in the air; null for a ground ARC.</param>
internal sealed class ArcLasers(IReadOnlyList<ArcLaserOption> options, ArcLaserProfile profile, ArcTargetBody body, ArcGun? gun, ArcGround? ground, ArcFireLog log, int seed, ArcFlight? flight = null) : IArcAttack
{
    // Name of the log line of each laser, once it is out.
    private const string EventName = "raid_arc_laser";

    // An update this little before a time is over counts.
    private const double TimeTolerance = 0.005;

    // How long a laser gives way to grenades that suit the target better but do not come.
    private const double GrenadePatience = 5;

    // How far below its target the ground is looked for, in centimetres.
    private const double GroundReach = 500;

    private readonly Random _random = new(seed);

    // The laser that runs.
    private ArcLaserOption? _runs;

    // Since when it fights, since when it waits for grenades, and when it last fired some.
    private double? _foughtSince;
    private double? _waitsSince;
    private double _grenadesAt = double.NegativeInfinity;

    // The feet of its target, and the place its beam goes at. A sweep starts from an origin and goes forward from there.
    private Double3 _feet;
    private Double3 _place;
    private Double3 _origin;
    private Double3 _forward;

    // How far above its feet the middle of its target is: none for a lure, which has no feet.
    private double _rise;

    // How many beams it fired, since when the last one is out, how fast it chases, when it was moved on and how often it hurt anyone.
    private int _beams;
    private double _beamAt;
    private double _speed;
    private double _movedAt;
    private int _hits;
    private IReadOnlyList<double>? _delays;
    private IReadOnlyList<ArcMultiTargetLaserSlot>? _multiSchedule;
    private double _multiActiveAt;

    // The ground the beam scorches, the last place it did, and where it meets the ground now.
    private WorldScorch? _scorched;
    private Double3 _scorchedAt;
    private CollisionHit? _met;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Laser;

    /// <inheritdoc/>
    public bool Idle => _runs is null;

    /// <summary>Never: it fires on the move.</summary>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <summary>Where the part of the laser that runs points; null while it points nowhere in particular.</summary>
    public ArcLaserAim? Aim => _runs is not { Laser: var laser, Run: var run } || (laser.Chase is not null && run.WindsDown) ? null
        : new ArcLaserAim(laser.PartIds[0], laser.Chase is null && (laser.Swipe is null || run.Prepares), _place.ToVector3D(), run.Target);

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        _grenadesAt = gun is { Fires: true } ? now : _grenadesAt;
        _foughtSince = situation is { InCombat: true, Dead: false } ? _foughtSince ?? now : null;
        if (_runs is { } running)
        {
            if (situation.Dead || !running.Works(situation.Health) || world.HeldIdle(arc) || (running.Run.Prepares && !situation.InCombat))
            {
                running.Run.Halt(now);
            }
            else
            {
                Advance(now, arc, running, world);
            }

            if (!running.Run.Idle)
            {
                return;
            }

            Cool(now, arc, running.Laser, world);
            _runs = null;
            _multiSchedule = null;
            ground?.Aim = null;
            world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"fired {_beams} of its {running.Laser.Name}, hurting players {_hits} times"), now);
        }

        if (situation is not { Dead: false, Held: false, Target: not 0, TargetLocation: { } feet })
        {
            return;
        }

        _rise = situation.TargetIsPoint ? 0 : body.MiddleHeight;
        if ((situation.Choice is { } choice ? Chosen(choice, situation, Double3.From(feet)) : situation.TargetVisible ? Best(now, situation, Double3.From(feet), world) : null) is { } next)
        {
            Start(now, next, situation, world.Collision, world.Players);
        }
    }

    /// <inheritdoc/>
    public ArcAttackState? StateOf(int capabilityId, IReadOnlyList<double> health)
    {
        foreach (ArcLaserOption option in options)
        {
            if (option.Laser.CapabilityId == capabilityId)
            {
                return option.Works(health) && (_runs is null || _runs == option) ? option.Run.Attack : ArcAttackState.Unusable;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public void Abandon(double now, WorldArc arc, IArcSurroundings world)
    {
        if (_runs is not { Laser: var laser })
        {
            return;
        }

        _met = null;
        _delays = null;
        _multiSchedule = null;
        Cool(now, arc, laser, world);
    }

    // The laser the ARC chose among its moves, once it points at the target; null for none.
    private ArcLaserOption? Chosen(ArcAttackChoice choice, ArcSituation situation, Double3 feet) =>
        options.FirstOrDefault(option => option.Laser.CapabilityId == choice.CapabilityId) is { } chosen && chosen.Works(situation.Health)
            && ground?.HoldsFire(Muzzle(chosen).ToVector3D(), Middle(feet).ToVector3D(), profile.AimDegrees) != true
            ? chosen
            : null;

    // The laser with the highest score that has a clear line to the target; null when none is worth it or the grenades are better.
    private ArcLaserOption? Best(double now, ArcSituation situation, Double3 feet, IArcSurroundings world)
    {
        double distance = situation.LevelDistance;
        double fought = Share(now - (_foughtSince ?? now), profile.CombatSeconds);
        (ArcLaserOption? Option, double Score) best = (null, profile.LeastScore);
        Double3 centre = Middle(feet);
        foreach (ArcLaserOption option in options)
        {
            double score = ArcAttackScore.At(option.Choice.Scores, distance) * fought * Share(now - option.UsedAt, profile.AgainSeconds);
            if (score < best.Score || !option.Works(situation.Health))
            {
                continue;
            }

            score *= Slope(option, centre);
            best = score >= best.Score ? (option, score) : best;
        }

        if (best.Option is not { } chosen || GivesWay(now, situation, best.Score, distance, fought))
        {
            return null;
        }

        Double3 muzzle = Muzzle(chosen);
        return !HoldsFire(muzzle, centre) && Clear(muzzle, centre, world.Collision) ? chosen : null;
    }

    // Whether its grenades are the better attack and may still come.
    private bool GivesWay(double now, ArcSituation situation, double score, double distance, double fought)
    {
        bool better = gun is not null && ArcGun.IntactPart(gun.Control.Weapon, situation.Health) is not null
            && ArcAttackScore.At(profile.Grenades, distance) * fought * Share(now - _grenadesAt, profile.AgainSeconds) > score;
        _waitsSince = better && gun is { Fires: false } ? _waitsSince ?? now : null;
        return better && (_waitsSince is not { } since || now - since < GrenadePatience);
    }

    // The share of its score that is left for a target above its muzzle.
    private double Slope(ArcLaserOption option, Double3 centre)
    {
        if (option.Choice.MaxUpAngle is not { } most)
        {
            return 1;
        }

        Double3 way = centre - Muzzle(option);
        return 1 - Math.Clamp(Math.Atan2(way.Z, double.Hypot(way.X, way.Y)) * 180 / Math.PI / most, 0, 1);
    }

    private void Start(double now, ArcLaserOption option, ArcSituation situation, CollisionWorld? collision, IReadOnlyList<ArcSensedPlayer> players)
    {
        (_runs, _beams, _hits, _waitsSince, _movedAt, _delays, _multiSchedule, _multiActiveAt) = (option, 0, 0, null, now, null, null, now);
        _feet = Double3.From(situation.TargetLocation ?? situation.Location);
        _place = option.Laser.Chase is null ? Middle(_feet) : Grounded(_feet, collision);
        if (option.Laser.MultiTarget is { } multiTarget)
        {
            Double3 muzzle = Muzzle(option);
            Double3 primaryDirection = (Middle(_feet) - muzzle).Normalized();
            IEnumerable<ulong> candidates = players
                .Where(player => player.Perceivable && InMultiTargetFilter(multiTarget, muzzle, primaryDirection, Middle(Double3.From(player.Location)), collision))
                .Select(player => player.Target)
                .Prepend(situation.Target);
            _multiSchedule = ArcMultiTargetLaser.Schedule(multiTarget, candidates);
        }

        option.Run.Start(now, situation.Target, _feet.ToVector3D());
    }

    private static bool InMultiTargetFilter(ArcLaserMultiTarget settings, Double3 muzzle, Double3 primaryDirection, Double3 targetCentre, CollisionWorld? collision)
    {
        if (settings.TargetConeAngleDegrees is not { } coneDegrees || coneDegrees <= 0 || primaryDirection.LengthSquared() <= 0)
        {
            return settings.MinTargetClearShot is not > 0 || Clear(muzzle, targetCentre, collision);
        }

        Double3 way = (targetCentre - muzzle).Normalized();
        double minDot = Math.Cos(coneDegrees * Math.PI / 180.0);
        if (way.LengthSquared() == 0 || ((primaryDirection.X * way.X) + (primaryDirection.Y * way.Y) + (primaryDirection.Z * way.Z)) < minDot)
        {
            return false;
        }

        return settings.MinTargetClearShot is not > 0 || Clear(muzzle, targetCentre, collision);
    }

    private void Advance(double now, WorldArc arc, ArcLaserOption option, IArcSurroundings world)
    {
        ArcLaser laser = option.Laser;
        ArcAbilityRun run = option.Run;
        foreach (ArcSensedPlayer player in world.Players)
        {
            if (player.Target == run.Target && player.Perceivable)
            {
                _feet = Double3.From(player.Location);
            }
        }

        option.UsedAt = now;
        Double3 muzzle = Muzzle(option);
        int beamCount = _multiSchedule?.Count ?? _delays?.Count ?? laser.Beams;
        if (_multiSchedule is { } schedule)
        {
            if (run.Update(now, _beams >= beamCount && now - _beamAt >= laser.BeamSeconds - TimeTolerance))
            {
                run.Works = true;
                _multiActiveAt = now;
                if (beamCount > 0 && schedule[0].FireOffsetSeconds <= TimeTolerance)
                {
                    AimAtTarget(now, laser, schedule[0].Target, world.Players);
                    Begin(now, option, muzzle, world.Collision);
                }
            }
            else if (run.Acts && _beams < beamCount && now - _multiActiveAt >= schedule[_beams].FireOffsetSeconds - TimeTolerance)
            {
                AimAtTarget(now, laser, schedule[_beams].Target, world.Players);
                if (_beams > 0)
                {
                    run.Repeat(now);
                }

                Begin(now, option, muzzle, world.Collision);
            }
        }
        else if (run.Update(now, _beams >= beamCount && now - _beamAt >= laser.BeamSeconds - TimeTolerance))
        {
            run.Works = true;
            if (laser.Pattern is { } pattern)
            {
                ProceduralActivation activation = ProceduralActivation.Pick(_random);
                _delays = ProceduralPattern.Generate(pattern, activation).Delays;
                _beamAt = now;
                log.Add(new ArcActivationMessage(now, new ProceduralActivationCall((byte)laser.CapabilityId, activation.CalculationData, activation.Seed)));
                if (_delays.Count > 0 && _delays[0] <= TimeTolerance)
                {
                    Scatter(now, laser, muzzle, world.Collision);
                    Begin(now, option, muzzle, world.Collision);
                }
            }
            else
            {
                Begin(now, option, muzzle, world.Collision);
            }
        }
        else if (run.Primed)
        {
            Scatter(now, laser, muzzle, world.Collision);
        }
        else if (run.Acts && _beams < beamCount && now - _beamAt >= (_delays is not null ? _delays[_beams] : laser.BeamGapSeconds) - TimeTolerance)
        {
            Scatter(now, laser, muzzle, world.Collision);
            if (_beams > 0)
            {
                run.Repeat(now);
            }

            Begin(now, option, muzzle, world.Collision);
        }

        if (run.Acts && _beams > 0)
        {
            Move(now, laser, muzzle, world.Collision);
            Touch(now, arc, option, muzzle, world);
        }
        else if (run.WindsDown)
        {
            Cool(now, arc, laser, world);
        }
        else if (run.Prepares && laser.Chase is null)
        {
            _place = Middle(_feet);
        }

        _movedAt = now;
        ground?.Aim = run.WindsDown || run.Idle ? null : (run.Acts && laser.Beams == 1 ? _place : Middle(_feet)).ToVector3D();
    }

    private void AimAtTarget(double now, ArcLaser laser, ulong target, IReadOnlyList<ArcSensedPlayer> players)
    {
        foreach (ArcSensedPlayer player in players)
        {
            if (player.Target != target || !player.Perceivable)
            {
                continue;
            }

            _feet = Double3.From(player.Location);
            _place = Middle(_feet);
            log.Add(new ArcTargetLocationMessage(now, (byte)laser.CapabilityId, _place.ToVector3D()));
            return;
        }
    }

    // A beam goes out: one that sweeps does so from here on over where its target is now.
    private void Begin(double now, ArcLaserOption option, Double3 muzzle, CollisionWorld? collision)
    {
        (_beamAt, _beams) = (now, _beams + 1);
        option.Beam.Start();
        if (option.Laser.Chase is { } chase)
        {
            _speed = double.Lerp(chase.NearSpeed, chase.FarSpeed, Share((Middle(_feet) - muzzle).Length() - chase.NearDistance, chase.FarDistance - chase.NearDistance));
        }

        if (option.Laser.Swipe is null)
        {
            return;
        }

        _place = _origin = Grounded(_feet, collision);
        _forward = ((_origin - muzzle) with { Z = 0 }).Normalized();
    }

    // Where the next of several beams goes: near the target and on past it, up to the world. Clients are told before it goes out.
    private void Scatter(double now, ArcLaser laser, Double3 muzzle, CollisionWorld? collision)
    {
        if (laser.Beams == 1)
        {
            return;
        }

        Double3 way = Middle(_feet) - muzzle;
        Double3 direction = Double3.From(ArcGunnery.Spread(way.Normalized().ToVector3D(), profile.SpreadDegrees, _random));
        double length = way.Length() + laser.ShootPast;
        double? met = way.LengthSquared() > 0 ? collision?.Raycast(muzzle.ToVector3D(), direction.ToVector3(), length, GameCollisionChannels.AiTraceProjectile, CollisionComplexity.Simple)?.Distance : null;
        _place = muzzle + (direction * (met ?? length));
        log.Add(new ArcTargetLocationMessage(now, (byte)laser.CapabilityId, _place.ToVector3D()));
    }

    // The place of a beam that chases its target or sweeps goes on.
    private void Move(double now, ArcLaser laser, Double3 muzzle, CollisionWorld? collision)
    {
        if (laser.Chase is { } chase)
        {
            // Not at the middle of the body, but lower.
            Double3 way = _feet with { Z = _feet.Z + (body.HalfHeight / 2) } - _place;
            double step = _speed * (now - _movedAt);
            _place += way.Length() <= step ? way : way.Normalized() * step;
            Double3 reach = _place - muzzle;
            _place = reach.Length() <= chase.MaxDistance ? _place : muzzle + (reach.Normalized() * chase.MaxDistance);
        }

        if (laser.Swipe is not { } legs)
        {
            return;
        }

        double left = now - _beamAt;
        double offset = legs[^1].To;
        foreach (ArcLaserSwipeLeg leg in legs)
        {
            if (left <= leg.Seconds)
            {
                offset = double.Lerp(leg.From, leg.To, left / leg.Seconds);
                break;
            }

            left -= leg.Seconds;
        }

        // Along the ground from where it was, not over a roof above it.
        _place = Grounded((_origin + (_forward * offset)) with { Z = _place.Z }, collision);
    }

    private void Touch(double now, WorldArc arc, ArcLaserOption option, Double3 muzzle, IArcSurroundings world)
    {
        // One of several beams is out before the next one.
        if (now - _beamAt >= option.Laser.BeamSeconds - TimeTolerance)
        {
            return;
        }

        ArcLaserTouch touch = option.Beam.Advance(now, muzzle, _place, world.Players, world.Collision);
        if (touch.Doses > 0)
        {
            _hits += touch.Doses;
            world.Land(new ArcLaserLanding(arc, touch.Target, option.Laser, muzzle.ToVector3D(), touch.Entry.Point, touch.Entry.Normal, touch.Doses));
        }

        _met = touch.World;
        if (option.Laser.Scorch is { } scorch && _met is { } met && (_scorched is null || (Double3.From(met.Point) - _scorchedAt).Length() > scorch.Radius))
        {
            Scorch(now, arc, scorch, met, world);
        }
    }

    // The beam is over: it scorches the place it went out at too, and no more.
    private void Cool(double now, WorldArc arc, ArcLaser laser, IArcSurroundings world)
    {
        if (laser.Scorch is { } scorch && _met is { } met)
        {
            Scorch(now, arc, scorch, met, world);
        }

        _scorched?.Finish();
        (_scorched, _met) = (null, null);
    }

    // Only ground that is not too steep.
    private void Scorch(double now, WorldArc arc, ArcLaserScorch scorch, CollisionHit met, IArcSurroundings world)
    {
        Double3 normal = Double3.From(met.Normal);
        if (normal.Z <= Math.Cos(scorch.MaxSlope * Math.PI / 180))
        {
            return;
        }

        _scorchedAt = Double3.From(met.Point);
        if (_scorched is null)
        {
            _scorched = world.Scorch(arc, scorch, body, met.Point, normal, now);
        }
        else
        {
            _scorched.Add(met.Point, normal, now);
        }
    }

    private bool HoldsFire(Double3 muzzle, Double3 centre)
    {
        if (ground is not null)
        {
            return ground.HoldsFire(muzzle.ToVector3D(), centre.ToVector3D(), profile.AimDegrees);
        }

        if (flight is null || profile.AimDegrees <= 0)
        {
            return false;
        }

        Double3 way = centre - muzzle;
        if (way is { X: 0, Y: 0 })
        {
            return false;
        }

        double diff = Math.Abs(Math.IEEERemainder(Math.Atan2(way.Y, way.X) - flight.Pose.Yaw, 2 * Math.PI));
        return diff > profile.AimDegrees * Math.PI / 180;
    }

    private Double3 Muzzle(ArcLaserOption option) =>
        Double3.From(ArcGunnery.Muzzle(ground?.GunPose ?? flight?.Pose ?? default, option.Laser.Muzzles[0].Transform));

    private Double3 Middle(Double3 feet) => feet with { Z = feet.Z + _rise };

    private static bool Clear(Double3 muzzle, Double3 place, CollisionWorld? collision)
    {
        Double3 way = place - muzzle;
        return collision?.Raycast(muzzle.ToVector3D(), way.ToVector3(), way.Length(), GameCollisionChannels.AiTraceProjectile, CollisionComplexity.Simple) is null;
    }

    // A place on the ground below, or above by no more than a player's height; itself where there is none near.
    private Double3 Grounded(Double3 place, CollisionWorld? collision) =>
        place with { Z = collision?.GroundHeight(place.X, place.Y, place.Z + (2 * body.HalfHeight), (2 * body.HalfHeight) + GroundReach, CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile)) ?? place.Z };

    // How much of a span is over, from 0 to 1.
    private static double Share(double passed, double span) => span > 0 ? Math.Clamp(passed / span, 0, 1) : 1;
}
