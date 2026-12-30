namespace Ares.Raid.World.Enemies;

/// <summary>Snapshot of a potential target evaluated during a multi-target ARC laser lock-on.</summary>
/// <param name="TargetId">Unique target identifier (for example, player user id).</param>
/// <param name="DistanceCm">Distance from the ARC emitter to the target in centimetres.</param>
/// <param name="IsAlive">Whether the target is alive.</param>
/// <param name="IsDowned">Whether the target is in a downed / DBNO state.</param>
/// <param name="IsSmokeOccluded">Whether active smoke blocks line of sight to the target.</param>
public readonly record struct ArcLaserLockCandidate(
    long TargetId,
    double DistanceCm,
    bool IsAlive,
    bool IsDowned,
    bool IsSmokeOccluded)
{
    /// <summary>Whether the target is eligible to hold or acquire a laser lock.</summary>
    public bool IsValid => IsAlive && !IsDowned && !IsSmokeOccluded;
}

/// <summary>Result of updating an <see cref="ArcMultiTargetLaserLock"/> for one tick.</summary>
/// <param name="LockedTargets">Active locked target IDs after pruning and retargeting.</param>
/// <param name="DroppedTargets">Previously locked target IDs removed because they became dead, downed, smoke-occluded, or absent.</param>
/// <param name="AcquiredTargets">Newly locked target IDs assigned to freed slots during this update.</param>
public sealed record ArcMultiTargetLaserLockUpdate(
    IReadOnlyList<long> LockedTargets,
    IReadOnlyList<long> DroppedTargets,
    IReadOnlyList<long> AcquiredTargets);

/// <summary>
/// Tracks lock-on slots for a multi-target ARC laser. Dead, downed, smoke-occluded, or missing targets are dropped
/// immediately on each update so freed slots retarget cleanly to the nearest remaining valid candidates.
/// </summary>
public sealed class ArcMultiTargetLaserLock
{
    private readonly List<long> _locked = [];

    /// <summary>Creates a lock tracker holding up to <paramref name="maxLocks"/> simultaneous targets.</summary>
    public ArcMultiTargetLaserLock(int maxLocks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLocks);
        MaxLocks = maxLocks;
    }

    /// <summary>Maximum number of simultaneous laser locks.</summary>
    public int MaxLocks { get; }

    /// <summary>Currently locked target IDs.</summary>
    public IReadOnlyList<long> LockedTargets => _locked;

    /// <summary>Clears all active laser locks.</summary>
    public void Clear() => _locked.Clear();

    /// <summary>
    /// Drops invalid locked targets immediately and fills freed slots from <paramref name="candidates"/>
    /// ordered nearest-first (tie-breaking on <see cref="ArcLaserLockCandidate.TargetId"/>).
    /// </summary>
    public ArcMultiTargetLaserLockUpdate Update(IReadOnlyList<ArcLaserLockCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        Dictionary<long, ArcLaserLockCandidate> byId = new(candidates.Count);
        foreach (ArcLaserLockCandidate candidate in candidates)
        {
            byId[candidate.TargetId] = candidate;
        }

        List<long> dropped = [];
        HashSet<long> active = [];

        for (int i = _locked.Count - 1; i >= 0; i--)
        {
            long id = _locked[i];
            if (!byId.TryGetValue(id, out ArcLaserLockCandidate candidate) || !candidate.IsValid)
            {
                dropped.Add(id);
                _locked.RemoveAt(i);
            }
            else
            {
                active.Add(id);
            }
        }

        List<long> acquired = [];
        if (_locked.Count < MaxLocks)
        {
            List<ArcLaserLockCandidate> eligible = [];
            foreach (ArcLaserLockCandidate candidate in byId.Values)
            {
                if (candidate.IsValid && !active.Contains(candidate.TargetId))
                {
                    eligible.Add(candidate);
                }
            }

            eligible.Sort(static (left, right) =>
            {
                int dist = left.DistanceCm.CompareTo(right.DistanceCm);
                return dist != 0 ? dist : left.TargetId.CompareTo(right.TargetId);
            });

            foreach (ArcLaserLockCandidate candidate in eligible)
            {
                if (_locked.Count >= MaxLocks)
                {
                    break;
                }

                _locked.Add(candidate.TargetId);
                acquired.Add(candidate.TargetId);
            }
        }

        return new ArcMultiTargetLaserLockUpdate([.. _locked], dropped, acquired);
    }
}
