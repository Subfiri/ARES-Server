using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Enemies;

/// <summary>Tracker Rounds marks on ARCs (<c>TaggingTime</c>).</summary>
public sealed partial class WorldArcs
{
    private static readonly NetFieldTable s_tagFields = new(GameReplication.Catalog, CharacterDefaults.AbilitySystem.Class);
    private static readonly int s_tagContainerField = s_tagFields.Field(PropertyNames.GameplayTagCountContainer).Index;

    /// <summary>Marks a live, non-destroyed ARC as tracked for <paramref name="durationSeconds"/> from <paramref name="now"/>, extending any active mark.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="durationSeconds">How long the mark lasts, in seconds.</param>
    /// <param name="now">World time, in seconds.</param>
    /// <returns>True if the mark was applied or extended.</returns>
    private bool Tag(WorldArc arc, double durationSeconds, double now)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (durationSeconds <= 0 || !double.IsFinite(durationSeconds) || !double.IsFinite(now))
        {
            return false;
        }

        ArcMotion motion = _motions[arc.Index];
        if (_arcs[arc.Index].Destroyed || motion.Health is { Life: ArcLife.Dead })
        {
            return false;
        }

        motion.TaggedUntil = Math.Max(motion.TaggedUntil, now + durationSeconds);
        return true;
    }

    /// <summary>Whether an ARC is marked by Tracker Rounds at <paramref name="now"/>.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="now">World time, in seconds.</param>
    /// <returns>True while live and before its mark expires.</returns>
    public bool IsTagged(WorldArc arc, double now)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return !IsWreck(arc) && !_arcs[arc.Index].Destroyed && now < _motions[arc.Index].TaggedUntil;
    }

    /// <summary>Builds a tag-count update on an ARC's ability system component.</summary>
    /// <param name="removed">Tags to remove.</param>
    /// <param name="added">Tags to add.</param>
    /// <returns>The content block for the ARC's ability system.</returns>
    public static ActorContentBlock TagChangeContent(IReadOnlyList<NetGameplayTag> removed, IReadOnlyList<NetGameplayTag> added)
    {
        GameplayTagCountDelta delta = new(removed, added);
        BitWriter writer = new();
        delta.Write(writer);
        return ActorContentBlock.OfFields(s_tagFields.Count, new ActorFieldPayload(s_tagContainerField, writer.ToArray(), writer.Length));
    }
}
