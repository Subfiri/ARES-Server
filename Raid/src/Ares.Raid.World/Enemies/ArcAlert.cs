using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies;

/// <summary>Snapshot of an ARC unit that can send or receive a squad alert.</summary>
/// <param name="Index">Unit index in the raid's ARC list.</param>
/// <param name="Location">World location in centimetres.</param>
/// <param name="Alive">Whether the unit is still active and able to respond.</param>
public readonly record struct ArcAlertUnit(int Index, Vector3D Location, bool Alive);

/// <summary>Rules governing radial alert propagation between nearby ARC units.</summary>
/// <param name="Radius">Maximum distance in centimetres for one unit's alert to reach another.</param>
/// <param name="CooldownSeconds">Minimum seconds before the same unit can send or re-receive a propagated alert.</param>
/// <param name="MaxHops">Maximum propagation depth from the originating sender (1 = direct neighbours only).</param>
public sealed record ArcSquadAlertRules(double Radius, double CooldownSeconds, int MaxHops = 8);

/// <summary>One alert delivery from a sender ARC unit to a nearby receiver.</summary>
/// <param name="SenderIndex">Index of the unit relaying the alert.</param>
/// <param name="ReceiverIndex">Index of the unit receiving the alert.</param>
/// <param name="Alert">The shared target alert payload.</param>
/// <param name="Hop">1-based hop count from the originating sender.</param>
/// <param name="At">Raid clock time in seconds.</param>
public readonly record struct ArcAlertEvent(int SenderIndex, int ReceiverIndex, ArcGroupAlert Alert, int Hop, double At);

/// <summary>
/// Propagates <see cref="ArcGroupAlert"/> notifications radially across nearby ARC units using
/// a visited set, hop bound, and per-unit cooldown anti-spam guard so alerted packs converge without
/// re-alert storms or infinite loops.
/// </summary>
/// <param name="rules">Alert radius, cooldown, and hop limit.</param>
public sealed class ArcSquadAlert(ArcSquadAlertRules rules)
{
    private readonly double _radiusSquared = rules.Radius >= 0
        ? rules.Radius * rules.Radius
        : throw new ArgumentOutOfRangeException(nameof(rules), "Alert radius cannot be negative.");

    private readonly double _cooldown = rules.CooldownSeconds >= 0
        ? rules.CooldownSeconds
        : throw new ArgumentOutOfRangeException(nameof(rules), "Cooldown cannot be negative.");

    private readonly int _maxHops = rules.MaxHops >= 0
        ? rules.MaxHops
        : throw new ArgumentOutOfRangeException(nameof(rules), "MaxHops cannot be negative.");

    private readonly Dictionary<int, double> _lastAlertedAt = [];

    /// <summary>The active rules for this alert coordinator.</summary>
    public ArcSquadAlertRules Rules => rules;

    /// <summary>
    /// Propagates <paramref name="alert"/> from <paramref name="senderIndex"/> to nearby alive units in <paramref name="units"/>.
    /// Returns the number of distinct units alerted during this wave.
    /// </summary>
    public int Propagate(
        int senderIndex,
        ArcGroupAlert alert,
        IReadOnlyList<ArcAlertUnit> units,
        double now,
        Action<ArcAlertEvent>? onAlert = null)
    {
        ArgumentNullException.ThrowIfNull(units);
        if (!double.IsFinite(now) || _maxHops == 0 || OnCooldown(senderIndex, now))
        {
            return 0;
        }

        Dictionary<int, ArcAlertUnit> byIndex = new(units.Count);
        foreach (ArcAlertUnit unit in units)
        {
            byIndex[unit.Index] = unit;
        }

        if (!byIndex.TryGetValue(senderIndex, out ArcAlertUnit origin) || !origin.Alive)
        {
            return 0;
        }

        _lastAlertedAt[senderIndex] = now;
        HashSet<int> visited = [senderIndex];
        Queue<(ArcAlertUnit Unit, int Hop)> frontier = new();
        frontier.Enqueue((origin, 0));

        int alerted = 0;
        while (frontier.Count > 0)
        {
            (ArcAlertUnit current, int hop) = frontier.Dequeue();
            if (hop >= _maxHops)
            {
                continue;
            }

            foreach (ArcAlertUnit candidate in units)
            {
                if (!candidate.Alive || visited.Contains(candidate.Index) || OnCooldown(candidate.Index, now))
                {
                    continue;
                }

                double distSq = DistanceSquared(current.Location, candidate.Location);
                if (!double.IsFinite(distSq) || distSq > _radiusSquared)
                {
                    continue;
                }

                visited.Add(candidate.Index);
                _lastAlertedAt[candidate.Index] = now;
                alerted++;

                onAlert?.Invoke(new ArcAlertEvent(current.Index, candidate.Index, alert, hop + 1, now));
                frontier.Enqueue((candidate, hop + 1));
            }
        }

        return alerted;
    }

    /// <summary>Returns whether a unit is still within its alert cooldown window at <paramref name="now"/>.</summary>
    public bool OnCooldown(int unitIndex, double now) =>
        double.IsFinite(now) && _lastAlertedAt.TryGetValue(unitIndex, out double last) && (now - last) < _cooldown;

    /// <summary>Clears cooldown state for a single unit (e.g. when respawned or reset).</summary>
    public void ResetCooldown(int unitIndex) => _lastAlertedAt.Remove(unitIndex);

    /// <summary>Clears all tracked cooldowns.</summary>
    public void Clear() => _lastAlertedAt.Clear();

    private static double DistanceSquared(Vector3D a, Vector3D b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        double dz = a.Z - b.Z;
        return (dx * dx) + (dy * dy) + (dz * dz);
    }
}
