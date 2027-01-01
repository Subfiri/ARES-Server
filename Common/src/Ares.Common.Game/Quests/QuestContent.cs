using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Quests;

/// <summary>Checks the quests of <c>content/quests.json</c>, <c>content/feats.json</c> and <c>content/projects.json</c>, and builds their goal trees.</summary>
internal static class QuestContent
{
    private static readonly Dictionary<string, QuestGoalKind> s_kinds = new(StringComparer.Ordinal)
    {
        [QuestObjectiveNodeKinds.Atomic] = QuestGoalKind.Atomic,
        [QuestObjectiveNodeKinds.AllOf] = QuestGoalKind.AllOf,
        [QuestObjectiveNodeKinds.AnyOf] = QuestGoalKind.AnyOf,
        [QuestObjectiveNodeKinds.AnyOfExclusive] = QuestGoalKind.AnyOfExclusive,
        [QuestObjectiveNodeKinds.Sequence] = QuestGoalKind.Sequence,
        [QuestObjectiveNodeKinds.NOf] = QuestGoalKind.NOf,
    };

    private static readonly HashSet<string> s_actions = new(StringComparer.Ordinal)
    {
        QuestActionTypes.Damage,
        QuestActionTypes.DamageInstance,
        QuestActionTypes.DamageWhileStandingOnArc,
        QuestActionTypes.Deliver,
        QuestActionTypes.DestroyConstructablePart,
        QuestActionTypes.Extract,
        QuestActionTypes.HealInstance,
        QuestActionTypes.Interact,
        QuestActionTypes.KillEnemy,
        QuestActionTypes.MaxDamage,
        QuestActionTypes.MultiKill,
        QuestActionTypes.Obtain,
        QuestActionTypes.Photo,
        QuestActionTypes.Ping,
        QuestActionTypes.ReceiveDamage,
        QuestActionTypes.VisitPoi,
    };

    /// <summary>The checked quests with their English texts, in the order of the file.</summary>
    /// <exception cref="AresContentException">A quest contradicts itself or another one.</exception>
    internal static IReadOnlyList<QuestDefinition> Resolve(IReadOnlyList<QuestDescription?> file, QuestTexts texts, Func<string, AresContentException> invalid)
    {
        // Looked for first, since everything after this reads the lists.
        if (file.Select((quest, index) => (index, List: NullIn(quest))).FirstOrDefault(quest => quest.List is not null) is { List: { } list } empty)
        {
            throw invalid($"has a null in the {list}, at quest number {empty.index + 1}");
        }

        QuestDescription[] descriptions = [.. file.OfType<QuestDescription>().Select(texts.WithEnglish)];
        if (descriptions.GroupBy(quest => quest.GameAssetId).FirstOrDefault(group => group.Key == 0 || group.Count() > 1) is { } repeated)
        {
            throw invalid($"defines quest {repeated.Key} twice, or it is 0");
        }

        if (descriptions.SelectMany(quest => quest.QuestObjectiveNodes).GroupBy(node => node.GameAssetId).FirstOrDefault(group => group.Key == 0 || group.Count() > 1) is { } shared)
        {
            throw invalid($"defines goal {shared.Key} twice, or it is 0");
        }

        QuestDefinition[] quests = [.. descriptions.Select(quest => Quest(quest, problem => invalid($"quest {quest.GameAssetId} {problem}")))];
        CheckOrder(descriptions, invalid);
        return Array.AsReadOnly(quests);
    }

    // The list with a null in it, or null when there is none.
    private static string? NullIn(QuestDescription? quest)
    {
        return quest is null ? "list of quests"
            : Holds(quest.QuestObjectiveNodes) ? "questObjectiveNodes"
            : quest.QuestObjectiveNodes.Any(node => Holds(node.Action?.Parameters)) ? "parameters"
            : Holds(quest.QuestEdges) ? "questEdges"
            : new[] { quest.AcceptRewardPackage, quest.CompleteRewardPackage, quest.OptionalsCompleteRewardPackage }.Any(package => Holds(package?.RewardedItems)) ? "rewardedItems"
            : null;

        static bool Holds(IEnumerable<object?>? list) => list?.Contains(null) == true;
    }

