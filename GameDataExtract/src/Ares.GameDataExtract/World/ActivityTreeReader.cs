using System.Collections.Immutable;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>The loot groups of a map's activity trees.</summary>
/// <param name="Spawners">The groups that pick which dynamic loot spawners run.</param>
/// <param name="Carryables">The groups that pick which spawners of carried objects run.</param>
/// <param name="CrashedArcs">The groups that pick which spawners of crashed ARCs run.</param>
/// <param name="LootValues">The groups that pick which points of interest get another loot value.</param>
internal sealed record ActivityTreeLoot(ImmutableArray<DynamicLootGroupEntry> Spawners, ImmutableArray<DynamicLootGroupEntry> Carryables,
    ImmutableArray<DynamicLootGroupEntry> CrashedArcs, ImmutableArray<DynamicLootValueGroup> LootValues);

/// <summary>
/// Reads the loot groups of a map's activity trees: the <c>UActivityNode</c> trees under the root each activity area
/// names. An area's whole tree is in the area's own level, which can be the persistent level or a generated cell. An
/// <c>UActorSpawnerActivityContainer</c> that lists spawners of loot, of carried objects or of crashed ARCs is a <see cref="DynamicLootGroupEntry"/>, an
/// <c>USimpleActivityContainer</c> that lists points of interest whose loot value a raid sets a
/// <see cref="DynamicLootValueGroup"/>. A group gets the range of its container, the actors it lists (soft paths into the
/// map's levels), the titles of the node path from the root, the round configurations every node of the path applies to
/// (<c>ContentTags</c>), and the nodes above it that choose only some of their subnodes. Groups are ordered by level, then
/// by container export.
/// </summary>
internal sealed class ActivityTreeReader
{
    private const string SpawnerContainerClass = "UActorSpawnerActivityContainer";
    private const string SpawnerConfigStruct = "FActorSpawnerContainerConfig";
    private const string SimpleContainerClass = "USimpleActivityContainer";
    private const string LevelPrefix = ExportChains.PersistentLevel + ".";

    private static readonly PackageObjectIndex s_spawnerContainer = PackageObjectIndex.FromScriptPath("/Script/Angelscript.ActorSpawnerActivityContainer");
    private static readonly PackageObjectIndex s_simpleContainer = PackageObjectIndex.FromScriptPath("/Script/Angelscript.SimpleActivityContainer");

    private readonly string _mapPackage;
    private readonly ActivityNodeReader _nodes;
    private readonly ActivityAreaReader _areas;
    private readonly StructSchema _spawnerContainer;
    private readonly StructSchema _simpleContainer;

    /// <summary>A reader for the levels of map package <paramref name="mapPackage"/>, with the member chains of <paramref name="layouts"/>.</summary>
    /// <exception cref="InvalidDataException">A class or struct the reader needs changed.</exception>
    public ActivityTreeReader(ScriptLayouts layouts, string mapPackage)
    {
        _mapPackage = mapPackage;
        _nodes = new ActivityNodeReader(layouts);
        _areas = new ActivityAreaReader(layouts);
        ScriptMemberChain.ExpectReflected(layouts, SpawnerContainerClass, "SpawnersMin", "SpawnersMax", "SpawnerConfigs");
        ScriptMemberChain.ExpectReflected(layouts, SpawnerConfigStruct, "Spawner");
        ScriptMemberChain.ExpectReflected(layouts, SimpleContainerClass, "ActivityMin", "ActivityMax", "Actors", "Value");
        ScriptTypeSchemas schemas = layouts.Schemas();
        _spawnerContainer = schemas.Of(SpawnerContainerClass);
        _simpleContainer = schemas.Of(SimpleContainerClass);
    }

    /// <summary>The names of the round configurations <paramref name="tags"/> are for.</summary>
    /// <exception cref="InvalidDataException">A tag is no round configuration.</exception>
    public static IEnumerable<string> RoundNames(IEnumerable<string> tags) => tags.Select(tag => tag.StartsWith(RoundConfigurationAssets.ContentTagFamily, StringComparison.Ordinal)
        ? tag[RoundConfigurationAssets.ContentTagFamily.Length..]
        : throw new InvalidDataException($"{tag} is not a round configuration"));

