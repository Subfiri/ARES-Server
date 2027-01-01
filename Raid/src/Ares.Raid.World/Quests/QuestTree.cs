using System.Collections.Immutable;
using Ares.Common.Game.Quests;

namespace Ares.Raid.World.Quests;

/// <summary>
/// One player's way through a quest's goals during a raid: which goals are open, and what of them the player keeps. A goal is
/// open while the groups it is in are; in a sequence, once the one before it is done. A group to be done in one raid starts
/// anew in every raid until it is done, and the player keeps nothing of one they did not finish.
/// </summary>
public sealed class QuestTree
{
    private readonly Branch _root;

    /// <summary>Starts a quest in a raid.</summary>
    /// <param name="quest">The quest's id.</param>
    /// <param name="root">Its goals.</param>
    /// <param name="amounts">What the player has of them, by the goals' ids; one that is missing starts at 0.</param>
    /// <param name="map">Asset id of the raid's map, see <see cref="RaidGoal.Of"/>.</param>
    /// <param name="condition">Asset id of the raid's map condition, see <see cref="RaidGoal.Of"/>.</param>
    public QuestTree(int quest, QuestGoal root, IReadOnlyDictionary<int, int> amounts, long? map = null, long? condition = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(amounts);
        Quest = quest;
        _root = new Branch(root, amounts, map, condition);
        Goals = [.. _root.Goals];
        foreach (GoalProgress goal in Unfinished(_root, extracted: true).Where(goal => goal.Goal.Kind != RaidGoalKind.Own))
        {
            goal.Set(0, 0);
        }

        Update();
    }

    // How far a part of the tree is, the least first: a group that needs all its parts is as far as the least of them.
    private enum Completion
    {
        Open,

        // Done as long as the player gets out of the raid.
        Held,

        Secured,
    }

    /// <summary>The quest's id.</summary>
    public int Quest { get; }

    /// <summary>Its goals, in the tree's order, without the groups.</summary>
    public ImmutableArray<GoalProgress> Goals { get; }

    /// <summary>Opens and closes the goals after an amount changed.</summary>
    /// <returns>Whether that opened or closed any.</returns>
    internal bool Update()
    {
        IReadOnlySet<int> passed = _root.Node.Passed(id => Goals.First(goal => goal.Goal.Id == id).Total);
        foreach (GoalProgress goal in Goals.Where(goal => goal.Goal.NotCounted))
        {
            int amount = passed.Contains(goal.Goal.Id) ? goal.Goal.Amount : 0;
            _ = goal.Set(amount, amount);
        }

        return Open(_root, open: true);
    }

    /// <summary>What the player keeps of the goals the raid counts.</summary>
    /// <param name="extracted">Whether the player got out of the raid; else only what is secured counts.</param>
    /// <returns>The goals and the amounts. Those of a group that had to be done in this raid and was not are left out.</returns>
    public IEnumerable<(RaidGoal Goal, int Amount)> Kept(bool extracted)
    {
        HashSet<GoalProgress> lost = [.. Unfinished(_root, extracted)];
        return Goals.Where(goal => goal.Goal is { Kind: not RaidGoalKind.Own, NotCounted: false } && !lost.Contains(goal)).Select(goal => (goal.Goal, extracted ? goal.Total : goal.Secured));
    }

    // The goals of the groups that have to be done in one raid and are not.
    private static IEnumerable<GoalProgress> Unfinished(Branch branch, bool extracted) =>
        !branch.Node.InOneRaid ? branch.Children.SelectMany(child => Unfinished(child, extracted))
        : branch.Completion < (extracted ? Completion.Held : Completion.Secured) ? branch.Goals
        : [];

    // Whether that changed what is open.
    private static bool Open(Branch branch, bool open)
    {
        if (branch.Goal is { } goal)
        {
            bool before = goal.Open;
            goal.Open = open && goal.Secured < goal.Goal.Amount;
            return goal.Open != before;
        }

        bool done = branch.Completion != Completion.Open;
        bool begun = branch.Children.Any(child => child.Begun);

        // In a sequence, whether the last part before the current one is done; optional ones hold nothing up. The client asks no
        // more than that either: a part can be open before others that come before the last one are done.
        bool reached = true;
        bool changed = false;
        foreach (Branch child in branch.Children)
        {
            changed |= Open(child, open && branch.Node.Kind switch
            {
                QuestGoalKind.AnyOf or QuestGoalKind.NOf => !done || child.Completion != Completion.Open,
                QuestGoalKind.AnyOfExclusive => !begun || child.Begun,
                QuestGoalKind.Sequence => reached,
                _ => true,
            });
            if (!child.Node.Optional)
            {
                reached = child.Completion != Completion.Open;
            }
        }

        return changed;
    }

    // A part of the tree: a goal, or a group with its parts.
    private sealed class Branch
    {
        public Branch(QuestGoal node, IReadOnlyDictionary<int, int> amounts, long? map, long? condition)
        {
            Node = node;
            Goal = node.Kind == QuestGoalKind.Atomic ? new GoalProgress(RaidGoal.Of(node, map, condition), amounts.GetValueOrDefault(node.Id)) : null;
            Children = [.. node.Children.Select(child => new Branch(child, amounts, map, condition))];
        }

        public QuestGoal Node { get; }

        public GoalProgress? Goal { get; }

        public ImmutableArray<Branch> Children { get; }

        public IEnumerable<GoalProgress> Goals => Goal is not null ? [Goal] : Children.SelectMany(child => child.Goals);

        public bool Begun => Goals.Any(goal => goal.Total > 0);

        public Completion Completion => Node.Kind switch
        {
            QuestGoalKind.Atomic => Goal!.Secured >= Goal.Goal.Amount ? Completion.Secured : Goal.Total >= Goal.Goal.Amount ? Completion.Held : Completion.Open,
            QuestGoalKind.AnyOf or QuestGoalKind.AnyOfExclusive => Children.Max(child => child.Completion),

            // As far as the last of those needed, the furthest first.
            QuestGoalKind.NOf => Children.Select(child => child.Completion).OrderDescending().ElementAt(Node.RequiredCount - 1),
            _ => Children.Where(child => !child.Node.Optional).Select(child => child.Completion).DefaultIfEmpty(Completion.Secured).Min(),
        };
    }
}
