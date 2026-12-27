using Ares.Common.Game.Loot;
using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.World.Loot;

/// <summary>The loot containers of a map that do not stand on prop sockets, and which of them a raid may spawn.</summary>
/// <param name="Groups">Dynamic loot groups: each picks some of its spawners when its round runs.</param>
/// <param name="Placed">Container actors the map places.</param>
/// <param name="SpawnerClassEnabled">Whether a spawner may place a container of a class (by class path).</param>
/// <param name="SpawnerCount">Containers a spawner places per run when it does not set its own <see cref="DynamicLootSpawner.Count"/>.</param>
/// <param name="AtStart">Spawners that run in every raid (<see cref="DynamicLootSpawner.RunsAtStart"/>); null for none.</param>
public sealed record FreeStandingLoot(
    IReadOnlyList<DynamicLootGroup> Groups,
    IReadOnlyList<PlacedLootContainer> Placed,
    Func<string, bool> SpawnerClassEnabled,
    int SpawnerCount,
    IReadOnlyList<DynamicLootSpawner>? AtStart = null)
{
    /// <summary>A map's spawners and placed containers, with the spawner classes and spawner count of the spawn settings.</summary>
    /// <param name="map">The map's data.</param>
    /// <param name="spawn">The spawn settings.</param>
    /// <returns>The containers.</returns>
    public static FreeStandingLoot Of(MapData map, LootSpawnSettings spawn)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(spawn);
        IReadOnlyList<DynamicLootGroup> groups = spawn.BuriesAll
            ? [.. map.DynamicLootGroups.Select(group => group.Spawners.All(Buries) ? group with { Min = group.Spawners.Count, Max = group.Spawners.Count } : group)]
            : map.DynamicLootGroups;
        return new FreeStandingLoot(groups, map.PlacedLoot, spawn.SpawnerClasses.Contains, spawn.SpawnerCount,
            [.. map.DynamicLootSpawners.Where(spawner => spawner.RunsAtStart)]);

        static bool Buries(DynamicLootSpawner spawner) => spawner.Classes.All(entry => BuriedLootClasses.IsContainer(entry.Class));
    }

    /// <summary>No free-standing containers.</summary>
    public static FreeStandingLoot None { get; } = new([], [], _ => false, 0);

    /// <summary>Every spawner that can run, each once: those that run in every raid, then those of the groups, in group order.</summary>
    public IReadOnlyList<DynamicLootSpawner> Spawners => [.. (AtStart ?? []).Concat(Groups.SelectMany(group => group.Spawners)).Distinct()];
}

/// <summary>A container a dynamic loot spawner places when it runs.</summary>
/// <param name="Class">Container class path.</param>
/// <param name="Location">World location.</param>
/// <param name="Rotation">World rotation in degrees.</param>
public readonly record struct DynamicLootPlacement(string Class, Vector3D Location, Rotator Rotation);

/// <summary>Which dynamic loot spawners run in a raid and what they place, and which areas get another loot value.</summary>
public static class DynamicLootRuns
{
    /// <summary>Whether a round takes the content for some rounds: its query matches their tags. An empty query takes everything.</summary>
    /// <param name="rounds">The rounds the content is for: tags below <see cref="RoundConfigurationAssets.ContentTagFamily"/>.</param>
    /// <param name="round">The round's content query.</param>
    /// <returns>True when the content belongs to the round.</returns>
    public static bool InRound(IReadOnlyList<string> rounds, GameplayTagQuery round)
    {
        ArgumentNullException.ThrowIfNull(rounds);
        ArgumentNullException.ThrowIfNull(round);
        return round.Parse() is null || round.Matches([.. rounds.Select(name => RoundConfigurationAssets.ContentTagFamily + name)]);
    }

