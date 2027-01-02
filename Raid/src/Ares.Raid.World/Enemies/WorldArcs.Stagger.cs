using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The ARCs that stagger because a part of theirs broke (<see cref="ArcProfile.Staggers"/>). Like a stunned one, it stands
/// still, faces no one and cuts its attacks short, and it keeps noticing players. Its head hangs meanwhile, or its class has
/// an animation for it.
/// </summary>
public sealed partial class WorldArcs
{
    // Name of the log line of each stagger.
    private const string StaggeredEventName = "raid_arc_staggered";

    /// <summary>Whether an ARC staggers.</summary>
    /// <param name="arc">The ARC.</param>
    public bool IsStaggered(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Staggered;
    }

    // Lets an ARC stagger that lives on after parts broke or were hit: the longest matching stagger wins, and an
    // overlapping shorter stagger never shortens one already running.
    private void Stagger(WorldArc arc, ArcMotion motion, IEnumerable<ArcDamagePart> broken, IEnumerable<ArcDamagePart> hit, double now)
    {
        if (PickStagger(_builds[arc.Class].Profile.Staggers, broken, hit, motion.Staggered, motion.StaggeredUntil,
            AiState(arc).Alertness == ArcAiState.Combat, motion.Animator is { CoreOpen: true }, now) is not { } picked)
        {
            return;
        }

        motion.StaggeredUntil = picked.Until;
        DamageEvents.Add(new ArcDamageLogEntry(StaggeredEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(arc)} for {picked.Stagger.Seconds:0.0} s, part {picked.Part.PartId} {picked.Part.Bone}")));
    }

    internal static (ArcDamagePart Part, ArcStaggerProfile Stagger, double Until)? PickStagger(
        IReadOnlyList<ArcStaggerProfile> rules,
        IEnumerable<ArcDamagePart> broken,
        IEnumerable<ArcDamagePart> hit,
        bool staggered,
        double staggeredUntil,
        bool inCombat,
        bool coreOpen,
        double now)
    {
        if (rules.Count == 0)
        {
            return null;
        }

        IEnumerable<(ArcDamagePart Part, ArcStaggerProfile? Stagger)> breakMatches = broken.Select(part => (Part: part,
            Stagger: rules.FirstOrDefault(each => !each.OnHit && each.Matches(part))));
        IEnumerable<(ArcDamagePart Part, ArcStaggerProfile? Stagger)> hitMatches = hit.Select(part => (Part: part,
            Stagger: rules.FirstOrDefault(each => each.OnHit && each.Matches(part))));
        (ArcDamagePart part, ArcStaggerProfile? stagger) = breakMatches.Concat(hitMatches)
            .Where(each => each.Stagger is { } called
                && (called.Again || !staggered)
                && (!called.CombatOnly || inCombat)
                && (!called.OpenCoreOnly || coreOpen))
            .OrderByDescending(static each => each.Stagger!.Seconds)
            .FirstOrDefault();
        if (stagger is null)
        {
            return null;
        }

        double until = now + stagger.Seconds;
        return until > staggeredUntil ? (part, stagger, until) : null;
    }

    // Ends an ARC's stagger when it is over or the ARC died.
    private void Steady(WorldArc arc, ArcMotion motion, double now)
    {
        if (motion.Staggered && (now >= motion.StaggeredUntil || IsWreck(arc)))
        {
            motion.StaggeredUntil = double.NegativeInfinity;
        }
    }
}
