using System.Collections.Immutable;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// What the numbers in the goals of quests stand for: an asset of the maps' objects, areas and photo targets, an ARC, an item, or a
/// group of them. 0 stands for anything.
/// </summary>
/// <remarks>
/// Only the groups and parts in <see cref="QuestGroups.Ids"/> have a known number. A goal with the number of another one matches
/// nothing, like a goal for something else.
/// </remarks>
public sealed class QuestTargets
{
    /// <summary>The number of a goal that anything matches.</summary>
    public const long Anything = 0;

    private const char TagSeparator = '.';

    private readonly Dictionary<string, long> _enemies;
    private readonly Dictionary<string, HashSet<long>> _arcs;
    private readonly Dictionary<string, HashSet<long>> _items;

    internal QuestTargets(GameDataContent content)
    {
        ById = GameDataIndex.Unique(content.QuestTargets.Select(target => (target.AssetId, target)), "quest target with asset id");
        _ = GameDataIndex.Unique(content.QuestTargets.Select(target => (target.Name, target)), "quest target", StringComparer.Ordinal);
        Classes = GameDataIndex.Unique(content.QuestClasses.Select(type => (type.Class, type.Interactions)), "class that counts for quests", StringComparer.Ordinal);
        _enemies = content.QuestEnemies.ToDictionary(arc => arc.ArcClass, arc => arc.AssetId, StringComparer.Ordinal);
        _arcs = content.QuestEnemies.ToDictionary(arc => arc.ArcClass, arc => (HashSet<long>)[arc.AssetId, .. WithParents(arc.Groups)], StringComparer.Ordinal);
        _items = content.QuestItemGroups.ToDictionary(item => item.Item, item => WithParents(item.Groups).ToHashSet(), StringComparer.Ordinal);
    }

    /// <summary>The objects, areas and photo targets by asset id; none in game data older than them.</summary>
    public IReadOnlyDictionary<long, QuestTarget> ById { get; }

    /// <summary>
    /// The interactions that count for quests of the objects of each class (class path), for what a raid spawns; none in game data
    /// older than them.
    /// </summary>
    public IReadOnlyDictionary<string, ImmutableArray<QuestInteraction>> Classes { get; }

    /// <summary>The enemy type of an ARC.</summary>
    /// <param name="arcClass">The ARC's class path.</param>
    /// <returns>Its asset id; null for a class the game data does not know.</returns>
    public long? EnemyOf(string arcClass) => _enemies.TryGetValue(arcClass, out long enemy) ? enemy : null;

    /// <summary>Whether a goal's number stands for an ARC, by its enemy type or a group it belongs to.</summary>
    /// <param name="goal">The number.</param>
    /// <param name="arcClass">The ARC's class path.</param>
    /// <returns>True when it does; false for a class the game data does not know, unless the goal takes anything.</returns>
    public bool IsArc(long goal, string arcClass) => goal == Anything || (_arcs.TryGetValue(arcClass, out HashSet<long>? ids) && ids.Contains(goal));

    /// <summary>Whether a goal's number stands for an item, by itself or a group it belongs to.</summary>
    /// <param name="goal">The number.</param>
    /// <param name="item">The item.</param>
    /// <returns>True when it does.</returns>
    public bool IsItem(long goal, ItemDefinition item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return goal == Anything || goal == item.AssetId || goal == item.BaseAssetId || item.QualityAssetIds.Contains(goal)
            || (_items.TryGetValue(item.TechnicalName, out HashSet<long>? groups) && groups.Contains(goal));
    }

    /// <summary>Whether a goal's number stands for a part of an ARC, by one of its tags; the parents of a tag do not count.</summary>
    /// <param name="goal">The number.</param>
    /// <param name="tags">The part's tags.</param>
    /// <returns>True when it does.</returns>
    public static bool IsPart(long goal, IEnumerable<string> tags) =>
        goal == Anything || tags.Any(tag => QuestGroups.Ids.TryGetValue(tag, out long id) && id == goal);

    // The known numbers of the groups and of the groups they are in.
    private static IEnumerable<long> WithParents(IEnumerable<string> groups)
    {
        foreach (string group in groups)
        {
            for (int end = group.Length; end > 0; end = group.LastIndexOf(TagSeparator, end - 1))
            {
                if (QuestGroups.Ids.TryGetValue(group[..end], out long id))
                {
                    yield return id;
                }
            }
        }
    }
}
