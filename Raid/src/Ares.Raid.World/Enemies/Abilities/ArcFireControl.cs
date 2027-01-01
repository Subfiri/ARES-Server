using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>Where an ARC's weapon is in its cycle.</summary>
internal enum ArcFirePhase
{
    /// <summary>Not running: waiting for a target to start on.</summary>
    Idle,

    /// <summary>Started; it winds up on its next update.</summary>
    Starting,

    /// <summary>Winding up while the guns track the target.</summary>
    WindingUp,

    /// <summary>Ready and firing its pattern.</summary>
    Firing,

    /// <summary>The pattern ended; it cools down on its next update.</summary>
    PatternEnded,

    /// <summary>Cooling down after a full pattern.</summary>
    CoolingDown,

    /// <summary>Winding down after a cut-short pattern.</summary>
    WindingDown,
}

/// <summary>What an ARC's fire control knows of the ARC and its target at an update.</summary>
/// <param name="Armed">Whether it can fire: alive, not a wreck, its weapon intact enough.</param>
/// <param name="Dead">Whether it is a wreck.</param>
/// <param name="Alertness">Its alertness.</param>
/// <param name="Target">Its target's <see cref="ArcAiState.TargetComponentName"/> component, 0 for none.</param>
/// <param name="TargetVisible">Whether it saw its target at its latest look.</param>
/// <param name="TargetFeet">Where it knows its target's feet to be, null when it knows of no location.</param>
/// <param name="Steady">Whether it is steady enough to start (not knocked about by a hit).</param>
internal readonly record struct ArcFireSituation(bool Armed, bool Dead, int Alertness, ulong Target, bool TargetVisible, Vector3D? TargetFeet, bool Steady)
{
    /// <summary>Whether its gun can fire at its target from where it is (see <see cref="ArcGround.HoldsFire"/>); while it cannot, a burst waits.</summary>
    public bool Points { get; init; } = true;

    /// <summary>Whether something else the ARC does is in its way (<see cref="ArcSituation.Held"/>): no pattern starts meanwhile, and one that runs goes on.</summary>
    public bool Held { get; init; }

    /// <summary>For an ARC that chooses its attacks among its moves, whether it chose this one; null for one whose patterns start when they are due.</summary>
    public bool? Chosen { get; init; }
}

/// <summary>How an ARC aims and fires, which its fire control asks for at the moments it decides.</summary>
internal interface IArcGunner
{
    /// <summary>Where the ARC aims at its target now (the target with lead), null when it cannot tell where the target is.</summary>
    /// <param name="target">The target.</param>
    /// <returns>The aim point, in world centimetres.</returns>
    Vector3D? AimAt(ulong target);

    /// <summary>
    /// Where the ARC's guns point now while it fires: at its target with lead while it sees it (or the operator made it
    /// fire), else straight ahead where it looks.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <returns>The aim point, in world centimetres.</returns>
    Vector3D AimAhead(ulong target);

    /// <summary>Fires one bullet or missile toward an aim point.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="aimPoint">The aim point, in world centimetres.</param>
    /// <param name="target">The target.</param>
    /// <returns>The bullet (null for a missile, which clients see as an actor), and whether its path passes through the target.</returns>
    (ArcShotMessage? Shot, bool ReachesTarget) Fire(double now, Vector3D aimPoint, ulong target);

    /// <summary>Distance from the ARC to a location, in centimetres.</summary>
    /// <param name="location">The location.</param>
    /// <returns>The distance.</returns>
    double DistanceTo(Vector3D location);

    /// <summary>Whether the ARC's weapon has a way to the target. Only a mortar looks for one before it starts.</summary>
    /// <param name="target">The target.</param>
    /// <returns>Whether it has.</returns>
    bool Reaches(ulong target);

    /// <summary>How many targets the ARC has: the one it fires at, and every other player it sees.</summary>
    /// <param name="target">The one it fires at.</param>
    /// <returns>The number, at least 1.</returns>
    int CountTargets(ulong target);
}

