using System.Collections.Immutable;
using System.Globalization;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Registry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>Reads what a quest's goal can name by id: the assets of objects, areas and photos, the ARCs, and the groups of items.</summary>
internal static class QuestTargetReader
{
    private const string AssetIdTag = "AssetId";

    /// <summary>The assets of <see cref="QuestTargetKind"/>, ordered by name (ordinal).</summary>
    /// <exception cref="InvalidDataException">The registry lists none of a kind, or one without an asset id.</exception>
    public static ImmutableArray<QuestTarget> Targets(AssetRegistry registry) =>
    [
        .. Kind(registry, QuestPlaceMembers.InteractionTargetClassPath, QuestTargetKind.Interaction)
            .Concat(Kind(registry, QuestPlaceMembers.AreaTargetClassPath, QuestTargetKind.Area))
            .Concat(Kind(registry, QuestPlaceMembers.PhotoTargetClassPath, QuestTargetKind.Photo))
            .OrderBy(target => target.Name, StringComparer.Ordinal),
    ];

    /// <summary>What goals can name the ARCs <paramref name="arcs"/> by, ordered by class path (ordinal).</summary>
    /// <exception cref="InvalidDataException">An ARC names no enemy type with an id.</exception>
    public static ImmutableArray<QuestEnemy> Enemies(ItemSources sources, IEnumerable<ArchetypeClass> arcs)
    {
        ArcBlueprints blueprints = new(sources);
        return
        [
            .. arcs.OrderBy(arc => arc.Class, StringComparer.Ordinal).Select(arc =>
            {
                ExportRef defaults = ArcBlueprints.ClassDefault(blueprints.Export(arc.Class));
                if (blueprints.ScriptHolder(defaults, QuestGroupMembers.EnemyType) is not ({ } own, { } package)
                    || sources.Packages.Reference(package, own.Get<ObjectReference>(QuestGroupMembers.EnemyType).Value) is not { } type
                    || sources.Defaults.Resolve(type).Get(QuestGroupMembers.EnemyTypeId, 0L) is not (not 0 and var id))
                {
                    throw new InvalidDataException($"{arc.Class} names no enemy type with an id");
                }

                return new QuestEnemy(arc.Class, id, blueprints.ScriptMembers(defaults).Get<string[]>(QuestGroupMembers.EnemyGroups, []));
            }),
        ];
    }

    /// <summary>The items that belong to a group, by usable index.</summary>
    /// <param name="items">The usable items.</param>
    public static ImmutableArray<QuestItemGroups> ItemGroups(IEnumerable<ItemAsset> items) =>
    [
        .. from item in items
           let groups = item.Values.Get<string[]>(QuestGroupMembers.ItemGroups, [])
           where groups.Length > 0
           select new QuestItemGroups(item.Row.TechnicalName, groups),
    ];

    private static QuestTarget[] Kind(AssetRegistry registry, string classPath, QuestTargetKind kind)
    {
        QuestTarget[] targets =
        [
            .. registry.Assets.Where(asset => asset.ClassPath == classPath).Select(asset => registry.Tags(asset).TryGetValue(AssetIdTag, out string? id)
                ? new QuestTarget(long.Parse(id, CultureInfo.InvariantCulture), asset.AssetName, kind)
                : throw new InvalidDataException($"{asset.PackageName} has no asset id in the registry")),
        ];
        return targets.Length > 0 ? targets : throw new InvalidDataException($"The registry lists no {classPath}");
    }
}