    /// <summary>The loot groups of the activity trees in <paramref name="levels"/>.</summary>
    /// <param name="levels">The map package and its generated cells.</param>
    /// <param name="spawners">The map's loot spawner table (actor names must be unique).</param>
    /// <param name="carryables">The map's table of spawners of carried objects (as <paramref name="spawners"/>).</param>
    /// <param name="crashedArcs">The map's table of spawners of crashed ARCs (as <paramref name="spawners"/>).</param>
    /// <param name="lootValue">
    /// The loot value a point of interest gets when an activity sets a value on it, by actor name; null for an actor that is
    /// no point of interest whose loot value a raid sets.
    /// </param>
    /// <exception cref="InvalidDataException">A node or container does not decode, or a group is not as the loot expects.</exception>
    public ActivityTreeLoot Read(IEnumerable<CookedPackage> levels, IReadOnlyList<DynamicLootSpawner> spawners, IReadOnlyList<DynamicLootSpawner> carryables,
        IReadOnlyList<DynamicLootSpawner> crashedArcs, Func<string, int, PointOfInterestLootValue?> lootValue)
    {
        Dictionary<string, int> spawnerIndex = IndexOf(spawners);
        Dictionary<string, int> carryableIndex = IndexOf(carryables);
        Dictionary<string, int> crashedArcIndex = IndexOf(crashedArcs);
        List<DynamicLootGroupEntry> groups = [];
        List<DynamicLootGroupEntry> carryableGroups = [];
        List<DynamicLootGroupEntry> crashedArcGroups = [];
        List<DynamicLootValueGroup> values = [];
        foreach (Activity activity in levels.SelectMany(Activities))
        {
            if (activity.Container.Class == s_spawnerContainer)
            {
                PropertyBag container = ActivityNodeReader.Properties(activity.Level, activity.Container, _spawnerContainer);
                groups.AddRange(SpawnerGroup(activity, container, spawnerIndex));
                carryableGroups.AddRange(SpawnerGroup(activity, container, carryableIndex));
                crashedArcGroups.AddRange(SpawnerGroup(activity, container, crashedArcIndex));
            }
            else if (activity.Container.Class == s_simpleContainer)
            {
                PropertyBag container = ActivityNodeReader.Properties(activity.Level, activity.Container, _simpleContainer);
                int set = container.Get("Value", 0);
                if (Pick(activity, container.Get<object[]>("Actors", []), container.Get("ActivityMin", 0), container.Get("ActivityMax", 0),
                    name => lootValue(name, set) is { } value ? (Actor: name, Value: value) : ((string Actor, PointOfInterestLootValue Value)?)null) is { } pick)
                {
                    values.Add(new DynamicLootValueGroup(activity.Id, activity.Titles, activity.Rounds(), pick.Min, pick.Max,
                        [.. pick.Members.Select(member => new DynamicLootValueArea(member.Actor, member.Value))], activity.Selections()));
                }
            }
        }

        // The groups and the nodes above them are told apart by their names in the area.
        IEnumerable<string> ids = groups.Select(group => group.Id).Concat(values.Select(group => group.Id));
        return ids.GroupBy(id => id, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } repeated
            ? throw new InvalidDataException($"Several loot groups are named {repeated.Key}")
            : new ActivityTreeLoot([.. groups], [.. carryableGroups], [.. crashedArcGroups], [.. values]);
    }

    private static Dictionary<string, int> IndexOf(IReadOnlyList<DynamicLootSpawner> spawners) =>
        spawners.Index().ToDictionary(entry => entry.Item.Actor, entry => entry.Index, StringComparer.Ordinal);

