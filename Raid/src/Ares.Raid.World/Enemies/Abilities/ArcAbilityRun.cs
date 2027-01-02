using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>The numbers of the state changes and events one ARC's capabilities tell clients of, all in one sequence.</summary>
internal sealed class ArcCapabilitySequence
{
    private byte _next;

    /// <summary>The next number.</summary>
    public byte Next() => _next++;
}

/// <summary>Where a run of an ability is (<see cref="ArcAbilityRun"/>).</summary>
internal enum ArcAbilityPhase
{
    /// <summary>It does not run.</summary>
    Idle,

    /// <summary>Started; it winds up on its next update.</summary>
    Starting,

    /// <summary>Winding up, which is the warning.</summary>
    WindingUp,

    /// <summary>Wound up; the ability starts once it has waited, on its next update at the earliest.</summary>
    Ready,

    /// <summary>The ability started; whether it works is told on the next update.</summary>
    Active,

    /// <summary>Whether it works was told.</summary>
    Decided,

    /// <summary>The ability runs to its end.</summary>
    Ending,

    /// <summary>Winding down.</summary>
    WindingDown,
}

/// <summary>
/// The state machine of one capability of an ARC that runs an ability (<see cref="AbilityStates"/>), one state per update.
/// What clients are told goes to the ARC's <see cref="ArcFireLog"/>. The ability itself is its owner's: <see cref="Update"/>
/// says when it is to start, and is told when it is over.
/// </summary>
/// <param name="ability">The capability.</param>
/// <param name="windUpSeconds">Seconds it winds up.</param>
/// <param name="windDownSeconds">Seconds it winds down.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
/// <param name="readySeconds">Seconds it waits wound up before its ability starts.</param>
internal sealed class ArcAbilityRun(ArcAbility ability, double windUpSeconds, double windDownSeconds, ArcCapabilitySequence sequence, ArcFireLog log, double readySeconds = 0)
{
    // An update this little before a delay is over counts, so that a delay of whole updates never takes one more.
    private const double TimeTolerance = 0.005;

    private double _phaseAt;
    private Vector3D _location;

    // Where it is.
    private ArcAbilityPhase Phase { get; set; }

    /// <summary>
    /// Whether its state machine stays in <see cref="AbilityStates.Success"/> until the ability is over, not in
    /// <see cref="AbilityStates.Ending"/>, which it only passes through then.
    /// </summary>
    public bool StaysDecided { get; init; }

    /// <summary>Seconds it waits wound up before its ability starts; its owner may change that while it does not run or waits.</summary>
    public double ReadySeconds { get; set; } = readySeconds;

    /// <summary>Whether it is wound up and its ability starts on its next update, or once it has waited.</summary>
    public bool Primed => Phase == ArcAbilityPhase.Ready;

    /// <summary>Whether its ability started and is not over.</summary>
    public bool Acts => Phase is ArcAbilityPhase.Active or ArcAbilityPhase.Decided;

    /// <summary>Whether the ability works; its owner says so when it starts it.</summary>
    public bool Works { get; set; }

    /// <summary>The target it started on, 0 for none.</summary>
    public ulong Target { get; private set; }

    /// <summary>Whether it does not run.</summary>
    public bool Idle => Phase == ArcAbilityPhase.Idle;

    /// <summary>Whether it started and its ability has not.</summary>
    public bool Prepares => Phase is ArcAbilityPhase.Starting or ArcAbilityPhase.WindingUp or ArcAbilityPhase.Ready;

    /// <summary>Whether it runs and is not winding down.</summary>
    public bool Busy => Phase is not (ArcAbilityPhase.Idle or ArcAbilityPhase.WindingDown);

    /// <summary>Whether its ability is over and it winds down.</summary>
    public bool WindsDown => Phase == ArcAbilityPhase.WindingDown;

    /// <summary>Where it is as an attack whose parts work.</summary>
    public ArcAttackState Attack => Idle ? ArcAttackState.Ready : WindsDown ? ArcAttackState.Cools : ArcAttackState.Runs;