    private static QuestDefinition Quest(QuestDescription quest, Func<string, AresContentException> invalid)
    {
        if (string.IsNullOrWhiteSpace(quest.Title))
        {
            throw invalid($"must have an English title in {AresContent.QuestTextsFile}");
        }

        QuestRewardPackage?[] rewards = [quest.AcceptRewardPackage, quest.CompleteRewardPackage, quest.OptionalsCompleteRewardPackage];
        if (rewards.Any(package => package?.RewardedItems?.Any(item => item.GameAssetId == 0 || item.Amount <= 0) == true))
        {
            throw invalid("must give positive amounts of items");
        }

        if (rewards.Any(package => package?.RandomRewards.Pools is [_, ..]))
        {
            throw invalid("has random rewards, which are not supported yet");
        }

        if (quest.Cadence == QuestCadences.Project)
        {
            if (quest is not { AutoAccept: true, AutoComplete: false, Hidden: false } || quest.QuestEdges.Count > 0 || quest.OptionalsCompleteRewardPackage is not null
                || quest.AcceptRewardPackage.RewardedItems is [_, ..])
            {
                throw invalid("is one of a project: of hidden, autoAccept and autoComplete it must set autoAccept alone, wait for no quest, and give only a completeRewardPackage");
            }
        }
        else if (quest.AutoAccept != quest.Hidden || quest is { Hidden: true, AutoComplete: false })
        {
            throw invalid("must set all of hidden, autoAccept and autoComplete, or none, or autoComplete alone: players accept every quest they see themselves");
        }

        if (quest is { Hidden: false, AutoComplete: true, OptionalsCompleteRewardPackage.RewardedItems: [_, ..] })
        {
            throw invalid("sets autoComplete and has a reward for optional goals, which is not supported yet");
        }

        if (quest.Hidden && rewards.Any(package => package?.RewardedItems is [_, ..]))
        {
            throw invalid("is hidden and has rewards, which is not supported yet");
        }

        Dictionary<int, QuestObjectiveNode> nodes = quest.QuestObjectiveNodes.ToDictionary(node => node.GameAssetId);
        Dictionary<int, QuestGoal> goals = [];
        HashSet<int> seen = [];
        QuestGoal root = Goal(quest.RootObjectiveGameAssetId);
        // Each of them would count the same items, but they can be handed in only once.
        if (goals.Values.Where(goal => goal.Action?.Type == QuestActionTypes.Deliver).GroupBy(goal => goal.Action!.Number(QuestParameters.Item))
                .FirstOrDefault(item => item.Count() > 1) is { } repeated)
        {
            throw invalid($"has more than one {QuestActionTypes.Deliver} goal for item {repeated.Key}");
        }

        // The game gets the definition without the marks, which it does not know.
        QuestDescription sent = quest with { QuestObjectiveNodes = [.. quest.QuestObjectiveNodes.Select(node => node with { NotCounted = false })] };
        return goals.Count == nodes.Count ? new QuestDefinition(sent, root, goals.AsReadOnly())
            : throw invalid($"has goal {nodes.Keys.First(id => !goals.ContainsKey(id))}, which no group holds");

        QuestGoal Goal(int id)
        {
            // A goal that comes up twice is in two groups, or in itself.
            if (!seen.Add(id) || !nodes.TryGetValue(id, out QuestObjectiveNode? node))
            {
                throw invalid($"names goal {id}, which it does not have or which another group holds too");
            }

            if (!s_kinds.TryGetValue(node.Kind, out QuestGoalKind kind))
            {
                throw invalid($"goal {id} has the unknown kind {node.Kind} (known: {string.Join(", ", s_kinds.Keys)})");
            }

            if (node.RoundConstraint is not (QuestRoundConstraints.Unspecified or QuestRoundConstraints.InOneRound))
            {
                throw invalid($"goal {id} has the unknown roundConstraint {node.RoundConstraint}");
            }

            if (kind == QuestGoalKind.Atomic ? node.Action is null || node.ChildGameAssetIds.Count > 0 : node.Action is not null || node.ChildGameAssetIds.Count == 0)
            {
                throw invalid($"goal {id} must have an action and no children, or children and no action as a group");
            }

            if (kind == QuestGoalKind.NOf ? node.RequiredCount < 1 || node.RequiredCount > node.ChildGameAssetIds.Count : node.RequiredCount != 0)
            {
                throw invalid($"goal {id} must have a requiredCount from 1 to its number of children as {QuestObjectiveNodeKinds.NOf}, and 0 as anything else");
            }

            QuestAction? action = node.Action is { } described ? Action(id, described, invalid) : null;
            if (node.NotCounted && action is not { CountsOwnedItems: false })
            {
                throw invalid($"goal {id} is notCounted, which only a goal that counts in raids can be");
            }

            // Only a raid completes a quest that nobody hands in, and accepting one that raids can't count.
            if ((quest.Hidden && node.NotCounted) || ((quest.AutoComplete || quest.Cadence == QuestCadences.Project) && action is { CountsOwnedItems: true }))
            {
                throw invalid($"is {(quest.Hidden ? "hidden" : quest.AutoComplete ? "autoComplete" : "of a project")}, but raids don't count its goal {id}");
            }

            QuestGoal goal = new(id, kind, action, [.. node.ChildGameAssetIds.Select(Goal)], node.RequiredCount,
                node.RoundConstraint == QuestRoundConstraints.InOneRound, node.Hidden, node.Optional)
            {
                NotCounted = node.NotCounted,
            };
            goals.Add(id, goal);
            return goal;
        }
    }