/// <summary>How a pattern went, once its firing is over.</summary>
/// <param name="Target">The target.</param>
/// <param name="Distance">Distance to the target when it started, in centimetres.</param>
/// <param name="Forced">Whether the operator made it fire.</param>
/// <param name="StartedAt">Raid clock at its start.</param>
/// <param name="EndedAt">Raid clock when its firing ended.</param>
/// <param name="Planned">Shots of the pattern, null when it was cut short before it was ready.</param>
/// <param name="Shots">Shots fired.</param>
/// <param name="ReachedTarget">Shots whose path passed through the target.</param>
/// <param name="Interruption">What cut it short, null for a full pattern.</param>
public readonly record struct ArcPatternSummary(ulong Target, double Distance, bool Forced, double StartedAt, double EndedAt, int? Planned, int Shots, int ReachedTarget,
    string? Interruption);

/// <summary>
/// An ARC's weapon state machine, timed by the raid clock and updated once per distinct time. In combat with a target it
/// sees, a random delay after entering combat, it starts: the start event (target and its location), then winding up on
/// its next update while the guns track the target. Once wound up it locks its aim on the target (with lead) and turns
/// ready; then it fires its single shot, or sends the procedural activation with its first shot and fires that pattern, each shot a shot state and a
/// bullet (aimed anew at each shot when its profile tracks in bursts: at the target while seen, else ahead where it looks),
/// followed by a wait state on the next update, and each shot once more than its delay has passed since the
/// previous one. After the last wait the pattern ends, and it cools down on the next update; wound down, it stops and
/// turns idle. Losing the target, its weapon or (by its profile) sight of the target cuts the pattern short: the
/// interrupted state with a reset event, then the same wind-down. A looping weapon (<see cref="TurretStates.Loops"/>) neither
/// cools nor winds down: it fires one pattern after the other until something cuts it short, which stops it at once. So
/// does a weapon that <see cref="TurretStates.StopsWhenCut"/>, whose clients also get the state it was in once more. Its
/// death stops it at once. Everything clients are told
/// goes to its <see cref="ArcFireLog"/> in send order: per update, the activation, then the state changes as one call,
/// then the events as one call, then the bullet. State changes and events share the ARC's one sequence, assigned in the order the
/// state machine makes them.
/// </summary>
internal sealed class ArcFireControl
{
    // Seconds until a weapon that found no way to its target looks for one again.
    private const double NoWaySeconds = 0.5;

    // An update this little before a shot of a burst is due counts, in seconds.
    private const double TimeTolerance = 0.005;

    private readonly ArcFireLog _log;
    private readonly ArcCapabilitySequence _sequence;
    private readonly double _worldStart;
    private readonly byte _capability;

    // How it fires by the distance to its target, the nearest first; most weapons have the one way.
    private readonly Mode[] _modes;

    // How it fires with many targets, for a weapon that tells them apart.
    private readonly Mode? _crowded;
    private Mode _mode;
    private double _lastUpdate = double.NegativeInfinity;
    private double _phaseAt;
    private double? _combatSince;
    private double _nextStartAt;
    private double? _sightLostAt;

    // Since when its gun cannot fire at its target from where it is.
    private double? _offAt;
    private IReadOnlyList<double>? _delays;
    private ProceduralActivationCall? _activation;
    private double _startedAt;
    private double _lastShotAt;
    private bool _waitDue;
    private int _reached;
    private double _distance;

    /// <summary>A fire control for an ARC's weapon.</summary>
    /// <param name="weapon">The weapon (game data).</param>
    /// <param name="states">The states of the weapon's state machine.</param>
    /// <param name="profile">The ARC's shooting profile.</param>
    /// <param name="sequence">The ARC's sequence, which its other abilities number from too.</param>
    /// <param name="log">The ARC's fire log, which it appends to.</param>
    /// <param name="worldStart">Raid clock at the start of the raid's world time, which the aim stamp counts from.</param>
    /// <param name="seed">Seed of its delays, patterns and spread.</param>
    public ArcFireControl(ArcWeapon weapon, TurretStates states, ArcShootingProfile profile, ArcCapabilitySequence sequence, ArcFireLog log, double worldStart, int seed)
    {
        IReadOnlyList<ArcRangeMode> nearer = weapon.Nearer ?? [];
        if (nearer.Count != states.Nearer.Count)
        {
            throw new ArgumentException($"{weapon.StateMachineClass} fires in {nearer.Count + 1} ways by distance, but has the states of {states.Nearer.Count + 1}", nameof(states));
        }

        _modes =
        [
            .. nearer.Select((mode, index) => new Mode(mode.Within, states.Nearer[index], mode.WindUpSeconds, mode.WindDownSeconds, mode.Pattern)),
            new Mode(double.PositiveInfinity, states, weapon.WindUpSeconds, weapon.WindDownSeconds, weapon.Pattern),
        ];
        _crowded = (weapon.Crowded, states.Crowded) switch
        {
            ({ } mode, { } own) => new Mode(double.PositiveInfinity, own, mode.WindUpSeconds, mode.WindDownSeconds, mode.Pattern),
            (null, null) => null,
            _ => throw new ArgumentException($"{weapon.StateMachineClass} has either a way to fire with many targets or the states of one, not both", nameof(states)),
        };
        _mode = _modes[^1];
        Weapon = weapon;
        Profile = profile;
        _sequence = sequence;
        _log = log;
        _worldStart = worldStart;
        _capability = checked((byte)weapon.CapabilityId);
        Random = new Random(seed);
    }

