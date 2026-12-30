using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies;

/// <summary>Phase of a Vaporizer beam cycle.</summary>
public enum VaporizerBeamPhase
{
    /// <summary>Not active.</summary>
    Idle,

    /// <summary>Charging up before firing (telegraph warning window).</summary>
    Telegraphing,

    /// <summary>Actively sweeping between its start and end aim points.</summary>
    Sweeping,

    /// <summary>Interrupted before completing (for example, on stagger).</summary>
    Cancelled,

    /// <summary>Finished its sweep naturally.</summary>
    Completed,
}

/// <summary>Timing parameters for a Vaporizer beam attack, matching extracted telegraph and sweep durations.</summary>
/// <param name="ChargeSeconds">Seconds spent charging up before ready.</param>
/// <param name="SweepSeconds">Seconds spent actively sweeping.</param>
/// <param name="ReadySeconds">Optional seconds held ready after charge before the beam ignites.</param>
public sealed record VaporizerBeamTiming(double ChargeSeconds, double SweepSeconds, double ReadySeconds = 0)
{
    /// <summary>Total telegraph duration before the beam begins firing.</summary>
    public double TotalTelegraphSeconds => ChargeSeconds + ReadySeconds;

    /// <summary>Total duration from start of telegraph to end of sweep.</summary>
    public double TotalSeconds => ChargeSeconds + ReadySeconds + SweepSeconds;

    /// <summary>Creates timing from extracted <see cref="ArcLaser"/> telegraph and beam duration values.</summary>
    /// <param name="laser">Extracted laser definition.</param>
    public static VaporizerBeamTiming FromLaser(ArcLaser laser)
    {
        ArgumentNullException.ThrowIfNull(laser);
        double sweep = laser.Swipe is { Count: > 0 } legs ? legs.Sum(leg => leg.Seconds) : laser.BeamSeconds;
        return new VaporizerBeamTiming(laser.WindUpSeconds, sweep);
    }
}

/// <summary>Snapshot of a Vaporizer beam at one point in time.</summary>
/// <param name="Phase">Current phase.</param>
/// <param name="ElapsedSeconds">Seconds elapsed since <see cref="VaporizerBeam.Start"/>.</param>
/// <param name="ChargeProgress">Telegraph charge completion from 0 to 1.</param>
/// <param name="SweepProgress">Sweep interpolation completion from 0 to 1.</param>
/// <param name="AimPoint">Current interpolated aim point in world centimetres.</param>
/// <param name="IsFiring">Whether the beam is actively firing and dealing damage.</param>
public sealed record VaporizerBeamState(
    VaporizerBeamPhase Phase,
    double ElapsedSeconds,
    double ChargeProgress,
    double SweepProgress,
    Vector3D AimPoint,
    bool IsFiring);

/// <summary>
/// State machine for a Vaporizer beam: charge-up telegraph matching extracted wind-up timings, linear sweep interpolation
/// (or multi-leg <see cref="ArcLaserSwipeLeg"/> sampling), and immediate cancellation on stagger.
/// </summary>
public sealed class VaporizerBeam
{
    private const double TimeTolerance = 0.005;

    private readonly VaporizerBeamTiming _timing;
    private double _startedAt;
    private Vector3D _startPoint;
    private Vector3D _endPoint;

