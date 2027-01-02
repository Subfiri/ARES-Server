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
/// The lasers an ARC fires from its head or body, one at a time (<see cref="ArcLaserProfile"/>). One that chases its target points
/// at where the target was when it winds up, and goes after it at its own speed from then on. One that sweeps follows the target
/// while it winds up and then goes over the place it was at. One of several beams fires each near the target, some of them as many
/// as it draws each time (<see cref="ProceduralPattern"/>). None fires while the ARC's own shield keeps it from that. It starts one
/// only with a clear line to a target it sees, unless its grenades suit the target better. An ARC that chooses its attacks among
/// its moves (<see cref="ArcSituation.Choice"/>) fires the one it chose.
/// </summary>
/// <param name="options">The lasers it has.</param>
/// <param name="profile">When it fires which.</param>
/// <param name="body">The players' bodies.</param>
/// <param name="gun">Its launcher; null for none.</param>
/// <param name="mount">What they sit on.</param>
/// <param name="log">The ARC's log.</param>
/// <param name="seed">Seed of where its beams go.</param>
internal sealed class ArcLasers(IReadOnlyList<ArcLaserOption> options, ArcLaserProfile profile, ArcTargetBody body, ArcGun? gun, ArcLaserMount mount, ArcFireLog log, int seed) : IArcAttack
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

    // What the laser that runs drew: the delay before each of its beams, and what clients draw the same from; null for one that draws nothing.
    private (IReadOnlyList<double> Delays, ProceduralActivation Activation)? _drawn;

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
            if (situation.Dead || situation.Silenced || !running.Works(situation.Health) || world.HeldIdle(arc) || (running.Run.Prepares && !situation.InCombat))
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
            mount.Point(null);
            world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"fired {_beams} of its {running.Laser.Name}, hurting players {_hits} times"), now);
        }

        if (situation is not { Dead: false, Held: false, Silenced: false, Target: not 0, TargetLocation: { } feet })
        {
            return;
        }

        _rise = situation.TargetIsPoint ? 0 : body.MiddleHeight;
        if ((situation.Choice is { } choice ? Chosen(choice, arc, situation, Double3.From(feet), world) : situation.TargetVisible ? Best(now, arc, situation, Double3.From(feet), world) : null) is { } next)
        {
            Start(now, next, situation, world.Collision);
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
        Cool(now, arc, laser, world);
    }

    // The laser the ARC chose among its moves, once it points at the target; null for none.
    private ArcLaserOption? Chosen(ArcAttackChoice choice, WorldArc arc, ArcSituation situation, Double3 feet, IArcSurroundings world) =>
        options.FirstOrDefault(option => option.Laser.CapabilityId == choice.CapabilityId) is { } chosen && chosen.Works(situation.Health)
            && mount.PointsAt(arc, mount.Muzzle(arc, chosen.Laser, world), Middle(feet), world)
            ? chosen
            : null;

    // The laser with the highest score that has a clear line to the target; null when none is worth it or the grenades are better.
    private ArcLaserOption? Best(double now, WorldArc arc, ArcSituation situation, Double3 feet, IArcSurroundings world)
    {
        double seconds = now - (_foughtSince ?? now);
        if (seconds < profile.StartSeconds)
        {
            return null;
        }

        double distance = situation.LevelDistance;
        double fought = ArcLaserMount.Share(seconds, profile.CombatSeconds);
        (ArcLaserOption? Option, double Score) best = (null, 0);
        Double3 centre = Middle(feet);
        foreach (ArcLaserOption option in options)
        {
            double score = ArcAttackScore.At(option.Choice.Scores, distance) * fought * ArcLaserMount.Share(now - option.UsedAt, profile.AgainSeconds);
            double least = Math.Max(best.Score, option.Choice.LeastScore);
            if (score < least || !option.Works(situation.Health))
            {
                continue;
            }

            score *= Slope(option, mount.Muzzle(arc, option.Laser, world), centre);
            best = score >= least ? (option, score) : best;
        }

        if (best.Option is not { } chosen || GivesWay(now, situation, best.Score, distance, fought))
        {
            return null;
        }

        Double3 muzzle = mount.Muzzle(arc, chosen.Laser, world);
        return mount.PointsAt(arc, muzzle, centre, world) && ArcLaserMount.Clear(muzzle, centre, world.Collision) ? chosen : null;
    }

    // Whether its grenades are the better attack and may still come.
    private bool GivesWay(double now, ArcSituation situation, double score, double distance, double fought)
    {
        bool better = gun is not null && ArcGun.IntactPart(gun.Control.Weapon, situation.Health) is not null
            && ArcAttackScore.At(profile.Grenades, distance) * fought * ArcLaserMount.Share(now - _grenadesAt, profile.AgainSeconds) > score;
        _waitsSince = better && gun is { Fires: false } ? _waitsSince ?? now : null;
        return better && (_waitsSince is not { } since || now - since < GrenadePatience);
    }

    // The share of its score that is left for a target above its muzzle.
    private static double Slope(ArcLaserOption option, Double3 muzzle, Double3 centre)
    {
        if (option.Choice.MaxUpAngle is not { } most)
        {
            return 1;
        }

        Double3 way = centre - muzzle;
        return 1 - Math.Clamp(Math.Atan2(way.Z, double.Hypot(way.X, way.Y)) * 180 / Math.PI / most, 0, 1);
    }

    private void Start(double now, ArcLaserOption option, ArcSituation situation, CollisionWorld? collision)
    {
        (_runs, _beams, _hits, _drawn, _waitsSince, _movedAt) = (option, 0, 0, null, null, now);
        _feet = Double3.From(situation.TargetLocation ?? situation.Location);
        _place = option.Laser.Chase is null ? Middle(_feet) : Grounded(_feet, collision);
        option.Run.Start(now, situation.Target, _feet.ToVector3D());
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
        Double3 muzzle = mount.Muzzle(arc, laser, world);
        if (_drawn is { Activation: var activation } && run.Due(now))
        {
            log.Add(new ArcActivationMessage(now, new ProceduralActivationCall((byte)laser.CapabilityId, activation.CalculationData, activation.Seed)));
            Scatter(now, laser, muzzle, world.Collision);
        }

        int beams = _drawn?.Delays.Count ?? laser.Beams;
        if (run.Update(now, _beams >= beams && now - _beamAt >= laser.BeamSeconds - TimeTolerance))
        {
            run.Works = true;
            Begin(now, arc, option, muzzle, world);
        }
        else if (run.Primed)
        {
            if (laser.Pattern is { } pattern)
            {
                Draw(run, pattern);
            }
            else
            {
                Scatter(now, laser, muzzle, world.Collision);
            }
        }
        else if (run.Acts && _beams < beams && now - _beamAt >= (_drawn?.Delays[_beams] ?? laser.BeamGapSeconds) - TimeTolerance)
        {
            Scatter(now, laser, muzzle, world.Collision);
            run.Repeat(now);
            Begin(now, arc, option, muzzle, world);
        }

        if (run.Acts)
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
        mount.Point(run.WindsDown || run.Idle ? null : (run.Acts && !HasSeveral(laser) ? _place : Middle(_feet)).ToVector3D());
    }

    // Draws how many beams go out and when, once for each time it fires.
    private void Draw(ArcAbilityRun run, ArcActivationPattern pattern)
    {
        if (_drawn is not null)
        {
            return;
        }

        ProceduralActivation activation = ProceduralActivation.Pick(_random);
        IReadOnlyList<double> delays = ProceduralPattern.Generate(pattern, activation).Delays;
        _drawn = (delays, activation);
        run.ReadySeconds = delays.Count > 0 ? delays[0] : 0;
    }

    private static bool HasSeveral(ArcLaser laser) => laser.Beams > 1 || laser.Pattern is not null;

    // A beam goes out: one that sweeps does so from here on over where its target is now, and short ones push an ARC back that flies.
    private void Begin(double now, WorldArc arc, ArcLaserOption option, Double3 muzzle, IArcSurroundings world)
    {
        (_beamAt, _beams) = (now, _beams + 1);
        option.Beam.Start();
        if (HasSeveral(option.Laser))
        {
            world.Recoil(arc, muzzle, _place, profile.RecoilSpeed);
        }

        if (option.Laser.Chase is { } chase)
        {
            _speed = double.Lerp(chase.NearSpeed, chase.FarSpeed, ArcLaserMount.Share((Middle(_feet) - muzzle).Length() - chase.NearDistance, chase.FarDistance - chase.NearDistance));
        }

        if (option.Laser.Swipe is null)
        {
            return;
        }

        _place = _origin = Grounded(_feet, world.Collision);
        _forward = ((_origin - muzzle) with { Z = 0 }).Normalized();
    }

    // Where the next of several beams goes: near the target and on past it, up to the world. Clients are told before it goes out.
    private void Scatter(double now, ArcLaser laser, Double3 muzzle, CollisionWorld? collision)
    {
        if (!HasSeveral(laser))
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

    private Double3 Middle(Double3 feet) => feet with { Z = feet.Z + _rise };

    // A place on the ground below, or above by no more than a player's height; itself where there is none near.
    private Double3 Grounded(Double3 place, CollisionWorld? collision) =>
        place with { Z = collision?.GroundHeight(place.X, place.Y, place.Z + (2 * body.HalfHeight), (2 * body.HalfHeight) + GroundReach, CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile)) ?? place.Z };
}