    /// <summary>The weapon.</summary>
    public ArcWeapon Weapon { get; }

    /// <summary>The ARC's shooting profile.</summary>
    public ArcShootingProfile Profile { get; }

    /// <summary>Its random numbers: delays, patterns and spread.</summary>
    public Random Random { get; }

    /// <summary>Where it is in its cycle.</summary>
    public ArcFirePhase Phase { get; private set; }

    /// <summary>The target of the running pattern, 0 while idle.</summary>
    public ulong Target { get; private set; }

    /// <summary>How many shots of the running pattern were fired.</summary>
    public int Shots { get; private set; }

    /// <summary>Whether the running pattern was made by the operator.</summary>
    public bool Forced { get; private set; }

    /// <summary>The operator's hold that a forced pattern puts on the ARC, and the hold it replaced; null when none.</summary>
    public (ArcForcedAlertness Hold, ArcForcedAlertness? Previous)? Hold { get; set; }

    /// <summary>Whether the operator asked for a pattern that has not started yet.</summary>
    public bool ForcePending { get; set; }

    /// <summary>
    /// Whether it keeps its place to fire at its target again (<see cref="ArcShootingProfile.HoldsPosition"/>): from its first
    /// pattern on, until it cannot from there.
    /// </summary>
    public bool HoldsPosition { get; private set; }

    /// <summary>Whether it is on its way to its next shot, and its gun is to point where that goes.</summary>
    public bool Aims => Phase is ArcFirePhase.Starting or ArcFirePhase.WindingUp or ArcFirePhase.Firing;

    /// <summary>Where its start event put the target (the aim height above its feet).</summary>
    private Vector3D StartLocation { get; set; }

    /// <summary>The guns' aim point: the latest locked one or shot's (when it tracks in bursts), zero before the first lock.</summary>
    public Vector3D AimPoint { get; private set; }

    /// <summary>Whether the guns hold their aim point (from ready to the stop) rather than track the target.</summary>
    public bool Locked { get; private set; }

    /// <summary>The aim's time stamp: raid world time at its latest change, in the profile's steps.</summary>
    public int Stamp { get; private set; }

    /// <summary>Moves the state machine on to a time; a time not after the previous update changes nothing.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="situation">The ARC and its target now.</param>
    /// <param name="gunner">Aims and fires for it.</param>
    /// <returns>How the pattern went when its firing ended at this update, else null.</returns>
    public ArcPatternSummary? Update(double now, ArcFireSituation situation, IArcGunner gunner)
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

