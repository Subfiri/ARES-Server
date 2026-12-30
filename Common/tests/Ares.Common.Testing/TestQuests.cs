using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Testing;

/// <summary>Made-up quests for tests.</summary>
public static class TestQuests
{
    /// <summary>A single goal.</summary>
    /// <param name="id">The goal's id.</param>
    /// <param name="action">What to do, see <see cref="QuestActionTypes"/>.</param>
    /// <param name="amount">How often.</param>
    /// <param name="parameters">What to do it with, by name.</param>
    public static QuestObjectiveNode Goal(int id, string action, int amount = 1, params IReadOnlyList<(string Name, string Value)> parameters) =>
        new(id, QuestObjectiveNodeKinds.Atomic, [])
        {
            Action = new QuestObjectiveAction(action, amount, [], [.. parameters.Select(parameter => new QuestObjectiveParameter(parameter.Name, parameter.Value))]),
        };

    /// <summary>A group of goals.</summary>
    /// <param name="id">The group's id.</param>
    /// <param name="kind">What it is, see <see cref="QuestObjectiveNodeKinds"/>.</param>
    /// <param name="children">The ids of its nodes.</param>
    public static QuestObjectiveNode Group(int id, string kind, params IReadOnlyList<int> children) => new(id, kind, children);

    /// <summary>A quest without rewards whose goal tree starts at the first of <paramref name="nodes"/>.</summary>
    /// <param name="id">The quest's id.</param>
    /// <param name="after">The quests that come before it.</param>
    /// <param name="nodes">Its goals and groups.</param>
    public static QuestDescription Quest(int id, IReadOnlyList<int> after, params IReadOnlyList<QuestObjectiveNode> nodes) =>
        new(id, 1, nodes[0].GameAssetId, nodes, [.. after.Select(before => new QuestEdge(before, QuestStatuses.Completed))],
            new QuestRewardPackage([]), new QuestRewardPackage([]))
        {
            Title = $"Quest {id}",
            Description = $"About quest {id}",
        };

    /// <summary>A quest the player never sees, which completes itself once its goals are done.</summary>
    /// <param name="id">The quest's id.</param>
    /// <param name="after">The quests that come before it.</param>
    /// <param name="nodes">Its goals and groups.</param>
    public static QuestDescription HiddenQuest(int id, IReadOnlyList<int> after, params IReadOnlyList<QuestObjectiveNode> nodes) =>
        Quest(id, after, nodes) with { Hidden = true, AutoAccept = true, AutoComplete = true };

    /// <summary>A reward of<paramref name="items"/>, given as asset id and amount.</summary>
    public static QuestRewardPackage Reward(params IReadOnlyList<(long Item, long Amount)> items) =>
        new([.. items.Select(item => new OfferRewardedItem(item.Item, item.Amount, 1.0, [], "", 0, HideInUi: false))]);

    /// <summary>Replaces the quests of a content folder, whose own texts are the only ones.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="quests">Its new quests.</param>
    public static void Write(string directory, params IReadOnlyList<QuestDescription> quests)
    {
        File.WriteAllText(Path.Combine(directory, AresContent.QuestsFile), JsonSerializer.Serialize(quests));
        WriteTexts(directory, """{"en":{}}""");
    }

    /// <summary>Replaces the quest texts of a content folder.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="json">The new texts, by language.</param>
    public static void WriteTexts(string directory, string json) => File.WriteAllText(Path.Combine(directory, AresContent.QuestTextsFile), json);
}
