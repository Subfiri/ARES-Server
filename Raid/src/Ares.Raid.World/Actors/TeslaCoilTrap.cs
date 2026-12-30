using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Actors;

/// <summary>The lifecycle state of a deployed <see cref="TeslaCoilTrap"/>.</summary>
public enum TeslaCoilTrapPhase
{
    /// <summary>Ready to discharge arc lightning at nearby ARCs.</summary>
    Armed,

    /// <summary>Waiting for its cooldown timer to expire before firing again.</summary>
    Cooldown,

    /// <summary>Battery charges have reached zero; the coil will not fire again.</summary>
    Depleted,

    /// <summary>Picked up, destroyed, or otherwise removed from the raid.</summary>
    Removed,
}

/// <summary>Tuning parameters for a <see cref="TeslaCoilTrap"/>.</summary>
/// <param name="RangeCm">Detection and arc-lightning range in world centimetres.</param>
/// <param name="MaxTargets">Maximum number of ARC targets struck by a single discharge.</param>
/// <param name="CooldownSeconds">Seconds the coil must wait between discharges.</param>
/// <param name="StunDurationSeconds">Duration of the EMP stun applied to each struck ARC.</param>
/// <param name="StunThrust">Share of thruster force flying ARCs retain while stunned (0..1).</param>
/// <param name="InitialCharges">Number of discharges available before the battery depletes.</param>
public sealed record TeslaCoilTrapConfig(
    double RangeCm,
    int MaxTargets,
    double CooldownSeconds,
    double StunDurationSeconds,
    double StunThrust,
    int InitialCharges)
{
    /// <summary>Validates that all parameters are physically sensible.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A parameter is negative or out of range.</exception>
    public void Validate()
    {
        if (!double.IsFinite(RangeCm) || RangeCm <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RangeCm), RangeCm, "Range must be finite and positive.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxTargets);

        if (!double.IsFinite(CooldownSeconds) || CooldownSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(CooldownSeconds), CooldownSeconds, "Cooldown must be finite and non-negative.");
        }

        if (!double.IsFinite(StunDurationSeconds) || StunDurationSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(StunDurationSeconds), StunDurationSeconds, "Stun duration must be finite and positive.");
        }

        if (!double.IsFinite(StunThrust) || StunThrust < 0.0 || StunThrust > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(StunThrust), StunThrust, "Stun thrust must be finite and within [0, 1].");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(InitialCharges);
    }
}

/// <summary>An ARC candidate position evaluated by a <see cref="TeslaCoilTrap"/>.</summary>
/// <param name="ArcIndex">Identifier or index of the ARC.</param>
/// <param name="Position">ARC world position in centimetres.</param>
public readonly record struct TeslaCoilTarget(int ArcIndex, Vector3D Position);

/// <summary>Outcome of one <see cref="TeslaCoilTrap"/> arc-lightning discharge.</summary>
/// <param name="FiredAt">Raid world time when the coil discharged, in seconds.</param>
/// <param name="TargetArcIndices">Indices of the ARCs struck, ordered nearest-first and capped at <see cref="TeslaCoilTrapConfig.MaxTargets"/>.</param>
/// <param name="StunUntil">Raid world time at which the applied EMP stun expires, in seconds.</param>
/// <param name="StunThrust">Thruster force share applied to struck ARCs.</param>
/// <param name="RemainingCharges">Charges left on the coil after this discharge.</param>
public sealed record TeslaCoilDischarge(
    double FiredAt,
    IReadOnlyList<int> TargetArcIndices,
    double StunUntil,
    double StunThrust,
    int RemainingCharges);

/// <summary>
/// Runtime state for a deployed Tesla Coil trap. Each discharge strikes up to <see cref="TeslaCoilTrapConfig.MaxTargets"/>
/// ARCs within <see cref="TeslaCoilTrapConfig.RangeCm"/>, applies an EMP stun, starts the cooldown timer, and consumes one
/// charge. Once charges hit zero, the coil transitions to <see cref="TeslaCoilTrapPhase.Depleted"/> and stops firing.
/// </summary>
public sealed class TeslaCoilTrap
{
    private readonly double _rangeSquared;

    /// <summary>Creates a deployed Tesla Coil trap at <paramref name="location"/>.</summary>
    public TeslaCoilTrap(int id, Vector3D location, TeslaCoilTrapConfig config, double placedAt)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();

        if (!double.IsFinite(placedAt))
        {
            throw new ArgumentOutOfRangeException(nameof(placedAt), placedAt, "Placed time must be finite.");
        }

