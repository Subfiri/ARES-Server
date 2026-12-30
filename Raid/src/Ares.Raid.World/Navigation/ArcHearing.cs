using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Navigation;

/// <summary>Categories of noise events an ARC unit can hear, ordered by default priority.</summary>
public enum ArcNoiseKind
{
    /// <summary>Movement footsteps (lowest default priority).</summary>
    Footsteps = 1,

    /// <summary>Deployable lure or sound trap ping (overrides footsteps).</summary>
    LureTrap = 2,

    /// <summary>Weapon gunfire or explosion (highest default priority).</summary>
    Gunfire = 3,
}

/// <summary>A single audible stimulus evaluated by <see cref="ArcHearing"/>.</summary>
/// <param name="Kind">Category of the noise.</param>
/// <param name="Origin">World position where the noise originated, in centimetres.</param>
/// <param name="RadiusCm">Maximum hearing distance in centimetres.</param>
/// <param name="Timestamp">Raid world time when the noise occurred, in seconds.</param>
/// <param name="Priority">Explicit ranking priority (higher overrides lower).</param>
public sealed record ArcNoiseEvent(
    ArcNoiseKind Kind,
    Vector3D Origin,
    double RadiusCm,
    double Timestamp,
    int Priority)
{
    /// <summary>Creates a noise event using the default priority for <paramref name="kind"/>.</summary>
    public static ArcNoiseEvent Create(ArcNoiseKind kind, Vector3D origin, double radiusCm, double timestamp) =>
        new(kind, origin, radiusCm, timestamp, ArcHearing.DefaultPriority(kind));
}

/// <summary>The winning noise stimulus chosen for an ARC listener.</summary>
/// <param name="Event">The selected noise event.</param>
/// <param name="DistanceCm">Distance from the listener to <see cref="ArcNoiseEvent.Origin"/> in centimetres.</param>
/// <param name="OverridesPatrol">True when this noise should preempt normal patrol or upgrade an existing investigation.</param>
public sealed record ArcHearingDecision(ArcNoiseEvent Event, double DistanceCm, bool OverridesPatrol);

/// <summary>
/// Ranks simultaneous noise events (gunfire, lure traps, footsteps) by priority, distance, and recency
/// so higher-priority stimuli override patrol and lower-priority distractions.
/// </summary>
public static class ArcHearing
{
    /// <summary>Returns the default priority for <paramref name="kind"/> (higher overrides lower).</summary>
    public static int DefaultPriority(ArcNoiseKind kind) => (int)kind;

    /// <summary>
    /// Selects the highest-ranked audible noise event from <paramref name="events"/> for a listener at
    /// <paramref name="listenerPosition"/>. Returns <see langword="null"/> when nothing is within hearing range.
    /// </summary>
    /// <param name="listenerPosition">Current world position of the ARC listener in centimetres.</param>
    /// <param name="events">Candidate noise events emitted in the current tick or window.</param>
    /// <param name="activeInvestigation">Optional noise currently being investigated; preempted only by a strictly higher-ranked event.</param>
    public static ArcHearingDecision? SelectBest(
        Vector3D listenerPosition,
        IReadOnlyList<ArcNoiseEvent> events,
        ArcNoiseEvent? activeInvestigation = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (!IsFinite(listenerPosition))
        {
            return null;
        }

        ArcNoiseEvent? best = null;
        double bestDistSq = double.PositiveInfinity;

        foreach (ArcNoiseEvent candidate in events)
        {
            if (!double.IsFinite(candidate.RadiusCm) || candidate.RadiusCm <= 0 || !double.IsFinite(candidate.Timestamp))
            {
                continue;
            }

            double distSq = DistanceSquared(listenerPosition, candidate.Origin);
            if (!double.IsFinite(distSq) || distSq > candidate.RadiusCm * candidate.RadiusCm)
            {
                continue;
            }

            if (best is not null && CompareRank(candidate, distSq, best, bestDistSq) >= 0)
            {
                continue;
            }

            best = candidate;
            bestDistSq = distSq;
        }

        if (best is null)
        {
            return null;
        }

        if (activeInvestigation is null)
        {
            return new ArcHearingDecision(best, Math.Sqrt(bestDistSq), OverridesPatrol: true);
        }

        double activeDistSq = DistanceSquared(listenerPosition, activeInvestigation.Origin);
        bool overrides = !double.IsFinite(activeDistSq) || !double.IsFinite(activeInvestigation.Timestamp)
            || CompareRank(best, bestDistSq, activeInvestigation, activeDistSq) < 0;
        return overrides
            ? new ArcHearingDecision(best, Math.Sqrt(bestDistSq), OverridesPatrol: true)
            : new ArcHearingDecision(activeInvestigation, Math.Sqrt(activeDistSq), OverridesPatrol: false);
    }

    private static bool IsFinite(Vector3D point) => double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);

    private static int CompareRank(ArcNoiseEvent left, double leftDistSq, ArcNoiseEvent right, double rightDistSq)
    {
        // Higher priority wins first.
        int priority = right.Priority.CompareTo(left.Priority);
        if (priority != 0)
        {
            return priority;
        }

        // Closer stimulus wins on equal priority; more recent event wins on exact tie.
        int distance = leftDistSq.CompareTo(rightDistSq);
        return distance != 0 ? distance : right.Timestamp.CompareTo(left.Timestamp);
    }

    private static double DistanceSquared(Vector3D a, Vector3D b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double dz = b.Z - a.Z;
        return (dx * dx) + (dy * dy) + (dz * dz);
    }
}
