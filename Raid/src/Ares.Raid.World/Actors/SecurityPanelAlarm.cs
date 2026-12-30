using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Actors;

/// <summary>Lifecycle state of a raid security panel.</summary>
public enum SecurityPanelPhase
{
    /// <summary>Standby and quiet; ready for breach attempt.</summary>
    Idle,

    /// <summary>Alarm is active following a failed breach.</summary>
    Alarming,

    /// <summary>Panel has been breached and unlocked; alarm stays silent.</summary>
    Unlocked,
}

/// <summary>Timing configuration for a <see cref="SecurityPanelAlarm"/>.</summary>
/// <param name="AlarmDurationSeconds">Seconds the alarm sounds after a failed breach before auto-silencing.</param>
/// <param name="ReinforcementCooldownSeconds">Minimum seconds between ARC reinforcement triggers.</param>
public sealed record SecurityPanelConfig(double AlarmDurationSeconds, double ReinforcementCooldownSeconds)
{
    /// <summary>Validates that alarm and cooldown durations are sensible.</summary>
    public void Validate()
    {
        if (!double.IsFinite(AlarmDurationSeconds) || AlarmDurationSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(AlarmDurationSeconds), AlarmDurationSeconds, "Alarm duration must be finite and positive.");
        }

        if (!double.IsFinite(ReinforcementCooldownSeconds) || ReinforcementCooldownSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ReinforcementCooldownSeconds), ReinforcementCooldownSeconds, "Reinforcement cooldown must be finite and non-negative.");
        }
    }
}

/// <summary>Immutable snapshot of a <see cref="SecurityPanelAlarm"/>.</summary>
public sealed record SecurityPanelState(
    int PanelId,
    Vector3D Location,
    SecurityPanelPhase Phase,
    bool AlarmActive,
    double? ResetAt,
    int ReinforcementTriggers);

/// <summary>
/// Manages alarm state, automatic reset timeout, and cooldown-guarded ARC reinforcement triggers
/// for a security panel after a failed breach attempt.
/// </summary>
public sealed class SecurityPanelAlarm
{
    private readonly SecurityPanelConfig _config;
    private double _nextReinforcementAt = double.NegativeInfinity;

    /// <summary>Creates a security panel alarm at <paramref name="location"/>.</summary>
    public SecurityPanelAlarm(int panelId, Vector3D location, SecurityPanelConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();

        PanelId = panelId;
        Location = location;
        _config = config;
        Phase = SecurityPanelPhase.Idle;
    }

    /// <summary>Identifier of this security panel.</summary>
    public int PanelId { get; }

    /// <summary>World location of the panel in centimetres.</summary>
    public Vector3D Location { get; }

    /// <summary>Current phase of the panel.</summary>
    public SecurityPanelPhase Phase { get; private set; }

    /// <summary>Whether the alarm is currently sounding.</summary>
    public bool AlarmActive { get; private set; }

    /// <summary>Raid world time when the alarm will automatically silence, or null when quiet.</summary>
    public double? ResetAt { get; private set; }

    /// <summary>Total number of reinforcement waves triggered by this panel.</summary>
    public int ReinforcementTriggers { get; private set; }

    /// <summary>
    /// Handles a failed breach attempt: starts or extends the alarm reset timer and invokes
    /// <paramref name="triggerReinforcements"/> if the reinforcement cooldown has elapsed.
    /// </summary>
    /// <returns>Whether the failed breach raised or refreshed the alarm.</returns>
    public bool OnFailedBreach(double now, Action<Vector3D, double> triggerReinforcements)
    {
        ArgumentNullException.ThrowIfNull(triggerReinforcements);
        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "Raid world time must be finite.");
        }

        if (!double.IsFinite(now) || Phase == SecurityPanelPhase.Unlocked)
        {
            return false;
        }

        Phase = SecurityPanelPhase.Alarming;
        AlarmActive = true;
        ResetAt = now + _config.AlarmDurationSeconds;

        if (now < _nextReinforcementAt)
        {
            return true;
        }

        ReinforcementTriggers++;
        _nextReinforcementAt = now + _config.ReinforcementCooldownSeconds;
        triggerReinforcements(Location, now);

        return true;
    }

    /// <summary>Advances the reset timer and silences the alarm once it times out.</summary>
    /// <returns>True when the alarm transitioned from active to silent.</returns>
    public bool Advance(double now)
    {
        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "Raid world time must be finite.");
        }

        if (Phase != SecurityPanelPhase.Alarming || ResetAt is not { } resetAt || now < resetAt)
        {
            return false;
        }

        Silence(SecurityPanelPhase.Idle);
        return true;
    }

    /// <summary>Manually resets the panel and silences any active alarm (no-op once unlocked).</summary>
    /// <returns>True when an active alarm was silenced.</returns>
    public bool Reset()
    {
        if (Phase != SecurityPanelPhase.Alarming)
        {
            return false;
        }

        Silence(SecurityPanelPhase.Idle);
        return true;
    }

    /// <summary>Marks the panel unlocked and silences any active alarm.</summary>
    public void Unlock() => Silence(SecurityPanelPhase.Unlocked);

    /// <summary>Returns an immutable state snapshot.</summary>
    public SecurityPanelState Snapshot() => new(PanelId, Location, Phase, AlarmActive, ResetAt, ReinforcementTriggers);

    private void Silence(SecurityPanelPhase nextPhase)
    {
        Phase = nextPhase;
        AlarmActive = false;
        ResetAt = null;
    }
}
