using System.Globalization;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// Which quests a player has, and how far they are. A quest opens once every quest before it is completed; the client gets the
/// open ones, the accepted ones and the completed ones, and hears nothing of the others. A hidden quest
/// (<see cref="QuestDefinition.IsHidden"/>) counts as accepted from the moment it opens, and is saved once a raid got it further.
/// </summary>
internal sealed class QuestBook(IReadOnlyList<QuestDefinition> quests)
{
    private const string NoETag = "ares-host-quest";

    private readonly Dictionary<int, QuestDefinition> _byId = quests.ToDictionary(quest => quest.Id);

    /// <summary>The state the player has a quest in, see <see cref="QuestStatuses"/>; null while it is not open.</summary>
    internal static string? State(IReadOnlyList<PlayerQuestState> saved, QuestDefinition quest) =>
        saved.FirstOrDefault(state => state.QuestId == quest.Id)?.State
        ?? (!quest.Prerequisites.All(before => saved.Any(state => state.QuestId == before && state.State == QuestStatuses.Completed)) ? null
            : quest.IsHidden ? QuestStatuses.Accepted : QuestStatuses.Awaiting);

    /// <summary>The player's quests as the client gets them, in the order of the definitions.</summary>
    internal IReadOnlyList<QuestState> Project(long userId, IReadOnlyList<PlayerQuestState> saved)
    {
        Dictionary<int, PlayerQuestState> byQuest = saved.ToDictionary(state => state.QuestId);
        return [.. quests.Select(quest => State(saved, quest) is { } status ? Projected(quest, status) : null).OfType<QuestState>()];

        QuestState Projected(QuestDefinition quest, string status)
        {
            PlayerQuestState? state = byQuest.GetValueOrDefault(quest.Id);
            // Only completed quests are named as the ones before it: an operator can hand out a quest whose turn has not come.
            return new QuestState(
                quest.Id,
                InstanceId(userId, quest.Id),
                status,
                [.. Goals(quest, state).Select(goal => new QuestObjectiveState(goal.Amount, goal.GoalId))],
                [.. quest.Prerequisites.Where(before => byQuest.GetValueOrDefault(before)?.State == QuestStatuses.Completed)
                    .Select(before => new QuestInstanceEdge(InstanceId(userId, before), QuestStatuses.Completed))],
                state?.ETag ?? NoETag,
                0,
                state?.UpdatedAt ?? 0);
        }
    }

    /// <summary>The quest the player's instance id <paramref name="instanceId"/> stands for, or null. Never a hidden one, which players can't change.</summary>
    internal QuestDefinition? Find(long userId, string? instanceId) =>
        string.IsNullOrWhiteSpace(instanceId)
            ? null
            : quests.FirstOrDefault(quest => !quest.IsHidden && string.Equals(InstanceId(userId, quest.Id), instanceId, StringComparison.OrdinalIgnoreCase));

    /// <summary>What the client hears when <paramref name="quest"/> moved on from <paramref name="before"/> to <paramref name="after"/>: its state, the goals that got further and the quests that opened.</summary>
    internal QuestChanges Changes(long userId, QuestDefinition quest, IReadOnlyList<PlayerQuestState> before, IReadOnlyList<PlayerQuestState> after)
    {
        string instance = InstanceId(userId, quest.Id);
        PlayerQuestState state = after.First(changed => changed.QuestId == quest.Id);
        Dictionary<int, int> known = (before.FirstOrDefault(old => old.QuestId == quest.Id)?.Goals ?? []).ToDictionary(goal => goal.GoalId, goal => goal.Amount);
        ILookup<bool, ChangedQuestObjective> goals = Goals(quest, state).Where(goal => known.GetValueOrDefault(goal.GoalId) != goal.Amount)
            .ToLookup(goal => known.ContainsKey(goal.GoalId), goal => new ChangedQuestObjective(instance, goal.Amount, goal.GoalId));
        return new QuestChanges(
            [.. quests.Where(other => other.Id != quest.Id && State(before, other) is null && State(after, other) is not null)
                .Select(other => new CreatedQuest(InstanceId(userId, other.Id), other.Id, State(after, other)!, NoETag, 0, state.UpdatedAt))],
            [new UpdatedQuest(instance, state.State, state.ETag, state.UpdatedAt)],
            [.. goals[false]],
            [.. goals[true]]);
    }

    /// <summary>
    /// The goals a done quest was done with: of a group that needs only some of its nodes the first done ones, and optional ones
    /// only when they are done.
    /// </summary>
    internal static IEnumerable<QuestGoal> DoneBy(QuestGoal goal, Func<int, int> amountOf) => goal.Kind switch
    {
        QuestGoalKind.Atomic => [goal],
        QuestGoalKind.AllOf or QuestGoalKind.Sequence => goal.Children.Where(child => !child.Optional || child.IsDone(amountOf)).SelectMany(child => DoneBy(child, amountOf)),
        _ => goal.Children.Where(child => child.IsDone(amountOf)).Take(Math.Max(goal.RequiredCount, 1)).SelectMany(child => DoneBy(child, amountOf)),
    };

