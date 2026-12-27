using System.Collections.Immutable;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;
using Q = Ares.Structs.Game.World.InteractQuestMembers;

namespace Ares.GameDataExtract.World;

/// <summary>Reads what the interactions of an object or class count as for quests (<see cref="QuestInteraction"/>).</summary>
/// <param name="sources">The packages and script layouts.</param>
internal sealed class QuestInteractionReader(MapRuleSources sources)
{
    private const int MaxDepth = 32;

    private readonly Dictionary<string, bool> _limits = new(StringComparer.Ordinal);
    private readonly Dictionary<string, QuestItemSpawn?> _scripts = new(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="export"/> is a component that ties interactions to quests.</summary>
    public bool IsQuestComponent(ZenExport export) => sources.Packages.ScriptPath(export.Class) is Q.ClassPath or Q.ItemSpawnClassPath or Q.NonReplicatingClassPath;

    /// <summary>A Blueprint class and the Blueprint classes it derives from.</summary>
    /// <exception cref="InvalidDataException">A super class cannot be resolved, or there are too many.</exception>
    public IReadOnlyList<ExportRef> Chain(ExportRef type)
    {
        List<ExportRef> chain = [type];
        while (chain[^1] is { Export.Super.Kind: PackageObjectKind.PackageImport } level)
        {
            chain.Add(chain.Count < MaxDepth && sources.Packages.Resolve(level.Package, level.Export.Super) is { } super
                ? super
                : throw new InvalidDataException($"{type.Path}: the classes it derives from cannot be followed"));
        }

        return chain;
    }

    /// <summary>The interactions that count for a quest, by component name.</summary>
    /// <param name="owner">The object or class, for errors.</param>
    /// <param name="type">Its Blueprint class; null for a script class.</param>
    /// <param name="components">Its quest components. Several may be about the same interaction; one that limits it is enough.</param>
    /// <param name="interaction">Finds an interaction of the object by name.</param>
    /// <param name="location">Where an interaction is, if anywhere.</param>
    /// <exception cref="InvalidDataException">A component does not decode, or limits an interaction the object does not have, or gives an item for one that counts for nothing.</exception>
    public QuestInteraction[] Read(string owner, ExportRef? type, IEnumerable<ExportRef> components, Func<string, ExportRef?> interaction,
        Func<ExportRef, Vector3D?> location)
    {
        SortedDictionary<string, List<ExportRef>> uses = new(StringComparer.Ordinal);
        Dictionary<string, QuestItemSpawn> items = new(StringComparer.Ordinal);
        foreach (ExportRef component in components)
        {
            ExportRef[] quests = QuestAssets.Of(sources, component);
            QuestItemSpawn? item = sources.Packages.ScriptPath(component.Export.Class) == Q.ItemSpawnClassPath ? Item(component) : null;
            foreach (string target in Targets(component))
            {
                if (item is not null && !items.TryAdd(target, item))
                {
                    throw new InvalidDataException($"{component.Path} is not the only one that gives an item for {target}");
                }

                if (quests.Length == 0)
                {
                    continue;
                }

                if (!uses.TryGetValue(target, out List<ExportRef>? known))
                {
                    uses[target] = known = [];
                }

                known.AddRange(quests);
            }
        }

        // The graph does not say which interaction it answers, which only matters when there are several.
        if (uses.Count > 0 && type is { } script && ScriptItem(script) is { } given)
        {
            items[items.Count == 0 && uses.Count == 1 ? uses.Keys.First() : throw new InvalidDataException($"{owner} gives an item for one of several interactions")] = given;
        }

        return items.Keys.FirstOrDefault(target => !uses.ContainsKey(target)) is { } uncounted
            ? throw new InvalidDataException($"{owner} gives an item for {uncounted}, which counts for no quest")
            : [.. uses.Select(use => Interaction(owner, use.Key, use.Value, items.GetValueOrDefault(use.Key), interaction, location))];
    }

    private QuestInteraction Interaction(string owner, string name, List<ExportRef> assets, QuestItemSpawn? item, Func<string, ExportRef?> interaction,
        Func<ExportRef, Vector3D?> location)
    {
        ImmutableArray<string> quests = [.. assets.Select(quest => quest.Export.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (!assets.Any(IsLimited))
        {
            return new QuestInteraction(name, quests, Limited: false, Item: item);
        }

        ExportRef component = interaction(name) ?? throw new InvalidDataException($"{owner} has no {name}, which its quest component limits");
        return new QuestInteraction(name, quests, Limited: true, location(component), BunkerInteractionReader.Read(sources, component), item);
    }

    private QuestItemSpawn? ScriptItem(ExportRef type)
    {
        if (!_scripts.TryGetValue(type.Path, out QuestItemSpawn? item))
        {
            _scripts[type.Path] = item = Chain(type).Select(level => QuestItemScript.Item(sources.Packages, level)).FirstOrDefault(found => found is not null);
        }

        return item;
    }

    private QuestItemSpawn? Item(ExportRef component)
    {
        // A class can leave the item to its objects.
        if (sources.Nearest(component, Q.SpawnedItem) is not ({ } values, { } package) || values.Get(Q.SpawnedItem, default(ObjectReference)) is not { IsNull: false } reference)
        {
            return null;
        }

        ExportRef item = sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{component.Path} gives an item no container has");
        return new QuestItemSpawn(item.Export.Name, sources.Members(component, Q.SpawnedAmount).Get(Q.SpawnedAmount, Q.DefaultSpawnedAmount));
    }

    private bool IsLimited(ExportRef quest)
    {
        if (!_limits.TryGetValue(quest.Path, out bool limited))
        {
            _limits[quest.Path] = limited = sources.Members(quest, Q.LimitsToQuestHavers).Get(Q.LimitsToQuestHavers, false);
        }

        return limited;
    }

    private string[] Targets(ExportRef component)
    {
        string[] targets = sources.Nearest(component, Q.TargetInteractions) is not { } stored ? [] :
        [
            .. stored.Values.Get<object[]>(Q.TargetInteractions, []).Cast<PropertyBag>()
                .Select(target => target.Get<PropertyBag>(Q.Selector).Get<string>(HuskClasses.SelectedComponent)),
        ];
        return targets.Length == 0 ? [Q.DefaultInteraction] : targets;
    }
}
