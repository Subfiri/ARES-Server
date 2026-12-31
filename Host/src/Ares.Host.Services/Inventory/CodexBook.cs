using Ares.Common.Game.Codex;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// Which texts of the Codex a player has unlocked: those saved for them, which raids, items and operators unlocked, and those of the
/// quests they accepted or completed, which follow from their quests and are never saved.
/// </summary>
internal sealed class CodexBook(CodexDefinition codex)
{
    /// <summary>The ids of the unlocked texts.</summary>
    /// <param name="saved">The texts saved for the player.</param>
    /// <param name="quests">The player's quests.</param>
    internal IReadOnlySet<int> Unlocked(IReadOnlyList<int> saved, IReadOnlyList<PlayerQuestState> quests)
    {
        Dictionary<int, string> states = quests.ToDictionary(quest => quest.QuestId, quest => quest.State);
        return codex.Texts.Where(text => text.Quest != 0 && states.TryGetValue(text.Quest, out string? state)
            && (text.OnAccept ? state is QuestStatuses.Accepted or QuestStatuses.Completed : state == QuestStatuses.Completed)).Select(text => text.Id).Concat(saved).ToHashSet();
    }

    /// <summary>Every text with whether the player has unlocked it, as the client gets them.</summary>
    /// <param name="unlocked">The ids of the unlocked texts.</param>
    internal IReadOnlyList<CodexTextState> Project(IReadOnlySet<int> unlocked) => [.. codex.Texts.Select(text => new CodexTextState(text.Id, unlocked.Contains(text.Id)))];

    /// <summary>The texts the player can still unlock in a raid. The game itself has nothing that follows the use of an item.</summary>
    /// <param name="unlocked">The ids of the unlocked texts.</param>
    internal IReadOnlyList<int> ToFind(IReadOnlySet<int> unlocked) =>
        [.. codex.Texts.Where(text => text.Goal is { Type: not CodexObjectiveTypes.Use } && !unlocked.Contains(text.Id)).Select(text => text.Id)];

    /// <summary>The saved texts with more of them; the same list when none is new. Texts the Codex does not have are left out.</summary>
    /// <param name="saved">The texts saved for the player.</param>
    /// <param name="found">The ids of the texts to add.</param>
    internal IReadOnlyList<int> With(IReadOnlyList<int> saved, IEnumerable<int> found) =>
        found.Where(codex.ById.ContainsKey).Except(saved).ToArray() is [_, ..] added ? [.. saved, .. added] : saved;

    /// <summary>The texts that having an item unlocks.</summary>
    /// <param name="owned">The asset ids of the items the player has.</param>
    internal IEnumerable<int> FromItems(IReadOnlySet<long> owned) =>
        codex.Texts.Where(text => text.Goal is { Type: CodexObjectiveTypes.Obtain } goal && owned.Contains(goal.Item)).Select(text => text.Id);
}
