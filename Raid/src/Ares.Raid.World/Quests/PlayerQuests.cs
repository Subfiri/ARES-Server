using System.Collections.Immutable;
using Ares.Common.Game.Quests;

namespace Ares.Raid.World.Quests;

/// <summary>
/// The quests a player is on during a raid, until their raid ends (<see cref="Finish"/>). The raid's game loop counts
/// (<see cref="RaidQuests"/>); the end may come from another thread.
/// </summary>
public sealed class PlayerQuests
{
    private readonly Lock _lock = new();
    private readonly IReadOnlyDictionary<int, int> _brought;
    private IReadOnlyList<QuestProgress>? _final;

    /// <summary>Starts a player's quests in a raid.</summary>
    /// <param name="quests">The goals of the quests the player accepted, by the quests' ids.</param>
    /// <param name="amounts">What the player has of the goals, by their ids; one that is missing starts at 0.</param>
    /// <param name="map">Asset id of the raid's map, see <see cref="RaidGoal.Of"/>.</param>
    /// <param name="hidden">The ids of the quests the player does not see (<see cref="QuestDefinition.IsHidden"/>); null for none.</param>
    /// <param name="condition">Asset id of the raid's map condition, see <see cref="RaidGoal.Of"/>.</param>
    public PlayerQuests(IEnumerable<(int Quest, QuestGoal Goals)> quests, IReadOnlyDictionary<int, int> amounts, long? map = null, IReadOnlySet<int>? hidden = null, long? condition = null)
    {
        ArgumentNullException.ThrowIfNull(quests);
        _brought = amounts ?? throw new ArgumentNullException(nameof(amounts));
        Trees = [.. quests.Select(quest => new QuestTree(quest.Quest, quest.Goals, amounts, map, condition))];
        Goals = [.. Trees.SelectMany(tree => tree.Goals)];
        Shown = [.. Trees.Where(tree => hidden?.Contains(tree.Quest) != true).SelectMany(tree => tree.Goals)];
        Items = [.. Goals.Where(goal => goal.Goal.Kind == RaidGoalKind.Own).Select(goal => goal.Goal.Item).Distinct()];
    }

    /// <summary>Starts the quests of a player's loadout. One the server does not know is left out.</summary>
    /// <param name="known">The quests, by id.</param>
    /// <param name="accepted">The quests the player accepted, with what they have of the goals.</param>
    /// <param name="owned">How many of an item the player owns, by its id.</param>
    /// <param name="map">Asset id of the raid's map, see <see cref="RaidGoal.Of"/>.</param>
    /// <param name="condition">Asset id of the raid's map condition, see <see cref="RaidGoal.Of"/>.</param>
    /// <returns>The quests.</returns>
    public static PlayerQuests Of(IReadOnlyDictionary<int, QuestDefinition> known, IReadOnlyList<AcceptedQuest> accepted, Func<long, long> owned, long? map, long? condition = null)
    {
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(accepted);
        ArgumentNullException.ThrowIfNull(owned);
        QuestDefinition[] quests = [.. accepted.Select(quest => known.GetValueOrDefault(quest.QuestId)).OfType<QuestDefinition>()];
        Dictionary<int, int> amounts = accepted.SelectMany(quest => quest.Goals).ToDictionary(goal => goal.GoalId, goal => goal.Amount);
        foreach (QuestGoal goal in quests.SelectMany(quest => quest.Goals.Values).Where(goal => goal.Action?.CountsOwnedItems == true))
        {
            amounts[goal.Id] = (int)Math.Min(owned(goal.Action!.Number(QuestParameters.Item)), goal.Action.Amount);
        }

        return new PlayerQuests(quests.Select(quest => (quest.Id, quest.Root)), amounts, map, quests.Where(quest => quest.IsHidden).Select(quest => quest.Id).ToHashSet(), condition);
    }

    /// <summary>The quests.</summary>
    public ImmutableArray<QuestTree> Trees { get; }

    /// <summary>All their goals, in an order that stays.</summary>
    public ImmutableArray<GoalProgress> Goals { get; }

    /// <summary>Those of <see cref="Goals"/> the player's client is told of: all but the goals of hidden quests.</summary>
    public ImmutableArray<GoalProgress> Shown { get; }

    /// <summary>The ids of the items the player's goals ask them to own.</summary>
    public ImmutableArray<long> Items { get; }

    /// <summary>Goes up whenever an amount changes.</summary>
    public int Revision { get; private set; }

    /// <summary>Goes up whenever a change opens or closes a goal.</summary>
    internal int OpenRevision { get; private set; }

    /// <summary>The goals the raid counts now; none once the player's raid ended.</summary>
    internal IEnumerable<GoalProgress> Open
    {
        get
        {
            lock (_lock)
            {
                return _final is null ? Goals.Where(goal => goal.Open) : [];
            }
        }
    }

    /// <summary>The goals of which the player has another amount now than they brought into the raid.</summary>
    internal IEnumerable<GoalProgress> Changed => Goals.Where(goal => goal.Total != _brought.GetValueOrDefault(goal.Goal.Id));

    /// <summary>Changes a goal, and opens and closes those that wait for it; nothing once the player's raid ended.</summary>
    /// <param name="goal">The goal.</param>
    /// <param name="change">The change, which says whether it changed an amount.</param>
    /// <returns>Whether it did.</returns>
    internal bool Change(GoalProgress goal, Func<GoalProgress, bool> change)
    {
        lock (_lock)
        {
            if (_final is not null || !change(goal))
            {
                return false;
            }

            if (Trees.First(tree => tree.Goals.Contains(goal)).Update())
            {
                OpenRevision++;
            }

            Revision++;
            return true;
        }
    }

    /// <summary>
    /// Sets how many of an item the player owns, for all goals that ask for it: also for those that are done, since the player
    /// may lose the items again. Nothing once the player's raid ended.
    /// </summary>
    /// <param name="item">The item's id (<see cref="Items"/>).</param>
    /// <param name="total">All of them.</param>
    /// <param name="secured">Those the player keeps whatever happens.</param>
    /// <returns>Whether that changed anything.</returns>
    public bool Own(long item, long total, long secured)
    {
        int before = Revision;
        foreach (GoalProgress goal in Goals.Where(goal => goal.Goal.Kind == RaidGoalKind.Own && goal.Goal.Item == item))
        {
            Change(goal, progress => progress.Set(total, secured));
        }

        return Revision != before;
    }

    /// <summary>
    /// The player's raid ended: nothing counts after that. Getting out of it is the last thing that does. A later call changes nothing.
    /// </summary>
    /// <param name="extracted">Whether the player got out of the raid.</param>
    /// <returns>The goals that got further for good.</returns>
    public IReadOnlyList<QuestProgress> Finish(bool extracted)
    {
        lock (_lock)
        {
            if (_final is not null)
            {
                return _final;
            }

            foreach (GoalProgress goal in extracted ? Goals.Where(goal => goal is { Open: true, Goal.Kind: RaidGoalKind.Extract }) : [])
            {
                Change(goal, static progress => progress.Advance(1));
            }

            return _final =
            [
                .. Trees.SelectMany(tree => tree.Kept(extracted), (tree, kept) => new QuestProgress(tree.Quest, kept.Goal.Id, kept.Amount))
                    .Where(kept => kept.Amount > _brought.GetValueOrDefault(kept.GoalId)),
            ];
        }
    }
}