    /// <summary>The group a spawner container makes of the spawners of one table, by actor name; none when it lists none of them.</summary>
    private IEnumerable<DynamicLootGroupEntry> SpawnerGroup(Activity activity, PropertyBag container, Dictionary<string, int> spawners)
    {
        IEnumerable<object> listed = container.Get<object[]>("SpawnerConfigs", []).Cast<PropertyBag>().Select(config => config.Get<object>("Spawner", SoftObjectPath.Null));
        return Pick(activity, listed, container.Get("SpawnersMin", 0), container.Get("SpawnersMax", 0), name => spawners.TryGetValue(name, out int index) ? index : (int?)null) is { } pick
            ? [new DynamicLootGroupEntry(activity.Id, activity.Titles, activity.Rounds(), pick.Min, pick.Max, [.. pick.Members.Distinct().Order()], activity.Selections())]
            : [];
    }

    /// <summary>The activity containers under the roots of a level's activity areas, in export order.</summary>
    /// <exception cref="InvalidDataException">A node does not decode, or the tree is malformed.</exception>
    public IEnumerable<Activity> Activities(CookedPackage level)
    {
        SortedDictionary<int, Activity> activities = [];
        foreach (int root in _areas.Roots(level))
        {
            Collect(root, []);
        }

        return activities.Values;

        void Collect(int index, ImmutableArray<(string Name, ActivityNode Node)> above)
        {
            ZenExport export = index >= 0 && index < level.Exports.Count && level.Exports[index].Class == ActivityNodeReader.ScriptClass
                ? level.Exports[index]
                : throw new InvalidDataException($"{level.Name}: an activity area or node lists an object that is not an activity node");
            string name = ActivityAreaReader.NameInArea(level, export);
            if (above.Select(node => node.Name).Contains(name, StringComparer.Ordinal))
            {
                throw new InvalidDataException($"{level.Name}: the activity node {name} is below itself");
            }

            ImmutableArray<(string Name, ActivityNode Node)> path = above.Add((name, _nodes.Read(level, export)));
            foreach ((int position, int container) in path[^1].Node.Activities.Index())
            {
                if (!activities.TryAdd(container, new Activity(level, level.Exports[container], position, path)))
                {
                    throw new InvalidDataException($"{level.Name}: the activity container {level.Exports[container].Name} of {name} is listed twice");
                }
            }

            foreach (int subnode in path[^1].Node.Subnodes)
            {
                Collect(subnode, path);
            }
        }
    }

    /// <summary>
    /// The range and members of a container among the actors it lists: those <paramref name="member"/> knows, or
    /// <see langword="null"/> when it knows none.
    /// </summary>
    private (int Min, int Max, T[] Members)? Pick<T>(Activity activity, IEnumerable<object> listed, int min, int max, Func<string, T?> member)
        where T : struct
    {
        T?[] members = [.. listed.Cast<SoftObjectPath>().Select(path => ActorName(activity, path) is { } name ? member(name) : null)];
        T[] known = [.. members.OfType<T>()];
        if (known.Length == 0)
        {
            return null;
        }

        if (activity.Path.Any(entry => entry.Node.ActivationEvent is not null))
        {
            throw new InvalidDataException($"{activity.Id}: a node on its path waits for a session event, which a loot group cannot");
        }

        // Only a container that takes everything it lists may drop its actors of other kinds.
        (int fewest, int most) = known.Length == members.Length ? (min, max)
            : min == members.Length && max == members.Length ? (known.Length, known.Length)
            : throw new InvalidDataException($"{activity.Id}: a container that lists what a raid spawns and other actors picks only some of them");
        return fewest >= 0 && fewest <= most && most <= known.Length
            ? (fewest, most, known)
            : throw new InvalidDataException($"{activity.Id}: container range {fewest}-{most} of {known.Length}");
    }

    /// <summary>The name of the map's actor <paramref name="path"/> leads to, or <see langword="null"/> for none.</summary>
    private string? ActorName(Activity activity, SoftObjectPath path) => path.IsNull ? null
        : MapCells.IsLevel(path.PackageName, _mapPackage) && path.SubPath.Length > LevelPrefix.Length && path.SubPath.StartsWith(LevelPrefix, StringComparison.Ordinal)
            ? path.SubPath[LevelPrefix.Length..]
            : throw new InvalidDataException($"{activity.Id}: {path.Path} is not an actor of the map");
}