    /// <summary>
    /// An accepted quest with the goals done that raids can't count yet and whose turn has come (<see cref="QuestGoal.Passed"/>).
    /// They are never saved before the quest is completed, so that they count once raids can.
    /// </summary>
    /// <param name="state">The player's quest.</param>
    /// <param name="amountOf">How much of a goal the player has done.</param>
    internal PlayerQuestState WithPassed(PlayerQuestState state, Func<QuestGoal, int> amountOf)
    {
        if (state.State != QuestStatuses.Accepted || _byId.GetValueOrDefault(state.QuestId) is not { } quest)
        {
            return state;
        }

        IReadOnlySet<int> passed = quest.Root.Passed(goal => amountOf(quest.Goals[goal]));
        return passed.Count == 0 ? state : state with
        {
            Goals = [.. state.Goals.Where(goal => !passed.Contains(goal.GoalId)), .. passed.Select(goal => new QuestGoalAmount(goal, quest.Goals[goal].Action!.Amount))],
        };
    }

    /// <summary>The accepted quests, as a player takes them into a raid: the open hidden ones too.</summary>
    internal IReadOnlyList<AcceptedQuest> Accepted(IReadOnlyList<PlayerQuestState> saved) =>
        [.. saved.Concat(Hidden(saved)).Where(state => state.State == QuestStatuses.Accepted && _byId.ContainsKey(state.QuestId))
            .Select(state => new AcceptedQuest(state.QuestId, Goals(_byId[state.QuestId], state)))];

    /// <summary>The items the player's accepted quests want them to own.</summary>
    internal IReadOnlySet<long> WantedItems(IReadOnlyList<PlayerQuestState> saved) =>
        Accepted(saved).SelectMany(quest => _byId[quest.QuestId].Goals.Values).Select(goal => goal.Action).OfType<QuestAction>()
            .Where(action => action.CountsOwnedItems).Select(action => action.Number(QuestParameters.Item)).ToHashSet();

    /// <summary>
    /// The player's quests after a raid. Only goals of accepted quests that raids count get further, never back and never beyond
    /// what the goal asks for; anything else in <paramref name="progress"/> is left out. A hidden quest whose goals are done is
    /// completed.
    /// </summary>
    internal IReadOnlyList<PlayerQuestState> WithProgress(IReadOnlyList<PlayerQuestState> saved, IReadOnlyList<QuestProgress> progress, string etag, long updatedAt)
    {
        ILookup<int, QuestProgress> byQuest = progress.ToLookup(goal => goal.QuestId);
        return byQuest.Count == 0 ? saved : [.. saved.Concat(Hidden(saved).Where(state => byQuest.Contains(state.QuestId))).Select(Advanced)];

        PlayerQuestState Advanced(PlayerQuestState state)
        {
            if (state.State != QuestStatuses.Accepted || _byId.GetValueOrDefault(state.QuestId) is not { } quest)
            {
                return state;
            }

            Dictionary<int, int> amounts = state.Goals.ToDictionary(goal => goal.GoalId, goal => goal.Amount);
            bool changed = false;
            foreach (QuestProgress reported in byQuest[state.QuestId])
            {
                if (quest.Goals.GetValueOrDefault(reported.GoalId)?.Action is not { CountsOwnedItems: false } action)
                {
                    continue;
                }

                int amount = Math.Clamp(reported.Amount, 0, action.Amount);
                if (amount <= amounts.GetValueOrDefault(reported.GoalId))
                {
                    continue;
                }

                amounts[reported.GoalId] = amount;
                changed = true;
            }

            return !changed ? state : state with
            {
                State = quest.IsHidden && quest.Root.IsDone(amounts.GetValueOrDefault) ? QuestStatuses.Completed : QuestStatuses.Accepted,
                Goals = [.. amounts.Select(pair => new QuestGoalAmount(pair.Key, pair.Value))],
                ETag = etag,
                UpdatedAt = updatedAt,
            };
        }
    }

    // The open hidden quests no raid got further yet, which are not saved.
    private IEnumerable<PlayerQuestState> Hidden(IReadOnlyList<PlayerQuestState> saved) =>
        quests.Where(quest => quest.IsHidden && saved.All(state => state.QuestId != quest.Id) && State(saved, quest) is not null)
            .Select(quest => new PlayerQuestState(quest.Id, QuestStatuses.Accepted, [], NoETag, 0));

    // An update of the definitions can take a goal away that the player had begun.
    private static IReadOnlyList<QuestGoalAmount> Goals(QuestDefinition quest, PlayerQuestState? state) =>
        [.. (state?.Goals ?? []).Where(goal => quest.Goals.ContainsKey(goal.GoalId))];

    private static string InstanceId(long userId, int questId) => InventoryProjection.StructuralId(userId, "quests/" + questId.ToString(CultureInfo.InvariantCulture));
}
