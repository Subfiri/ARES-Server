using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The laser with which an ARC fires once at each of several targets (<see cref="ArcLaserVolley"/>): wound up, it warns the
/// nearest it sees ahead of it one after the other, waits, and fires at them in the same order. It goes on at the last place of
/// one it lost sight of. It fires a little behind one that runs across its line of fire, or slides or rolls across it at half that speed.
/// </summary>
/// <param name="laser">The laser (game data).</param>
/// <param name="volley">How it takes on its targets.</param>
/// <param name="ability">Its capability.</param>
/// <param name="profile">When the ARC fires its lasers.</param>
/// <param name="choice">When it fires this one.</param>
/// <param name="body">The players' bodies.</param>
/// <param name="mount">What it sits on.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
internal sealed class ArcDeadEye(ArcLaser laser, ArcLaserVolley volley, ArcAbility ability, ArcLaserProfile profile, ArcDeadEyeProfile choice, ArcTargetBody body, ArcLaserMount mount,
    ArcCapabilitySequence sequence, ArcFireLog log) : IArcAttack
{
    // Name of the log line of each volley, once it is out.
    private const string EventName = "raid_arc_laser";

    // An update this little before a time is over counts.
    private const double TimeTolerance = 0.005;

    // How often it counts its targets while it does not fire, and looks whether it still sees each while it does, in seconds.
    private const double CountSeconds = 0.25;
    private const double SightSeconds = 0.5;

    // As in the game, a target that moves this fast across the line of fire, in centimetres per second, is fired at where it
    // was this many seconds ago, but no farther behind it than that many centimetres; one that slides or rolls, this much higher.
    private const double FastSpeed = 800;
    private const double FastSlideSpeed = 400;
    private const double BehindSeconds = 0.1;
    private const double MostBehind = 100;
    private const double SlideRise = 20;

    private readonly ArcAbilityRun _run = new(ability, laser.WindUpSeconds, laser.WindDownSeconds, sequence, log) { StaysDecided = true };
    private readonly ArcLaserBeam _beam = new(laser, body);
    private readonly ArcAttackScore[] _worth = [.. volley.Scores.Select(static score => new ArcAttackScore(score.Targets, score.Score))];

    // Whom it fires at, in order.
    private readonly List<Mark> _marks = [];

    // How many of them it warned and how many it fired at, when the next is due, and how often it hurt anyone.
    private int _warned;
    private int _fired;
    private double _nextAt;
    private int _hits;

    // Since when it fights, when it last ran, and when it counts its targets again.
    private double? _foughtSince;
    private double _usedAt = double.NegativeInfinity;
    private double _countsAt;

    // Where its target is while it winds up.
    private Double3 _place;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Laser;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <summary>Whether it runs and has not fired at everyone yet.</summary>
    public bool Busy => _run.Busy;

    /// <summary>Never: it fires on the move.</summary>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <summary>Where the part of the laser points; null while it points nowhere in particular.</summary>
    public ArcLaserAim? Aim
    {
        get
        {
            if (!_run.Busy)
            {
                return null;
            }

            return _marks.Count == 0
                ? new ArcLaserAim(laser.PartIds[0], true, _place.ToVector3D(), _run.Target)
                : new ArcLaserAim(laser.PartIds[0], Current.Seen && Current.Target == _run.Target, Current.Place.ToVector3D(), Current.Target);
        }
    }

    // Whom it fires at next, or did last.
    private Mark Current => _marks[Math.Min(_fired, _marks.Count - 1)];

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        _foughtSince = situation is { InCombat: true, Dead: false } ? _foughtSince ?? now : null;
        if (!_run.Idle)
        {
            if (situation.Dead || situation.Silenced || !Works(situation.Health) || world.HeldIdle(arc) || (_run.Prepares && !situation.InCombat))
            {
                _run.Halt(now);
            }
            else
            {
                Advance(now, arc, situation, world);
            }

            if (!_run.Idle)
            {
                return;
            }

            mount.Point(null);
            world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"fired {_fired} of its {laser.Name} at {_marks.Count} targets, hurting players {_hits} times"), now);
            _marks.Clear();
        }

        if (situation is not { Dead: false, Held: false, Silenced: false, TargetVisible: true, Target: not 0, TargetLocation: { } feet } || !Suits(now, arc, situation, world))
        {
            return;
        }

        (_warned, _fired, _hits, _place) = (0, 0, 0, Middle(feet));
        _run.Start(now, situation.Target, feet);
    }

    /// <inheritdoc/>
    public ArcAttackState? StateOf(int capabilityId, IReadOnlyList<double> health) =>
        capabilityId != laser.CapabilityId ? null : Works(health) ? _run.Attack : ArcAttackState.Unusable;

    /// <inheritdoc/>
    public void Abandon(double now, WorldArc arc, IArcSurroundings world)
    {
        // Its beams leave nothing behind.
    }

    private bool Works(IReadOnlyList<double> health) => ArcCapabilityRules.Works(laser.PartIds, laser.RequiredIntactness, health);

    // Whether it is worth it now. Its targets are only counted when enough of them could make it so.
    private bool Suits(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        double fought = now - (_foughtSince ?? now);
        double score = ArcAttackScore.At(choice.Scores, situation.LevelDistance) * ArcLaserMount.Share(fought, profile.CombatSeconds) * ArcLaserMount.Share(now - _usedAt, choice.AgainSeconds);
        if (now < _countsAt || fought < profile.StartSeconds || score < choice.LeastScore || !Works(situation.Health))
        {
            return false;
        }

        _countsAt = now + CountSeconds;
        return ArcAttackScore.At(_worth, Targets(arc, world).Count) >= choice.LeastScore;
    }

    private void Advance(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        _usedAt = now;
        if (_run.Update(now, _fired >= _marks.Count && now >= _nextAt - TimeTolerance))
        {
            _marks.AddRange(Targets(arc, world));
            (_run.Works, _nextAt) = (_marks.Count > 0, now);
        }

        if (_run.Prepares && situation.TargetLocation is { } feet)
        {
            _place = Middle(feet);
        }

        if (_run.Acts && _marks.Count > 0)
        {
            Double3 muzzle = mount.Muzzle(arc, laser, world);
            Follow(now, muzzle, world);
            Warn(now);
            Fire(now, arc, muzzle, world);
        }

        mount.Point(Aim?.Place);
    }

    // The players it can take on, the nearest first.
    private List<Mark> Targets(WorldArc arc, IArcSurroundings world)
    {
        Double3 muzzle = mount.Muzzle(arc, laser, world);
        return
        [
            .. world.SeenBy(arc).Select(player => new Mark(player.Target, Middle(player.Location)))
                .Where(mark => mount.Covers(arc, muzzle, mark.Place, volley.ConeDegrees, world) && ArcLaserMount.Clear(muzzle, mark.Place, world.Collision))
                .OrderBy(mark => (mark.Place - muzzle).LengthSquared())
                .Take(volley.MaxTargets),
        ];
    }

    // Goes after whom it still fires at, and tells clients of those it loses sight of or sees again.
    private void Follow(double now, Double3 muzzle, IArcSurroundings world)
    {
        foreach (Mark mark in _marks.Skip(_fired))
        {
            ArcSensedPlayer player = world.Players.FirstOrDefault(each => each.Target == mark.Target);
            bool there = player.Target != 0 && player.Perceivable;
            if (now >= mark.LooksAt)
            {
                mark.LooksAt = now + SightSeconds;
                bool sees = there && ArcLaserMount.Clear(muzzle, Middle(player.Location), world.Collision);
                if (sees != mark.Seen)
                {
                    mark.Seen = sees;
                    log.Add(new ArcTargetEventMessage(now, ability.CapabilityId, sees ? CapabilityTargetEventType.UseTarget : CapabilityTargetEventType.UseLocation, mark.Target,
                        sees ? null : mark.Place.ToVector3D()));
                }
            }

            if (mark.Seen && there)
            {
                (mark.Place, mark.Velocity, mark.Slides) = (Middle(player.Location), Double3.From(player.Velocity), player.Rolls || player.Stance == CharacterStance.Slide);
            }
        }
    }

    private void Warn(double now)
    {
        while (_warned < _marks.Count && now >= _nextAt - TimeTolerance)
        {
            Mark mark = _marks[_warned];
            log.Add(new ArcTargetEventMessage(now, ability.CapabilityId, CapabilityTargetEventType.Warning, mark.Target, mark.Place.ToVector3D()));
            if (++_warned < _marks.Count)
            {
                _nextAt += volley.WarningGapSeconds;
                continue;
            }

            log.Add(new ArcWarningsOverMessage(now, ability.CapabilityId));
            _nextAt += volley.AimSeconds;
        }
    }

    private void Fire(double now, WorldArc arc, Double3 muzzle, IArcSurroundings world)
    {
        while (_warned == _marks.Count && _fired < _marks.Count && now >= _nextAt - TimeTolerance)
        {
            Mark mark = _marks[_fired];
            if (Behind(mark, muzzle) is { } behind)
            {
                mark.Place = behind;
                log.Add(new ArcTargetEventMessage(now, ability.CapabilityId, CapabilityTargetEventType.UseLocation, mark.Target, behind.ToVector3D()));
            }

            log.Add(new ArcTargetLocationMessage(now, ability.CapabilityId, mark.Place.ToVector3D()));
            log.Add(new ArcTargetEventMessage(now, ability.CapabilityId, CapabilityTargetEventType.Shot, mark.Target, mark.Place.ToVector3D()));
            _beam.Start();
            ArcLaserTouch touch = _beam.Advance(now, muzzle, mark.Place, world.Players, world.Collision);
            if (touch.Doses > 0)
            {
                _hits += touch.Doses;
                world.Land(new ArcLaserLanding(arc, touch.Target, laser, muzzle.ToVector3D(), touch.Entry.Point, touch.Entry.Normal, touch.Doses));
            }

            world.Recoil(arc, muzzle, mark.Place, profile.RecoilSpeed);
            _nextAt += ++_fired < _marks.Count ? volley.ShotGapSeconds : laser.BeamSeconds;
        }
    }

    // Where it fires at a target that gets away from it across its line of fire; null for one that does not.
    private static Double3? Behind(Mark mark, Double3 muzzle)
    {
        Double3 line = (mark.Place - muzzle).Normalized();
        double across = (mark.Velocity - (line * Double3.Dot(mark.Velocity, line))).Length();
        if (!mark.Seen || across < (mark.Slides ? FastSlideSpeed : FastSpeed))
        {
            return null;
        }

        Double3 place = mark.Place - (mark.Velocity.Normalized() * Math.Min(mark.Velocity.Length() * BehindSeconds, MostBehind));
        return mark.Slides ? place with { Z = place.Z + SlideRise } : place;
    }

    private Double3 Middle(Vector3D feet) => Double3.From(feet with { Z = feet.Z + body.MiddleHeight });

    // One of its targets: where it fires at it, how it moves there, and whether and until when it takes it to be seen.
    private sealed class Mark(ulong target, Double3 place)
    {
        public ulong Target { get; } = target;

        public Double3 Place { get; set; } = place;

        public Double3 Velocity { get; set; }

        public bool Slides { get; set; }

        public bool Seen { get; set; } = true;

        public double LooksAt { get; set; }
    }
}
