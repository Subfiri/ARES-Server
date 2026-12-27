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

    // Lets an ARC stagger that lives on without parts of its that broke at once: the longest of what they call for.
    private void Stagger(WorldArc arc, ArcMotion motion, IEnumerable<ArcDamagePart> broken, double now)
    {
        (ArcDamagePart part, ArcStaggerProfile? stagger) = broken
            .Select(part => (Part: part, Stagger: _builds[arc.Class].Profile.Staggers.FirstOrDefault(each => each.Matches(part))))
            .Where(each => each.Stagger is { } called && (called.Again || !motion.Staggered) && (!called.CombatOnly || AiState(arc).Alertness == ArcAiState.Combat))
            .OrderByDescending(static each => each.Stagger!.Seconds)
            .FirstOrDefault();
        if (stagger is null)
        {
            return;
        }

        motion.StaggeredUntil = now + stagger.Seconds;
        DamageEvents.Add(new ArcDamageLogEntry(StaggeredEventName, string.Create(CultureInfo.InvariantCulture,
            $"{Describe(arc)} for {stagger.Seconds:0.0} s, part {part.PartId} {part.Bone}")));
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