    /// <summary>Creates a beam state machine with the specified timing.</summary>
    /// <param name="timing">Telegraph and sweep timing.</param>
    public VaporizerBeam(VaporizerBeamTiming timing)
    {
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentOutOfRangeException.ThrowIfNegative(timing.ChargeSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(timing.ReadySeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timing.SweepSeconds);
        _timing = timing;
        State = new VaporizerBeamState(VaporizerBeamPhase.Idle, 0, 0, 0, default, false);
    }

    /// <summary>Current beam state.</summary>
    public VaporizerBeamState State { get; private set; }

    /// <summary>Starts the charge-up telegraph for a beam sweeping from <paramref name="startPoint"/> to <paramref name="endPoint"/>.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="startPoint">Starting aim point in world centimetres.</param>
    /// <param name="endPoint">Ending aim point in world centimetres.</param>
    /// <returns>The initial state after starting.</returns>
    public VaporizerBeamState Start(double now, Vector3D startPoint, Vector3D endPoint)
    {
        _startedAt = now;
        _startPoint = startPoint;
        _endPoint = endPoint;
        bool startsFiring = _timing.TotalTelegraphSeconds <= TimeTolerance;
        State = new VaporizerBeamState(
            startsFiring ? VaporizerBeamPhase.Sweeping : VaporizerBeamPhase.Telegraphing,
            0,
            startsFiring ? 1 : 0,
            0,
            startPoint,
            startsFiring);
        return State;
    }

    /// <summary>Advances the beam state to <paramref name="now"/>, cancelling immediately if the ARC is staggered.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="staggered">Whether the firing ARC is currently staggered.</param>
    /// <returns>The updated state.</returns>
    public VaporizerBeamState Advance(double now, bool staggered = false)
    {
        if (State.Phase is VaporizerBeamPhase.Idle or VaporizerBeamPhase.Cancelled or VaporizerBeamPhase.Completed)
        {
            return State;
        }

        if (staggered)
        {
            return Cancel(now);
        }

        if (!double.IsFinite(now))
        {
            return State;
        }

        double elapsed = Math.Max(State.ElapsedSeconds, now - _startedAt);
        double telegraph = _timing.TotalTelegraphSeconds;
        if (elapsed < telegraph - TimeTolerance)
        {
            double charge = telegraph > 0 ? Math.Clamp(elapsed / telegraph, 0, 1) : 1;
            State = new VaporizerBeamState(VaporizerBeamPhase.Telegraphing, elapsed, charge, 0, _startPoint, false);
            return State;
        }

        double total = _timing.TotalSeconds;
        if (elapsed < total - TimeTolerance)
        {
            double sweepProgress = Math.Clamp((elapsed - telegraph) / _timing.SweepSeconds, 0, 1);
            State = new VaporizerBeamState(
                VaporizerBeamPhase.Sweeping,
                elapsed,
                1,
                sweepProgress,
                Lerp(_startPoint, _endPoint, sweepProgress),
                true);
            return State;
        }

        State = new VaporizerBeamState(VaporizerBeamPhase.Completed, elapsed, 1, 1, _endPoint, false);
        return State;
    }

    /// <summary>Cancels an active telegraph or sweeping beam immediately.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>The updated state.</returns>
    public VaporizerBeamState Cancel(double now)
    {
        if (State.Phase is not (VaporizerBeamPhase.Telegraphing or VaporizerBeamPhase.Sweeping))
        {
            return State;
        }

        double elapsed = double.IsFinite(now) ? Math.Max(State.ElapsedSeconds, now - _startedAt) : State.ElapsedSeconds;
        State = State with { Phase = VaporizerBeamPhase.Cancelled, ElapsedSeconds = elapsed, IsFiring = false };
        return State;
    }

    /// <summary>Samples a forward offset along extracted <see cref="ArcLaserSwipeLeg"/> segments.</summary>
    /// <param name="legs">Sweep legs in order.</param>
    /// <param name="sweepElapsed">Seconds elapsed since the sweep started.</param>
    /// <returns>The interpolated offset along the sweep axis.</returns>
    public static double SampleSweep(IReadOnlyList<ArcLaserSwipeLeg> legs, double sweepElapsed)
    {
        ArgumentNullException.ThrowIfNull(legs);
        if (legs.Count == 0)
        {
            throw new ArgumentException("Sweep legs must not be empty.", nameof(legs));
        }

        if (double.IsNaN(sweepElapsed) || sweepElapsed <= 0)
        {
            return legs[0].From;
        }

        double left = sweepElapsed;
        foreach (ArcLaserSwipeLeg leg in legs)
        {
            if (left <= leg.Seconds)
            {
                return leg.Seconds > 0 ? double.Lerp(leg.From, leg.To, left / leg.Seconds) : leg.To;
            }

            left -= leg.Seconds;
        }

        return legs[^1].To;
    }

    private static Vector3D Lerp(Vector3D from, Vector3D to, double t) => new(
        double.Lerp(from.X, to.X, t),
        double.Lerp(from.Y, to.Y, t),
        double.Lerp(from.Z, to.Z, t));
}
