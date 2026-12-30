using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// An ARC's flamethrower state machine, timed by the raid clock and updated once per distinct time. Like a gun
/// (<see cref="ArcFireControl"/>) it starts on a target it sees, a random delay after entering combat, winds up, runs an
/// activation pattern and winds down; losing its target or its weapon cuts the pattern short and its death stops it at
/// once. Each activation is a flame: it burns until shortly before the next one, and the last of a pattern for the
/// flamethrower's full duration, in the pattern's end state. The first pattern after entering combat is the longest one, the
/// others the shortest. Clients follow the states from its <see cref="ArcFireLog"/> and the flame from
/// <see cref="FlameId"/>.
/// </summary>
internal sealed class ArcFlameControl
{
    // Shortest a flame burns, in seconds.
    private const double MinFlameSeconds = 0.25;

    // How long a flame that ends out of range burns at least, and how long its target must be out of range first (seconds; the game's own).
    private const double MinCancelSeconds = 0.5;
    private const double OutOfRangeSeconds = 0.1;

    private readonly ArcFlamethrower _states;
    private readonly ArcFireLog _log;
    private readonly double _worldStart;
    private readonly byte _capability;
    private double _lastUpdate = double.NegativeInfinity;
    private byte _sequence;
    private double _phaseAt;
    private double? _combatSince;
    private bool _ranInCombat;
    private double _nextStartAt;
    private int _pattern;
    private bool _entered;
    private IReadOnlyList<double>? _delays;
    private ProceduralActivationCall? _activation;
    private double _startedAt;
    private double _distance;
    private int _shot;
    private double _lastShotAt;
    private bool _waitDue;
    private int _reached;
    private bool _reachedNow;
    private int _flames;
    private double _flameEndsAt;
    private double _inRangeAt;
    private double _seenAt;
    private Vector3D _startLocation;

    // The state it winds down in: the cool-down, or the interrupted state.
    private CapabilityStatePath _winding = new([]);

    /// <summary>A control for an ARC's flamethrower.</summary>
    /// <param name="flame">The flamethrower (game data).</param>
    /// <param name="states">Its states.</param>
    /// <param name="profile">The ARC's flame profile.</param>
    /// <param name="log">The ARC's fire log, which it appends to.</param>
    /// <param name="worldStart">Raid clock at the start of the raid's world time, which the aim stamp counts from.</param>
    /// <param name="seed">Seed of its delays and patterns.</param>
    public ArcFlameControl(ArcFlame flame, ArcFlamethrower states, ArcFlameProfile profile, ArcFireLog log, double worldStart, int seed)
    {
        Flame = flame;
        _states = states;
        Profile = profile;
        _log = log;
        _worldStart = worldStart;
        _capability = checked((byte)flame.CapabilityId);
        Random = new Random(seed);
    }

    /// <summary>The flamethrower.</summary>
    public ArcFlame Flame { get; }

    /// <summary>The ARC's flame profile.</summary>
    public ArcFlameProfile Profile { get; }

    /// <summary>Its random numbers.</summary>
    public Random Random { get; }

    /// <summary>Where it is in its cycle.</summary>
    public ArcFirePhase Phase { get; private set; }

    /// <summary>The target of the running pattern, 0 while idle.</summary>
    public ulong Target { get; private set; }

    /// <summary>Whether the running pattern was made by the operator.</summary>
    public bool Forced { get; private set; }

    /// <summary>The operator's hold that a forced pattern puts on the ARC, and the hold it replaced; null when none.</summary>
    public (ArcForcedAlertness Hold, ArcForcedAlertness? Previous)? Hold { get; set; }

    /// <summary>Whether the operator asked for a pattern that has not started yet.</summary>
    public bool ForcePending { get; set; }

    /// <summary>Whether it would start now, if its ARC were steady.</summary>
    public bool Ready { get; private set; }

    /// <summary>The number of the flame burning now, counted from 1 over the ARC's life; 0 while none burns.</summary>
    public int FlameId { get; private set; }

    /// <summary>Raid clock at the start of the flame burning now.</summary>
    public double FlameStartedAt { get; private set; }

    /// <summary>The aim's time stamp: raid world time at its latest change, in the profile's steps.</summary>
    public int Stamp { get; private set; }

