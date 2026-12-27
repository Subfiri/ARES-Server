using Ares.Raid.World.Quests;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>What a player's client is told about their quests (<see cref="PlayerQuestLog"/>).</summary>
public sealed partial class WorldState
{
    // A goal's amounts go into the smallest numbers that hold them.
    private static readonly (long Most, string Keys, string Totals, string Secured, Func<int, object?> Amount)[] s_goalLists =
    [
        (1, PropertyNames.BoolObjectiveKeys, PropertyNames.BoolObjectiveTotalProgresses, PropertyNames.BoolObjectiveSecuredProgresses, static amount => amount > 0),
        (byte.MaxValue, PropertyNames.SmallObjectiveKeys, PropertyNames.SmallObjectiveTotalProgresses, PropertyNames.SmallObjectiveSecuredProgresses,
            static amount => (ulong)amount),
        (ushort.MaxValue, PropertyNames.MediumObjectiveKeys, PropertyNames.MediumObjectiveTotalProgresses, PropertyNames.MediumObjectiveSecuredProgresses,
            static amount => (ushort)amount),
        (long.MaxValue, PropertyNames.LargeObjectiveKeys, PropertyNames.LargeObjectiveTotalProgresses, PropertyNames.LargeObjectiveSecuredProgresses,
            static amount => (uint)amount),
    ];

    /// <summary>Names the controller's component that says how far the player's quests are.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports.</returns>
    public ObjectExports QuestExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new ObjectExports([
            new DynamicActorExport(player.Controller),
            new StableSubobjectExport(player.Quests, player.Controller, PlayerClasses.QuestComponent, Replication.Catalog.Class(ClassPaths.PioneerPlayerQuestComponent).Checksum),
        ]);
    }

    /// <summary>
    /// How far the goals of a player's quests are. A client reads which goals there are only once, so each list always has the
    /// same goals in the same order, and the first time all of it goes out together. Goals the lists have no room for are left
    /// out (<see cref="QuestGoalsLeftOut"/>).
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="goals">All goals the client is told of, in an order that stays.</param>
    /// <param name="shown">The amounts the client was last sent of each goal; null for a client that has none yet.</param>
    /// <returns>The component's content; null when nothing changed.</returns>
    public StableSubobjectContent? QuestAmounts(WorldPlayer player, IReadOnlyList<GoalProgress> goals, IReadOnlyList<(int Total, int Secured)>? shown)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(goals);
        Dictionary<string, object?> values = [];
        foreach (IGrouping<int?, (int Index, GoalProgress Goal)> list in goals.Index().Zip(ListsOf(goals)).GroupBy(entry => entry.Second, entry => entry.First))
        {
            if (list.Key is not { } index)
            {
                continue;
            }

            (_, string keys, string totals, string secured, Func<int, object?> amount) = s_goalLists[index];
            if (shown is null)
            {
                values[keys] = list.Select(object? (entry) => (long)entry.Goal.Goal.Id).ToArray();
            }

            if (shown is null || list.Any(entry => shown[entry.Index].Total != entry.Goal.Total))
            {
                values[totals] = list.Select(entry => amount(entry.Goal.Total)).ToArray();
            }

            if (shown is null || list.Any(entry => shown[entry.Index].Secured != entry.Goal.Secured))
            {
                values[secured] = list.Select(entry => amount(entry.Goal.Secured)).ToArray();
            }
        }

        return values.Count == 0 ? null : new StableSubobjectContent(player.Quests, Replication.Encode(ClassPaths.PioneerPlayerQuestComponent, values));
    }

    /// <summary>How many of a player's goals their client is not told of (<see cref="QuestAmounts"/>), because its lists are full.</summary>
    /// <param name="goals">The goals.</param>
    /// <returns>The number.</returns>
    public static int QuestGoalsLeftOut(IReadOnlyList<GoalProgress> goals)
    {
        ArgumentNullException.ThrowIfNull(goals);
        return ListsOf(goals).Count(static list => list is null);
    }

    // The list each goal goes into; null when all that could hold it are full. A full list leaves the goal to the next one with
    // larger numbers: the client takes a goal from any of them.
    private static int?[] ListsOf(IReadOnlyList<GoalProgress> goals)
    {
        int[] sizes = new int[s_goalLists.Length];
        return [.. goals.Select(goal => ListOf(goal.Goal.Amount))];

        int? ListOf(int needed)
        {
            int? free = Enumerable.Range(0, sizes.Length).Where(list => needed <= s_goalLists[list].Most && sizes[list] < PropertyCodec.MaxArrayElements)
                .Select(static list => (int?)list).FirstOrDefault();
            if (free is { } index)
            {
                sizes[index]++;
            }

            return free;
        }
    }
}