    /// <summary>What a goal asks for, checked.</summary>
    internal static QuestAction Action(int goal, QuestObjectiveAction action, Func<string, AresContentException> invalid)
    {
        if (!s_actions.Contains(action.Type))
        {
            throw invalid($"goal {goal} has the unknown action {action.Type} (known: {string.Join(", ", s_actions)})");
        }

        if (action.Amount <= 0)
        {
            throw invalid($"goal {goal} must have a positive amount");
        }

        Dictionary<string, string> parameters = new(StringComparer.Ordinal);
        foreach ((string name, string value) in action.Parameters)
        {
            if (value is not ("" or QuestParameters.True or QuestParameters.False) && !long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
            {
                throw invalid($"goal {goal} has the parameter {name} with the value {value}, which is no whole number, true or false");
            }

            if (!parameters.TryAdd(name, value))
            {
                throw invalid($"goal {goal} has the parameter {name} twice");
            }
        }

        QuestAction result = new(action.Type, action.Amount, action.MapIds, parameters.AsReadOnly());
        return result.CountsOwnedItems && result.Number(QuestParameters.Item) == 0 ? throw invalid($"goal {goal} must name an item in the parameter {QuestParameters.Item}") : result;
    }

    // Every quest must open at some point: its prerequisites exist, and none waits for itself.
    private static void CheckOrder(IReadOnlyList<QuestDescription> quests, Func<string, AresContentException> invalid)
    {
        HashSet<int> known = [.. quests.Select(quest => quest.GameAssetId)];
        foreach (QuestDescription quest in quests)
        {
            if (quest.QuestEdges.FirstOrDefault(edge => !known.Contains(edge.QuestGameAssetId) || edge.RequiredState != QuestStatuses.Completed) is { } wrong)
            {
                throw invalid($"quest {quest.GameAssetId} waits for quest {wrong.QuestGameAssetId} in state {wrong.RequiredState}: it must be a quest of this file, in state {QuestStatuses.Completed}");
            }
        }

        List<QuestDescription> waiting = [.. quests];
        HashSet<int> opened = [];
        while (waiting.Count > 0)
        {
            QuestDescription[] next = [.. waiting.Where(quest => quest.QuestEdges.All(edge => opened.Contains(edge.QuestGameAssetId)))];
            if (next.Length == 0)
            {
                throw invalid($"quest {waiting[0].GameAssetId} never opens: the quests before it wait for each other");
            }

            opened.UnionWith(next.Select(quest => quest.GameAssetId));
            _ = waiting.RemoveAll(quest => opened.Contains(quest.GameAssetId));
        }
    }
}