    /// <summary>Moves the state machine on to a time; a time not after the previous update changes nothing.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="situation">The ARC and its target now.</param>
    /// <param name="distance">Distance to where it knows its target to be, in centimetres.</param>
    /// <returns>How the pattern went when it ended at this update, else null.</returns>
    public ArcPatternSummary? Update(double now, ArcFireSituation situation, double distance)
    {
        if (!(now > _lastUpdate))
        {
            return null;
        }

        _lastUpdate = now;
        TrackCombat(now, situation);
        if (Phase != ArcFirePhase.Idle && situation.Dead)
        {
            return Halt(now);
        }

        if (!Flame.EndsOutOfRange || !(distance > Flame.Range))
        {
            _inRangeAt = now;
        }

        if (situation.TargetVisible)
        {
            _seenAt = now;
        }

        if (FlameId != 0 && (now >= _flameEndsAt || (now - FlameStartedAt >= MinCancelSeconds && now - _inRangeAt > OutOfRangeSeconds)))
        {
            Extinguish();
        }

        if (Phase is ArcFirePhase.Starting or ArcFirePhase.WindingUp or ArcFirePhase.Firing or ArcFirePhase.PatternEnded && Interruption(now, situation) is { } interruption)
        {
            return Interrupt(now, interruption);
        }

        TurretStates states = _states.Patterns[_pattern].States;
        switch (Phase)
        {
            case ArcFirePhase.Idle:
                TryStart(now, situation, distance);
                return null;
            case ArcFirePhase.Starting:
                CapabilityStatePath? entry = _entered ? null : _states.Patterns[_pattern].Entry;
                States(now, State(entry ?? states.Windup));
                Phase = entry is null ? ArcFirePhase.WindingUp : ArcFirePhase.Starting;
                _entered = true;
                return null;
            case ArcFirePhase.WindingUp:
                WindUp(now, states);
                return null;
            case ArcFirePhase.Firing:
                Fire(now, states);
                return null;
            case ArcFirePhase.PatternEnded:
                // The last flame burns out in this state.
                if (FlameId != 0)
                {
                    return null;
                }

                States(now, State(states.Cooldown));
                (Phase, _phaseAt, _winding) = (ArcFirePhase.CoolingDown, now, states.Cooldown);
                return Summary(now, null);
            default:
                if (now - _phaseAt >= Flame.WindDownSeconds + Profile.WindDownExtraSeconds)
                {
                    Stop(now, _winding);
                }

                return null;
        }
    }

    /// <summary>Counts the flame burning now as one that reached a player.</summary>
    public void Reached()
    {
        _reached += _reachedNow ? 0 : 1;
        _reachedNow = true;
    }

    /// <summary>Forgets the running pattern without telling clients (the ARC is gone).</summary>
    public void Abandon()
    {
        Extinguish();
        (Phase, Target, Forced, ForcePending) = (ArcFirePhase.Idle, 0, false, false);
    }

    // Entering combat sets the first start a random delay later; leaving it forgets that.
    private void TrackCombat(double now, ArcFireSituation situation)
    {
        if (situation.Alertness != ArcAiState.Combat)
        {
            (_combatSince, _ranInCombat) = (null, false);
            return;
        }

        if (_combatSince is not null)
        {
            return;
        }

        _combatSince = now;
        _nextStartAt = Math.Max(_nextStartAt, now + Between(Profile.FirstDelayMinSeconds, Profile.FirstDelayMaxSeconds));
    }

    private void TryStart(double now, ArcFireSituation situation, double distance)
    {
        bool forced = ForcePending;
        (ForcePending, Ready) = (false, false);
        if (!situation.Armed || situation.Target == 0 || situation.Alertness != ArcAiState.Combat || situation.TargetFeet is not { } feet)
        {
            return;
        }

        if (!forced)
        {
            if (now < _nextStartAt || (Profile.SightRequired && !situation.TargetVisible) || distance > Profile.MaxDistance)
            {
                return;
            }

            Ready = !situation.Steady;
            if (Ready)
            {
                return;
            }
        }

        _pattern = _ranInCombat ? 0 : Math.Max(Math.Min(_states.Patterns.Count, Flame.Patterns.Count) - 1, 0);
        (Target, Forced, Phase, _startedAt, _distance, _ranInCombat, _entered) = (situation.Target, forced, ArcFirePhase.Starting, now, distance, true, false);
        (_delays, _activation, _shot, _reached, _waitDue, _reachedNow) = (null, null, 0, 0, false, false);
        _phaseAt = now;
        _startLocation = feet with { Z = feet.Z + Profile.AimHeight };
        Restamp(now);
        Events(now, Event(CapabilityEventType.Start, Target));
    }

    private void WindUp(double now, TurretStates states)
    {
        if (now - _phaseAt < Flame.WindUpSeconds + Profile.WindUpExtraSeconds)
        {
            return;
        }

        if (Flame.Patterns.Count == 0)
        {
            // A single flame, right away.
            _delays = [0];
            Restamp(now);
            States(now, State(states.Ready));
            (Phase, _lastShotAt) = (ArcFirePhase.Firing, now);
            return;
        }

        ArcActivationPattern pattern = Flame.Patterns[_pattern];
        ProceduralActivation activation = ProceduralActivation.Pick(Random);
        _delays = ProceduralPattern.Generate(pattern, activation).Delays;
        _activation = new ProceduralActivationCall(_capability, activation.CalculationData, activation.Seed);
        Restamp(now);
        States(now, State(states.Ready));
        (Phase, _lastShotAt) = (ArcFirePhase.Firing, now);
    }