        Id = id;
        Location = location;
        Config = config;
        _rangeSquared = config.RangeCm * config.RangeCm;
        PlacedAt = placedAt;
        RemainingCharges = config.InitialCharges;
        NextFireAt = placedAt;
        Phase = config.InitialCharges > 0 ? TeslaCoilTrapPhase.Armed : TeslaCoilTrapPhase.Depleted;
    }

    /// <summary>Unique identifier of this coil within the raid.</summary>
    public int Id { get; }

    /// <summary>World position of the coil in centimetres.</summary>
    public Vector3D Location { get; }

    /// <summary>Configuration governing range, target cap, cooldown, EMP stun, and battery charges.</summary>
    public TeslaCoilTrapConfig Config { get; }

    /// <summary>Raid world time when the coil was placed, in seconds.</summary>
    public double PlacedAt { get; }

    /// <summary>Current lifecycle phase of the coil.</summary>
    public TeslaCoilTrapPhase Phase { get; private set; }

    /// <summary>Battery charges remaining before depletion.</summary>
    public int RemainingCharges { get; private set; }

    /// <summary>Earliest raid world time when the coil may discharge again, in seconds.</summary>
    public double NextFireAt { get; private set; }

    /// <summary>Updates cooldown state based on <paramref name="now"/>.</summary>
    public void Advance(double now)
    {
        if (!double.IsFinite(now))
        {
            return;
        }

        if (Phase == TeslaCoilTrapPhase.Cooldown && now >= NextFireAt)
        {
            Phase = RemainingCharges > 0 ? TeslaCoilTrapPhase.Armed : TeslaCoilTrapPhase.Depleted;
        }
    }

    /// <summary>Marks this coil as removed so it will no longer discharge.</summary>
    public void Remove() => Phase = TeslaCoilTrapPhase.Removed;

    /// <summary>
    /// Attempts to discharge arc lightning at nearby <paramref name="candidates"/>, invoking <paramref name="applyEmpStun"/>
    /// with <c>(arcIndex, stunUntil, stunThrust)</c> for each struck ARC.
    /// </summary>
    /// <returns>The discharge summary, or <see langword="null"/> if depleted, removed, cooling down, or no targets are in range.</returns>
    public TeslaCoilDischarge? TryDischarge(
        double now,
        IReadOnlyList<TeslaCoilTarget> candidates,
        Action<int, double, double> applyEmpStun)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(applyEmpStun);

        if (!double.IsFinite(now) || Phase is TeslaCoilTrapPhase.Depleted or TeslaCoilTrapPhase.Removed)
        {
            return null;
        }

        if (RemainingCharges <= 0)
        {
            Phase = TeslaCoilTrapPhase.Depleted;
            return null;
        }

        Advance(now);
        if (now < NextFireAt)
        {
            return null;
        }

        List<int> struck = SelectTargets(candidates);
        if (struck.Count == 0)
        {
            return null;
        }

        double stunUntil = now + Config.StunDurationSeconds;
        foreach (int arcIndex in struck)
        {
            applyEmpStun(arcIndex, stunUntil, Config.StunThrust);
        }

        RemainingCharges--;
        NextFireAt = now + Config.CooldownSeconds;
        Phase = RemainingCharges == 0 ? TeslaCoilTrapPhase.Depleted : TeslaCoilTrapPhase.Cooldown;

        return new TeslaCoilDischarge(now, struck, stunUntil, Config.StunThrust, RemainingCharges);
    }

    /// <summary>
    /// Attempts to discharge arc lightning directly against live <see cref="WorldArc"/> instances,
    /// applying EMP stun via <see cref="WorldArcs.Stun(WorldArc, double, double)"/>.
    /// </summary>
    public TeslaCoilDischarge? TryDischarge(
        double now,
        WorldArcs arcs,
        IReadOnlyList<WorldArc> candidates)
    {
        ArgumentNullException.ThrowIfNull(arcs);
        ArgumentNullException.ThrowIfNull(candidates);

        Dictionary<int, WorldArc> byIndex = new(candidates.Count);
        List<TeslaCoilTarget> targets = new(candidates.Count);
        foreach (WorldArc arc in candidates)
        {
            if (!arc.Destroyed && byIndex.TryAdd(arc.Index, arc))
            {
                targets.Add(new TeslaCoilTarget(arc.Index, arc.Location));
            }
        }

        return TryDischarge(now, targets, (arcIndex, stunUntil, stunThrust) =>
        {
            if (byIndex.TryGetValue(arcIndex, out WorldArc? arc))
            {
                arcs.Stun(arc, stunUntil, stunThrust);
            }
        });
    }

    private List<int> SelectTargets(IReadOnlyList<TeslaCoilTarget> candidates)
    {
        List<(int ArcIndex, double DistanceSquared)> inRange = [];
        foreach (TeslaCoilTarget candidate in candidates)
        {
            double dx = candidate.Position.X - Location.X;
            double dy = candidate.Position.Y - Location.Y;
            double dz = candidate.Position.Z - Location.Z;
            double distSq = (dx * dx) + (dy * dy) + (dz * dz);
            if (double.IsFinite(distSq) && distSq <= _rangeSquared)
            {
                inRange.Add((candidate.ArcIndex, distSq));
            }
        }

        inRange.Sort(static (left, right) =>
        {
            int cmp = left.DistanceSquared.CompareTo(right.DistanceSquared);
            return cmp != 0 ? cmp : left.ArcIndex.CompareTo(right.ArcIndex);
        });

        int count = Math.Min(Config.MaxTargets, inRange.Count);
        List<int> result = new(count);
        for (int i = 0; i < count; i++)
        {
            result.Add(inRange[i].ArcIndex);
        }

        return result;
    }
}