    /// <summary>Where a weapon is that fires with it.</summary>
    public ArcWeaponStage Stage => Phase switch
    {
        ArcAbilityPhase.Idle or ArcAbilityPhase.Starting => ArcWeaponStage.Idle,
        ArcAbilityPhase.WindingUp => ArcWeaponStage.WindingUp,
        ArcAbilityPhase.WindingDown => ArcWeaponStage.CoolingDown,
        _ => ArcWeaponStage.Firing,
    };

    /// <summary>Starts it.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="target">The target component, 0 for none.</param>
    /// <param name="location">Where the target is.</param>
    public void Start(double now, ulong target, Vector3D location)
    {
        (Phase, Target, _location, Works) = (ArcAbilityPhase.Starting, target, location, false);
        Tell(now, Event(CapabilityEventType.Start, target));
    }

    /// <summary>Moves it on by one state, where it is due.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="over">Whether its ability is over.</param>
    /// <returns>True at the one update at which its ability starts.</returns>
    public bool Update(double now, bool over)
    {
        switch (Phase)
        {
            case ArcAbilityPhase.Starting:
                Enter(now, ArcAbilityPhase.WindingUp, ability.States.WindUp);
                break;
            case ArcAbilityPhase.WindingUp when Passed(now, windUpSeconds):
                Enter(now, ArcAbilityPhase.Ready, ability.States.Ready);
                break;
            case ArcAbilityPhase.Ready when Due(now):
                Enter(now, ArcAbilityPhase.Active, ability.States.Active);
                return true;
            case ArcAbilityPhase.Active:
                Enter(now, ArcAbilityPhase.Decided, Works ? ability.States.Success : ability.States.Failure);
                break;
            case ArcAbilityPhase.Decided when over || !StaysDecided:
                Enter(now, ArcAbilityPhase.Ending, Works ? ability.States.Ending : ability.States.EndingFailed);
                break;
            case ArcAbilityPhase.Ending when over:
                Enter(now, ArcAbilityPhase.WindingDown, WindDown);
                break;
            case ArcAbilityPhase.WindingDown when Passed(now, windDownSeconds):
                Stop(now);
                break;
        }

        return false;
    }

    /// <summary>Whether it is wound up and has waited: its ability starts when it is moved on.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True when it starts now.</returns>
    public bool Due(double now) => Primed && Passed(now, ReadySeconds);

    /// <summary>Starts its ability once more, for one that runs several times in a row.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Repeat(double now) => Enter(now, ArcAbilityPhase.Active, ability.States.Active);

    /// <summary>Stops it at once, wherever it is.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Halt(double now)
    {
        if (!Idle)
        {
            Stop(now);
        }
    }

    private CapabilityStatePath WindDown => Works ? ability.States.WindDown : ability.States.WindDownFailed;

    // Wound down: the wind-down state again with idle as one message, the stop event between them in sequence.
    private void Stop(double now)
    {
        CapabilityStateChange last = State(WindDown);
        CapabilityEvent stop = Event(CapabilityEventType.Stop, 0);
        log.Add(new ArcCapabilityStatesMessage(now, [last, State(ability.States.Idle)]));
        Tell(now, stop);
        (Phase, Target) = (ArcAbilityPhase.Idle, 0);
    }

    private void Enter(double now, ArcAbilityPhase phase, CapabilityStatePath state)
    {
        (Phase, _phaseAt) = (phase, now);
        log.Add(new ArcCapabilityStatesMessage(now, [State(state)]));
    }

    private void Tell(double now, CapabilityEvent told) => log.Add(new ArcCapabilityEventMessage(now, told));

    private bool Passed(double now, double seconds) => now - _phaseAt >= seconds - TimeTolerance;

    private CapabilityStateChange State(CapabilityStatePath state) => new(ability.CapabilityId, state, sequence.Next());

    private CapabilityEvent Event(CapabilityEventType type, ulong target) => new(type, target, _location, ability.CapabilityId, sequence.Next());
}