    // Each update: the wait after the previous flame's start, then the next flame once its delay has passed; after the last
    // one's wait, the pattern's end.
    private void Fire(double now, TurretStates states)
    {
        IReadOnlyList<double> delays = _delays!;
        if (_waitDue)
        {
            States(now, State(states.Wait));
            _waitDue = false;
            return;
        }

        if (_shot >= delays.Count)
        {
            States(now, State(states.PatternEnd));
            Phase = ArcFirePhase.PatternEnded;
            return;
        }

        if (!(now - _lastShotAt > delays[_shot]))
        {
            return;
        }

        if (_shot == 0 && _activation is { } activation)
        {
            _log.Add(new ArcActivationMessage(now, activation));
        }

        States(now, State(states.Shot));
        (_shot, _lastShotAt, _waitDue) = (_shot + 1, now, true);
        Restamp(now);
        (FlameId, FlameStartedAt, _reachedNow) = (++_flames, now, false);
        _flameEndsAt = now + (_shot >= delays.Count
            ? Flame.DurationSeconds
            : Math.Max(delays[_shot] - Between(Flame.MinGapSeconds, Flame.MaxGapSeconds), MinFlameSeconds));
    }

    private string? Interruption(double now, ArcFireSituation situation)
    {
        if (!situation.Armed)
        {
            return "weapon";
        }

        if (situation.Alertness != ArcAiState.Combat || situation.Target != Target)
        {
            return "target";
        }

        return !Forced && Profile.SightLossSeconds is { } most && now - Math.Max(_seenAt, _startedAt) > most ? "sight" : null;
    }

    // The state it winds down in when cut short.
    private CapabilityStatePath CutShort()
    {
        FlamePatternStates pattern = _states.Patterns[_pattern];
        return Phase == ArcFirePhase.PatternEnded ? pattern.EndInterrupted ?? pattern.States.Cooldown : pattern.States.Interrupted;
    }

    // Cut short: the flame goes out, the reset event and the interrupted state (the cool-down once the pattern had ended),
    // then the wind-down.
    private ArcPatternSummary Interrupt(double now, string interruption)
    {
        Extinguish();
        _winding = CutShort();
        CapabilityEvent reset = Event(CapabilityEventType.Reset, 0);
        States(now, State(_winding));
        Events(now, reset);
        (Phase, _phaseAt) = (ArcFirePhase.WindingDown, now);
        return Summary(now, interruption);
    }

    // Its death stops it at once, whatever it was doing.
    private ArcPatternSummary? Halt(double now)
    {
        Extinguish();
        if (Phase is ArcFirePhase.CoolingDown or ArcFirePhase.WindingDown)
        {
            Stop(now, _winding);
            return null;
        }

        TurretStates states = _states.Patterns[_pattern].States;
        CapabilityEvent reset = Event(CapabilityEventType.Reset, 0);
        CapabilityStateChange interrupted = State(CutShort());
        CapabilityEvent stop = Event(CapabilityEventType.Stop, 0);
        States(now, interrupted, State(states.Idle));
        Events(now, reset, stop);
        ArcPatternSummary summary = Summary(now, "death");
        Idle(now);
        return summary;
    }

    // Wound down: the current state again with idle as one call, the stop event between them in sequence.
    private void Stop(double now, CapabilityStatePath current)
    {
        CapabilityStateChange state = State(current);
        CapabilityEvent stop = Event(CapabilityEventType.Stop, 0);
        States(now, state, State(_states.Patterns[_pattern].States.Idle));
        Events(now, stop);
        Idle(now);
    }

    private void Idle(double now)
    {
        (Phase, Target, Forced) = (ArcFirePhase.Idle, 0, false);
        _nextStartAt = now + Between(Profile.ReengageMinSeconds, Profile.ReengageMaxSeconds);
    }

    private void Extinguish() => FlameId = 0;

    private double Between(double min, double max) => min + ((max - min) * Random.NextDouble());

    private ArcPatternSummary Summary(double now, string? interruption) =>
        new(Target, _distance, Forced, _startedAt, now, _delays?.Count, _shot, _reached, interruption);

    private void Restamp(double now) => Stamp = (int)Math.Clamp(Math.Floor(Profile.AimStampPerSecond * (now - _worldStart)), 0, int.MaxValue);

    private CapabilityStateChange State(CapabilityStatePath state) => new(_capability, state, _sequence++);

    private CapabilityEvent Event(CapabilityEventType type, ulong target) => new(type, target, _startLocation, _capability, _sequence++);

    private void States(double now, params CapabilityStateChange[] states) => _log.Add(new ArcCapabilityStatesMessage(now, states));

    private void Events(double now, params CapabilityEvent[] events)
    {
        foreach (CapabilityEvent element in events)
        {
            _log.Add(new ArcCapabilityEventMessage(now, element));
        }
    }
}
