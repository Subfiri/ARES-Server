namespace Ares.Common.Game.Quests;

/// <summary>How much of a goal is done.</summary>
/// <param name="GoalId">The goal's node in the quest's definition.</param>
/// <param name="Amount">How much is done, above zero.</param>
public sealed record QuestGoalAmount(int GoalId, int Amount);

/// <summary>A quest a player has accepted, as they take it into a raid.</summary>
/// <param name="QuestId">The quest's definition.</param>
/// <param name="Goals">The goals with progress; the others are at zero.</param>
public sealed record AcceptedQuest(int QuestId, IReadOnlyList<QuestGoalAmount> Goals);

/// <summary>What a raid changed about a goal of an accepted quest.</summary>
/// <param name="QuestId">The quest's definition.</param>
/// <param name="GoalId">The goal's node in the definition.</param>
/// <param name="Amount">How much of the goal is done now, what was done before the raid included.</param>
public sealed record QuestProgress(int QuestId, int GoalId, int Amount);

/// <summary>Checks and copies of accepted quests and of progress on them.</summary>
public static class QuestProgressLists
{
    /// <summary>Most quests a player can work on at a time, and most goals in one quest.</summary>
    public const int Maximum = 1024;

    /// <summary>A read-only copy of <paramref name="quests"/>.</summary>
    /// <exception cref="InvalidDataException">The list is null or too long, a quest or goal appears twice, or an amount is not above zero.</exception>
    public static IReadOnlyList<AcceptedQuest> Copy(IReadOnlyList<AcceptedQuest>? quests) =>
        quests is { Count: <= Maximum } && quests.All(quest => quest is { QuestId: not 0, Goals.Count: <= Maximum }
            && quest.Goals.All(goal => goal is { GoalId: not 0, Amount: > 0 }) && quest.Goals.DistinctBy(goal => goal.GoalId).Count() == quest.Goals.Count)
        && quests.DistinctBy(quest => quest.QuestId).Count() == quests.Count
            ? Array.AsReadOnly<AcceptedQuest>([.. quests.Select(quest => quest with { Goals = Array.AsReadOnly<QuestGoalAmount>([.. quest.Goals]) })])
            : throw new InvalidDataException("Invalid accepted quests");

    /// <summary>Whether two lists hold the same quests with the same progress, in the same order.</summary>
    public static bool Same(IReadOnlyList<AcceptedQuest> left, IReadOnlyList<AcceptedQuest> right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return left.Count == right.Count && left.Zip(right).All(pair => pair.First.QuestId == pair.Second.QuestId && pair.First.Goals.SequenceEqual(pair.Second.Goals));
    }

    /// <summary>Whether the progress of a raid is well formed: no quest goal twice, every amount above zero.</summary>
    public static bool Valid(IReadOnlyList<QuestProgress>? progress) =>
        progress is { Count: <= Maximum } && progress.All(goal => goal is { QuestId: not 0, GoalId: not 0, Amount: > 0 })
        && progress.DistinctBy(goal => (goal.QuestId, goal.GoalId)).Count() == progress.Count;
}