        _sightLostAt = situation.TargetVisible ? null : _sightLostAt ?? now;
        _offAt = situation.Points ? null : _offAt ?? now;
        switch (Phase)
        {
            case ArcFirePhase.Idle:
                HoldsPosition = HoldsPosition && Stays(now, situation, gunner);
                if (!situation.Held)
                {
                    TryStart(now, situation, gunner);
                }

                return null;
            case ArcFirePhase.Starting:
                if (Interruption(now, situation, Profile.InterruptOnSightLossInWindUp) is { } early)
                {
                    return Interrupt(now, early);
                }

                States(now, State(_mode.States.Windup));
                Phase = ArcFirePhase.WindingUp;
                return null;
            case ArcFirePhase.WindingUp:
                return WindUp(now, situation, gunner);
            case ArcFirePhase.Firing:
                return Fire(now, situation, gunner);
            case ArcFirePhase.PatternEnded when _mode.States.Loops:
                // The operator asked for one pattern.
                if (!Forced && situation is { Held: false, Chosen: null } && Interruption(now, situation, Profile.InterruptOnSightLossInBurst) is null)
                {
                    (_startedAt, _reached) = (now, 0);
                    LoadPattern(now);
                }
                else
                {
                    Stop(now, _mode.States.PatternEnd);
                }

                return null;
            case ArcFirePhase.PatternEnded:
                States(now, State(_mode.States.Cooldown));
                (Phase, _phaseAt) = (ArcFirePhase.CoolingDown, now);
                return null;
            default:
                if (now - _phaseAt >= _mode.WindDownSeconds + Profile.WindDownExtraSeconds)
                {
                    Stop(now, Phase == ArcFirePhase.CoolingDown ? _mode.States.Cooldown : _mode.States.Interrupted);
                }

                return null;
        }
    }

    /// <summary>Forgets the running pattern without telling clients (the ARC is gone).</summary>
    public void Abandon()
    {
        Phase = ArcFirePhase.Idle;
        Target = 0;
        Forced = false;
        ForcePending = false;
        HoldsPosition = false;
    }

    // Entering combat sets the first start a random delay later; leaving it forgets that.
    private void TrackCombat(double now, ArcFireSituation situation)
    {
        if (situation.Alertness != ArcAiState.Combat)
        {
            _combatSince = null;
            return;
        }

        if (_combatSince is not null)
        {
            return;
        }

        _combatSince = now;
        double delay = Profile.FirstDelayMinSeconds + ((Profile.FirstDelayMaxSeconds - Profile.FirstDelayMinSeconds) * Random.NextDouble());
        _nextStartAt = Math.Max(_nextStartAt, now + delay);
    }

    private void TryStart(double now, ArcFireSituation situation, IArcGunner gunner)
    {
        bool forced = ForcePending;
        ForcePending = false;
        if (!situation.Armed || situation.Target == 0 || situation.Alertness != ArcAiState.Combat || situation.TargetFeet is not { } feet)
        {
            return;
        }

        double distance = gunner.DistanceTo(feet);
        bool due = situation.Chosen ?? (now >= _nextStartAt && (situation.TargetVisible || !Profile.SightRequired) && distance <= Profile.MaxDistance && distance >= Profile.MinDistance);
        if (!forced && !(due && situation is { Steady: true, Points: true }))
        {
            return;
        }

        if (!gunner.Reaches(situation.Target))
        {
            _nextStartAt = Math.Max(_nextStartAt, now + NoWaySeconds);
            HoldsPosition = false;
            return;
        }

        (Target, Forced, Locked, Phase, _phaseAt, _startedAt) = (situation.Target, forced, false, ArcFirePhase.Starting, now, now);
        (_delays, _activation, Shots, _reached, _waitDue, _sightLostAt) = (null, null, 0, 0, false, null);
        _distance = distance;
        HoldsPosition = Profile.HoldsPosition && situation.Chosen is null;
        _mode = _crowded is not null && gunner.CountTargets(Target) >= Weapon.Crowded!.Targets ? _crowded : Array.Find(_modes, mode => distance <= mode.Within)!;
        StartLocation = feet with { Z = feet.Z + Profile.AimHeight };
        Restamp(now);
        Events(now, Event(CapabilityEventType.Start, Target, StartLocation));
    }

    // Whether it could go on firing from where it is: one too near is no reason to move, a gun that something keeps off its target is.
    private bool Stays(double now, ArcFireSituation situation, IArcGunner gunner) =>
        situation is { Armed: true, Alertness: ArcAiState.Combat, Target: not 0, TargetFeet: { } feet } && gunner.DistanceTo(feet) <= Profile.MaxDistance
        && !(_sightLostAt is { } lost && now - lost >= Profile.SightLossGraceSeconds) && !StaysOff(now);

    // Whether its gun could not fire at its target for longer than the grace time.
    private bool StaysOff(double now) => _offAt is { } off && now - off >= Profile.SightLossGraceSeconds;

    // Wound up: the aim locks on the target with lead and it turns ready, drawing its pattern (a single shot comes at once).
    private ArcPatternSummary? WindUp(double now, ArcFireSituation situation, IArcGunner gunner)
    {
        if (Interruption(now, situation, Profile.InterruptOnSightLossInWindUp) is { } interruption)
        {
            return Interrupt(now, interruption);
        }

        if (now - _phaseAt < _mode.WindUpSeconds + Profile.WindUpExtraSeconds)
        {
            return null;
        }

        if (gunner.AimAt(Target) is not { } aim)
        {
            return Interrupt(now, "target");
        }

        if (Weapon.LockBeforeActivation)
        {
            (AimPoint, Locked) = (aim, true);
        }

        Restamp(now);
        States(now, State(_mode.States.Ready));
        LoadPattern(now);
        return null;
    }

    // Draws the pattern it fires next and starts on it. The first shot of any but a procedural one comes at once.
    private void LoadPattern(double now)
    {
        ArcActivationPattern pattern = _mode.Pattern;
        switch (pattern.Kind)
        {
            case ArcActivationPatternKind.Procedural:
                ProceduralActivation activation = ProceduralActivation.Pick(Random);
                _delays = ProceduralPattern.Generate(pattern, activation).Delays;
                _activation = new ProceduralActivationCall(_capability, activation.CalculationData, activation.Seed);
                break;
            case ArcActivationPatternKind.Burst:
                // A shot comes at the first update after its delay, so that is a little shorter for the shots not to come late.
                _delays = [0, .. Enumerable.Repeat(pattern.TimeBetweenActivations - TimeTolerance, pattern.NumberOfActivations - 1)];
                break;
            default:
                _delays = [0];
                break;
        }

        (Phase, Shots, _waitDue, _lastShotAt) = (ArcFirePhase.Firing, 0, false, now);
    }

    // Each update: the wait after the previous shot, then the next shot once its delay has passed; after the last shot's
    // wait, the pattern's end on the next update.
    private ArcPatternSummary? Fire(double now, ArcFireSituation situation, IArcGunner gunner)
    {
        if (Interruption(now, situation, Profile.InterruptOnSightLossInBurst) is { } interruption)
        {
            return Interrupt(now, interruption);
        }

        IReadOnlyList<double> delays = _delays!;
        List<CapabilityStateChange> states = [];
        if (_waitDue)
        {
            states.Add(State(_mode.States.Wait));
            _waitDue = false;
        }
        else if (Shots >= delays.Count)
        {
            States(now, State(_mode.States.PatternEnd));
            Phase = ArcFirePhase.PatternEnded;
            return Summary(now, null);
        }

        if (Shots >= delays.Count || !(now - _lastShotAt > delays[Shots]) || !situation.Points)
        {
            States(now, [.. states]);
            return null;
        }

        if (Shots == 0 && _activation is { } activation)
        {
            _log.Add(new ArcActivationMessage(now, activation));
        }

        if (Profile.TrackInBurst)
        {
            AimPoint = gunner.AimAhead(Target);
        }
        else if (!Locked)
        {
            AimPoint = gunner.AimAt(Target) ?? AimPoint;
        }

        states.Add(State(_mode.States.Shot));
        States(now, [.. states]);
        (ArcShotMessage? shot, bool reaches) = gunner.Fire(now, AimPoint, Target);
        if (shot is not null)
        {
            _log.Add(shot);
        }

        _reached += reaches ? 1 : 0;
        (Shots, _lastShotAt, _waitDue) = (Shots + 1, now, true);
        Restamp(now);
        return null;
    }

    // What cuts the running pattern short now: its weapon broken, the target lost, or (when the phase's rule says so and the
    // operator did not force it) the target out of sight past the grace time.
    private string? Interruption(double now, ArcFireSituation situation, bool onSightLoss)
    {
        if (!situation.Armed)
        {
            return "weapon";
        }

        if (situation.Alertness != ArcAiState.Combat || situation.Target != Target)
        {
            return "target";
        }

        if (StaysOff(now))
        {
            return "aim";
        }

        return onSightLoss && !Forced && _sightLostAt is { } lost && now - lost >= Profile.SightLossGraceSeconds ? "sight" : null;
    }

    // Cut short: the reset event and the interrupted state, then the wind-down. Some weapons stop at once.
    private ArcPatternSummary Interrupt(double now, string interruption)
    {
        // What keeps its gun off its target here would only cut the next pattern short too.
        HoldsPosition = HoldsPosition && !StaysOff(now);
        if (_mode.States.Loops)
        {
            ArcPatternSummary cut = Summary(now, interruption);
            Events(now, Event(CapabilityEventType.Reset, 0, StartLocation), Event(CapabilityEventType.Stop, 0, StartLocation));
            Idle(now);
            return cut;
        }

        CapabilityEvent reset = Event(CapabilityEventType.Reset, 0, StartLocation);
        if (_mode.States.StopsWhenCut)
        {
            ArcPatternSummary cut = Summary(now, interruption);

            // Right after the start it is in no state yet.
            if (Phase != ArcFirePhase.Starting)
            {
                States(now, State(Current));
            }

            Events(now, reset, Event(CapabilityEventType.Stop, 0, StartLocation));
            Idle(now);
            return cut;
        }

        States(now, State(_mode.States.Interrupted));
        Events(now, reset);
        (Phase, _phaseAt) = (ArcFirePhase.WindingDown, now);
        return Summary(now, interruption);
    }

    // Its death stops it at once: a pattern still firing is cut short and stopped in the same update.
    private ArcPatternSummary? Halt(double now)
    {
        if (Phase is ArcFirePhase.Starting or ArcFirePhase.WindingUp or ArcFirePhase.Firing)
        {
            if (_mode.States.Loops || _mode.States.StopsWhenCut)
            {
                return Interrupt(now, "death");
            }

            CapabilityEvent reset = Event(CapabilityEventType.Reset, 0, StartLocation);
            CapabilityStateChange interrupted = State(_mode.States.Interrupted);
            CapabilityEvent stop = Event(CapabilityEventType.Stop, 0, StartLocation);
            States(now, interrupted, State(_mode.States.Idle));
            Events(now, reset, stop);
            Idle(now);
            return Summary(now, "death");
        }

        Stop(now, Phase == ArcFirePhase.WindingDown ? _mode.States.Interrupted : _mode.States.Cooldown);
        return null;
    }

    // Wound down: the current state again with idle as one call, the stop event between them in sequence.
    // A looping weapon has no such states: it only says that it stopped.
    private void Stop(double now, CapabilityStatePath current)
    {
        if (_mode.States.Loops)
        {
            Events(now, Event(CapabilityEventType.Stop, 0, StartLocation));
            Idle(now);
            return;
        }

        CapabilityStateChange state = State(current);
        CapabilityEvent stop = Event(CapabilityEventType.Stop, 0, StartLocation);
        States(now, state, State(_mode.States.Idle));
        Events(now, stop);
        Idle(now);
    }

    // The state of a running pattern that something cuts short.
    private CapabilityStatePath Current => Phase != ArcFirePhase.Firing ? _mode.States.Windup
        : Shots == 0 ? _mode.States.Ready
        : _waitDue ? _mode.States.Shot
        : _mode.States.Wait;

    private void Idle(double now)
    {
        (Phase, Target, Forced) = (ArcFirePhase.Idle, 0, false);
        _nextStartAt = now + Profile.ReengageSeconds;
    }

    private ArcPatternSummary Summary(double now, string? interruption) =>
        new(Target, _distance, Forced, _startedAt, now, _delays?.Count, Shots, _reached, interruption);

    // Never ahead of the raid's clock, not even by a part of a step.
    private void Restamp(double now) => Stamp = (int)Math.Clamp(Math.Floor(Profile.AimStampPerSecond * (now - _worldStart)), 0, int.MaxValue);

    private CapabilityStateChange State(CapabilityStatePath state) => new(_capability, state, _sequence.Next());

    private CapabilityEvent Event(CapabilityEventType type, ulong target, Vector3D location) => new(type, target, location, _capability, _sequence.Next());

    private void States(double now, params CapabilityStateChange[] states)
    {
        if (states.Length > 0)
        {
            _log.Add(new ArcCapabilityStatesMessage(now, states));
        }
    }

    private void Events(double now, params CapabilityEvent[] events)
    {
        foreach (CapabilityEvent element in events)
        {
            _log.Add(new ArcCapabilityEventMessage(now, element));
        }
    }

    // How it fires at a target up to a distance, in centimetres.
    private sealed record Mode(double Within, TurretStates States, double WindUpSeconds, double WindDownSeconds, ArcActivationPattern Pattern);
}
