using Ares.Common.GameData;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>One target's windup and firing offset in a multi-target laser volley (<see cref="ArcLaserMultiTarget"/>).</summary>
/// <param name="Target">The target component.</param>
/// <param name="WindUpOffsetSeconds">Seconds after activation start when windup begins for this target.</param>
/// <param name="FireOffsetSeconds">Seconds after activation start when the beam fires at this target.</param>
public readonly record struct ArcMultiTargetLaserSlot(ulong Target, double WindUpOffsetSeconds, double FireOffsetSeconds);

/// <summary>
/// Builds the deterministic windup and staggered firing schedule for a <c>UMultiTargetLaserAbility</c> from its decoded
/// <see cref="ArcLaserMultiTarget"/> settings. Unset timings contribute 0 seconds rather than guessed defaults.
/// </summary>
public static class ArcMultiTargetLaser
{
    /// <summary>
    /// Orders up to <see cref="ArcLaserMultiTarget.MaxNumTargets"/> distinct non-zero targets and computes each target's
    /// windup and shot start offsets relative to activation start.
    /// </summary>
    /// <param name="settings">Decoded multi-target settings.</param>
    /// <param name="targets">Candidate target component ids, in priority order.</param>
    /// <returns>The scheduled target slots; empty when no valid targets are supplied.</returns>
    public static IReadOnlyList<ArcMultiTargetLaserSlot> Schedule(ArcLaserMultiTarget settings, IEnumerable<ulong> targets)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(targets);

        int limit = settings.MaxNumTargets ?? int.MaxValue;
        List<ulong> selected = [];
        foreach (ulong target in targets)
        {
            if (target == 0 || selected.Contains(target))
            {
                continue;
            }

            selected.Add(target);
            if (selected.Count >= limit)
            {
                break;
            }
        }

        if (selected.Count == 0)
        {
            return [];
        }

        double betweenWindups = settings.TimeBetweenWindups ?? 0;
        double lastWindupToFirst = settings.TimeBetweenLastWindupAndFirstActivation ?? 0;
        double betweenShots = settings.TimeBetweenShots ?? 0;
        double firstFire = ((selected.Count - 1) * betweenWindups) + lastWindupToFirst;

        ArcMultiTargetLaserSlot[] slots = new ArcMultiTargetLaserSlot[selected.Count];
        for (int i = 0; i < selected.Count; i++)
        {
            slots[i] = new ArcMultiTargetLaserSlot(selected[i], i * betweenWindups, firstFire + (i * betweenShots));
        }

        return slots;
    }
}
