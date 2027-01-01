using System.Globalization;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Quests;

/// <summary>A quest of <c>content/quests.json</c>, checked, with its goals as a tree.</summary>
public sealed class QuestDefinition
{
    internal QuestDefinition(QuestDescription description, QuestGoal root, IReadOnlyDictionary<int, QuestGoal> goals)
    {
        Description = description;
        Root = root;
        Goals = goals;
    }

    /// <summary>The definition as the game's menu gets it.</summary>
    public QuestDescription Description { get; }

    /// <summary>The quest's id.</summary>
    public int Id => Description.GameAssetId;

    /// <summary>
    /// The player never sees the quest: it is accepted as soon as it opens and completed as soon as its goals are done. Other
    /// quests wait for it, so that they open with something the player does in a raid.
    /// </summary>
    public bool IsHidden => Description.Hidden;

    /// <summary>
    /// The quest is completed, and gives its reward, as soon as its goals are done: nobody hands it in. Hidden quests are, and
    /// those of the amplified research, which the player accepts at the Research Station.
    /// </summary>
    public bool CompletesItself => Description.AutoComplete;

    /// <summary>Where the goal tree starts: a group, or the only goal.</summary>
    public QuestGoal Root { get; }

    /// <summary>Every node of the goal tree, groups included, by id.</summary>
    public IReadOnlyDictionary<int, QuestGoal> Goals { get; }

    /// <summary>The quests that must be completed before this one opens.</summary>
    public IEnumerable<int> Prerequisites => Description.QuestEdges.Select(edge => edge.QuestGameAssetId);
}

/// <summary>What a node of a quest's goal tree is.</summary>
public enum QuestGoalKind
{
    /// <summary>A single goal: <see cref="QuestGoal.Action"/> says what to do.</summary>
    Atomic,

    /// <summary>A group that is done when all its nodes are.</summary>
    AllOf,

    /// <summary>A group that is done when any of its nodes is.</summary>
    AnyOf,

    /// <summary>Like <see cref="AnyOf"/>, but only the node begun first goes on.</summary>
    AnyOfExclusive,

    /// <summary>A group whose nodes are done one after the other.</summary>
    Sequence,

    /// <summary>A group that is done when <see cref="QuestGoal.RequiredCount"/> of its nodes are.</summary>
    NOf,
}

/// <summary>A node of a quest's goal tree: a goal, or a group of nodes.</summary>
/// <param name="Id">The node's id, unique over all quests.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Action">What to do; null for a group.</param>
/// <param name="Children">The nodes of a group, in order; empty for a goal.</param>
/// <param name="RequiredCount">How many nodes of an <see cref="QuestGoalKind.NOf"/> group must be done; zero otherwise.</param>
/// <param name="InOneRaid">The group must be done within one raid.</param>
/// <param name="Hidden">Not shown before its turn comes.</param>
/// <param name="Optional">The quest can be completed without it.</param>
public sealed record QuestGoal(
    int Id,
    QuestGoalKind Kind,
    QuestAction? Action,
    IReadOnlyList<QuestGoal> Children,
    int RequiredCount,
    bool InOneRaid,
    bool Hidden,
    bool Optional)
{
    /// <summary>Raids can't count the goal yet, so it counts as done once its turn comes (<see cref="Passed"/>).</summary>
    public bool NotCounted { get; init; }

    /// <summary>Asset id of the map condition a raid has to be under to count it; null for every raid. Only Trials have one.</summary>
    public long? MapCondition { get; init; }

    /// <summary>Whether the goal, or the group, is done. Optional nodes do not count for groups that need all their nodes.</summary>
    /// <param name="amountOf">How much of a goal is done, by its id.</param>
    public bool IsDone(Func<int, int> amountOf)
    {
        ArgumentNullException.ThrowIfNull(amountOf);
        return Kind switch
        {
            QuestGoalKind.Atomic => amountOf(Id) >= Action!.Amount,
            QuestGoalKind.AllOf or QuestGoalKind.Sequence => Children.All(child => child.Optional || child.IsDone(amountOf)),
            QuestGoalKind.NOf => Children.Count(child => child.IsDone(amountOf)) >= RequiredCount,
            _ => Children.Any(child => child.IsDone(amountOf)),
        };
    }

    /// <summary>The goals raids can't count yet (<see cref="NotCounted"/>) whose turn has come: they count as done.</summary>
    /// <param name="amountOf">How much of any other goal is done, by its id.</param>
    /// <returns>Their ids.</returns>
    public IReadOnlySet<int> Passed(Func<int, int> amountOf)
    {
        HashSet<int> passed = [];
        Pass(this);
        return passed;

        void Pass(QuestGoal goal)
        {
            if (goal.NotCounted)
            {
                _ = passed.Add(goal.Id);
            }

            // In a sequence, a goal's turn comes with the last one before it that is not optional.
            bool reached = true;
            foreach (QuestGoal child in goal.Children)
            {
                if (reached)
                {
                    Pass(child);
                }

                if (goal.Kind == QuestGoalKind.Sequence && !child.Optional)
                {
                    reached = child.IsDone(id => passed.Contains(id) ? int.MaxValue : amountOf(id));
                }
            }
        }
    }
}

/// <summary>What a goal asks for.</summary>
/// <param name="Type">What to do, see <see cref="QuestActionTypes"/>.</param>
/// <param name="Amount">How often, or how much; at least 1.</param>
/// <param name="MapIds">Asset ids of the maps it counts on; empty for every map.</param>
/// <param name="Parameters">What to do it with, where and how, by name, as the game writes them.</param>
public sealed record QuestAction(string Type, int Amount, IReadOnlyList<long> MapIds, IReadOnlyDictionary<string, string> Parameters)
{
    /// <summary>
    /// Whether Host counts the goal from what the player owns. Raids show such goals and never report them.
    /// </summary>
    public bool CountsOwnedItems => Type is QuestActionTypes.Deliver or QuestActionTypes.Obtain;

    /// <summary>The asset id or number of parameter <paramref name="name"/>; zero when it is missing or empty.</summary>
    public long Number(string name) =>
        Parameters.TryGetValue(name, out string? value) && long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) ? number : 0;

    /// <summary>The yes or no of parameter <paramref name="name"/>.</summary>
    /// <param name="name">The parameter.</param>
    /// <param name="missing">What it is without the parameter.</param>
    public bool Flag(string name, bool missing = false) =>
        Parameters.TryGetValue(name, out string? value) && value.Length > 0 ? value == QuestParameters.True : missing;
}

/// <summary>Names and values of <see cref="QuestAction.Parameters"/>.</summary>
public static class QuestParameters
{
    /// <summary>The item of a <see cref="QuestActionTypes.Deliver"/> or <see cref="QuestActionTypes.Obtain"/> goal, or the weapon a kill needs.</summary>
    public const string Item = "Item";

    /// <summary>The area of a <see cref="QuestActionTypes.VisitPoi"/> goal, or the one another goal has to be done in.</summary>
    public const string Area = "POIVolume";

    internal const string True = "true";

    internal const string False = "false";
}