    /// <summary>
    /// The groups of a round that activate. A group belongs to the round when the round's content query takes one of its
    /// <see cref="IDynamicLootActivity.Rounds"/> (<see cref="InRound"/>). A partial choice of subnodes above it (<see cref="IDynamicLootActivity.ParentSelections"/>)
    /// picks once per raid a uniform number in [Min, Max] (at most the node's children) of its children by a shuffle;
    /// a group whose child on the way down was not picked stays inactive. A node's children are told apart by the
    /// first path entry where its groups differ; children without groups of their own count towards
    /// <see cref="DynamicLootSelection.Of"/>.
    /// </summary>
    /// <typeparam name="T">The kind of group.</typeparam>
    /// <param name="groups">The map's groups.</param>
    /// <param name="round">The round's content query.</param>
    /// <param name="random">The raid's random numbers.</param>
    /// <returns>The active groups, in the order given.</returns>
    public static IReadOnlyList<T> ActiveGroups<T>(IReadOnlyList<T> groups, GameplayTagQuery round, Random random)
        where T : IDynamicLootActivity
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(round);
        ArgumentNullException.ThrowIfNull(random);
        List<T> inRound = [.. groups.Where(group => InRound(group.Rounds, round))];
        Dictionary<string, (int Depth, HashSet<string> Picked)> choices = new(StringComparer.Ordinal);
        foreach (IGrouping<string, (DynamicLootSelection Selection, T Group)> node in inRound
            .SelectMany(group => group.ParentSelections.Select(selection => (Selection: selection, Group: group)))
            .GroupBy(entry => entry.Selection.Node, StringComparer.Ordinal))
        {
            DynamicLootSelection selection = node.First().Selection;
            List<IReadOnlyList<string>> paths = [.. node.Select(entry => entry.Group.Path)];
            int depth = ChildDepth(paths);
            string[] children = [.. paths.Select(path => Child(path, depth)).Distinct(StringComparer.Ordinal)];
            int count = Math.Min(random.Next(selection.Min, selection.Max + 1), selection.Of);
            int[] positions = [.. Enumerable.Range(0, Math.Max(selection.Of, children.Length))];
            random.Shuffle(positions);
            HashSet<string> picked = new(StringComparer.Ordinal);
            for (int child = 0; child < children.Length; child++)
            {
                if (Array.IndexOf(positions, child) < count)
                {
                    picked.Add(children[child]);
                }
            }

            choices[node.Key] = (depth, picked);
        }

        return [.. inRound.Where(group => group.ParentSelections.All(selection => Chosen(group, selection)))];

