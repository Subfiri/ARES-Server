using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Codex;

/// <summary>What a player has to do once in a raid for a text of the Codex.</summary>
/// <param name="Type">What to do, see <see cref="CodexObjectiveTypes"/>.</param>
/// <param name="Target">The area, the interaction, the ARC or what to ping; 0 for anything.</param>
/// <param name="Item">The item to have, or the one it has to be done with; 0 for any.</param>
/// <param name="Raiders">Whether it is about raiders of other squads instead of ARCs.</param>
public sealed record CodexGoal(string Type, long Target, long Item, bool Raiders);

/// <summary>A text of the Codex and what unlocks it. One with neither a goal nor a quest is not known to unlock.</summary>
/// <param name="Id">The text's id.</param>
/// <param name="Entry">The name of its entry in the game's data, such as <c>codex_entry_wasp</c>.</param>
/// <param name="Goal">What to do in a raid; null for nothing.</param>
/// <param name="Quest">The quest that unlocks it; 0 for none.</param>
/// <param name="OnAccept">Whether accepting the quest is enough.</param>
public sealed record CodexTextDefinition(int Id, string Entry, CodexGoal? Goal, int Quest, bool OnAccept);

/// <summary>The Codex: what players can read about the world, and what unlocks it (<c>content/codex.json</c>).</summary>
public sealed class CodexDefinition
{
    internal CodexDefinition(CodexTable table, IReadOnlyList<CodexTextDefinition> texts)
    {
        Table = table;
        Texts = texts;
        ById = texts.ToDictionary(text => text.Id);
    }

    /// <summary>The Codex as the client gets it, its texts named by their keys (<see cref="CodexTexts"/>).</summary>
    public CodexTable Table { get; }

    /// <summary>Every text, in the order of the Codex.</summary>
    public IReadOnlyList<CodexTextDefinition> Texts { get; }

    /// <summary>The texts by id.</summary>
    public IReadOnlyDictionary<int, CodexTextDefinition> ById { get; }
}