        bool Chosen(T group, DynamicLootSelection selection)
        {
            (int depth, HashSet<string> picked) = choices[selection.Node];
            return picked.Contains(Child(group.Path, depth));
        }
    }

    /// <summary>
    /// The spawners that run in a round: each active group (<see cref="ActiveGroups"/>) picks a uniform number in
    /// [Min, Max] (at most its spawner count) of its spawners by a shuffle. A spawner picked by several groups runs once.
    /// </summary>
    /// <param name="groups">The map's groups.</param>
    /// <param name="round">The round's content query.</param>
    /// <param name="random">The raid's random numbers.</param>
    /// <returns>The spawners that run, in the order they were picked.</returns>
    public static IReadOnlyList<DynamicLootSpawner> Pick(IReadOnlyList<DynamicLootGroup> groups, GameplayTagQuery round, Random random) =>
        [.. ActiveGroups(groups, round, random).SelectMany(group => Members(group, group.Spawners, random)).Distinct()];

    /// <summary>
    /// The map's areas with the loot values of a raid: each active group (<see cref="ActiveGroups"/>) picks a uniform number
    /// in [Min, Max] of its areas by a shuffle and gives each its value; the other areas keep the map's.
    /// </summary>
    /// <param name="areas">The map's points of interest.</param>
    /// <param name="groups">The map's loot value groups.</param>
    /// <param name="round">The round's content query.</param>
    /// <param name="random">The raid's random numbers.</param>
    /// <returns>The areas, in the order given.</returns>
    public static IReadOnlyList<PointOfInterest> WithLootValues(IReadOnlyList<PointOfInterest> areas, IReadOnlyList<DynamicLootValueGroup> groups, GameplayTagQuery round, Random random)
    {
        ArgumentNullException.ThrowIfNull(areas);
        Dictionary<string, PointOfInterestLootValue> values = new(StringComparer.Ordinal);
        foreach (DynamicLootValueArea area in ActiveGroups(groups, round, random).SelectMany(group => Members(group, group.Areas, random)))
        {
            values[area.Actor] = area.LootValue;
        }

        return values.Count == 0 ? areas : [.. areas.Select(area => values.TryGetValue(area.Actor, out PointOfInterestLootValue value) ? area with { LootValue = value } : area)];
    }

    /// <summary>
    /// What a spawner places when it runs: its count of containers, each with a class drawn by weight. At points it places
    /// at most one container per point, drawn by weight among the points this run has not used; a container at the spawner's
    /// only point gets a random yaw when the spawner randomises the rotation, one at a point of a list keeps the point's.
    /// In volumes it looks for a place for each (<see cref="LootVolumePlacer"/>). In a round one of its
    /// <see cref="DynamicLootSpawner.RoundOptions"/> is for, the first such option gives the classes and the count.
    /// </summary>
    /// <param name="spawner">The spawner.</param>
    /// <param name="round">The round's content query.</param>
    /// <param name="defaultCount">Containers it places when neither it nor its round option sets a count.</param>
    /// <param name="volumes">Finds places in volumes; null when the raid has no collision, where no volume has a place.</param>
    /// <param name="random">The raid's random numbers.</param>
    /// <param name="withoutPlace">Containers of the count that found no place in the volumes.</param>
    /// <returns>The placements.</returns>
    public static IReadOnlyList<DynamicLootPlacement> Run(DynamicLootSpawner spawner, GameplayTagQuery round, int defaultCount, LootVolumePlacer? volumes, Random random, out int withoutPlace)
    {
        ArgumentNullException.ThrowIfNull(spawner);
        ArgumentNullException.ThrowIfNull(random);
        DynamicLootRoundOption? option = spawner.RoundOptions?.FirstOrDefault(candidate => InRound(candidate.Rounds, round));
        IReadOnlyList<DynamicLootClass> classes = option?.Classes ?? spawner.Classes;
        int count = (option is null ? spawner.Count : option.Count) ?? defaultCount;
        withoutPlace = 0;
        List<DynamicLootPlacement> placements = [];
        if (spawner.VolumePlacement is { } placement)
        {
            for (int actor = 0; actor < count; actor++)
            {
                string type = classes[Weighted(classes.Select(entry => entry.Weight), random)].Class;
                if (volumes?.Find(placement, spawner.RandomRotation, random) is { } found)
                {
                    placements.Add(new DynamicLootPlacement(type, found.Location, found.Rotation));
                }
                else
                {
                    withoutPlace++;
                }
            }

            return placements;
        }

        List<DynamicLootPoint> points = [.. spawner.Points];
        bool turns = spawner.RandomRotation && points.Count == 1;
        for (int actor = 0; actor < count && points.Count > 0; actor++)
        {
            DynamicLootClass type = classes[Weighted(classes.Select(entry => entry.Weight), random)];
            int index = Weighted(points.Select(point => point.Weight), random);
            DynamicLootPoint point = points[index];
            points.RemoveAt(index);
            Rotator rotation = turns ? point.Rotation with { Yaw = random.NextDouble() * 360 } : point.Rotation;
            placements.Add(new DynamicLootPlacement(type.Class, point.Location, rotation));
        }

        return placements;
    }

    /// <summary>An index drawn with chances proportional to the weights; the first when no weight is positive, as in the game.</summary>
    internal static int Weighted(IEnumerable<double> weights, Random random)
    {
        double[] all = [.. weights.Select(weight => Math.Max(0, weight))];
        double total = all.Sum();
        if (total <= 0)
        {
            return 0;
        }

        double roll = random.NextDouble() * total;
        for (int index = 0; index < all.Length; index++)
        {
            roll -= all[index];
            if (roll < 0)
            {
                return index;
            }
        }

        return all.Length - 1;
    }

    // The members a group picks: a uniform number in [Min, Max], at most all of them, by a shuffle.
    private static IEnumerable<T> Members<T>(IDynamicLootActivity group, IReadOnlyList<T> members, Random random)
    {
        T[] order = [.. members];
        random.Shuffle(order);
        return order.Take(Math.Min(random.Next(group.Min, group.Max + 1), order.Length));
    }

    // The path depth at which the groups under one node part into its children: the length of their common path prefix,
    // at most the last entry of the shortest path.
    private static int ChildDepth(List<IReadOnlyList<string>> paths)
    {
        int shortest = paths.Min(path => path.Count);
        int depth = 0;
        while (depth < shortest - 1 && paths.All(path => string.Equals(path[depth], paths[0][depth], StringComparison.Ordinal)))
        {
            depth++;
        }

        return depth;
    }

    private static string Child(IReadOnlyList<string> path, int depth) => path[Math.Min(depth, path.Count - 1)];
}
