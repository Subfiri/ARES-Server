using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Testing;

/// <summary>A made-up Codex for tests.</summary>
public static class TestCodex
{
    private const int Category = 1_000_001;
    private const int Subcategory = 1_000_002;
    private const int Entries = 2_000_000;
    private const int Blocks = 3_000_000;

    /// <summary>A text a raid unlocks.</summary>
    /// <param name="id">The text's id.</param>
    /// <param name="type">What to do, see <see cref="CodexObjectiveTypes"/>.</param>
    /// <param name="parameters">What to do it with, by name.</param>
    public static CodexText Find(int id, string type, params IReadOnlyList<(string Name, string Value)> parameters) => new(id)
    {
        UnlockObjective = new CodexUnlockObjective(type, [.. parameters.Select(parameter => new QuestObjectiveParameter(parameter.Name, parameter.Value))]),
    };

    /// <summary>A text a quest unlocks.</summary>
    /// <param name="id">The text's id.</param>
    /// <param name="quest">The quest's id.</param>
    /// <param name="step">What to do with it, see <see cref="CodexQuestSteps"/>.</param>
    public static CodexText After(int id, int quest, string step = CodexQuestSteps.Complete) => new(id) { UnlockQuest = new CodexUnlockQuest(quest, step) };

    /// <summary>The name of the entry <see cref="Table"/> puts a text in.</summary>
    /// <param name="text">The text's id.</param>
    public static string EntryOf(int text) => $"codex_entry_{text}";

    /// <summary>A Codex with an entry for each text.</summary>
    /// <param name="texts">The texts.</param>
    public static CodexTable Table(params IReadOnlyList<CodexText> texts) => new(
    [
        new CodexCategory(Category, "category", 1, 0,
        [
            new CodexSubcategory(Subcategory, "subcategory", [.. texts.Select(text => new CodexEntry(Entries + text.Id, EntryOf(text.Id), 0, 0, [], [], [new CodexBlock(Blocks + text.Id, [text])]))]),
        ]),
    ]);

    /// <summary>Replaces the Codex of a content folder, with English words for all of it.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="texts">Its texts.</param>
    public static void Write(string directory, params IReadOnlyList<CodexText> texts) => Write(directory, Table(texts));

    /// <summary>Replaces the Codex of a content folder, with English words for all of it.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="table">The Codex.</param>
    public static void Write(string directory, CodexTable table)
    {
        CodexSubcategory[] subcategories = [.. table.Categories.SelectMany(category => category.SubCategories)];
        CodexEntry[] entries = [.. subcategories.SelectMany(subcategory => subcategory.Entries)];
        Dictionary<int, object> words = [];
        foreach (int titled in table.Categories.Select(category => category.Id).Concat(subcategories.Select(subcategory => subcategory.Id)).Concat(entries.Select(entry => entry.Id)))
        {
            words[titled] = new { title = $"Title {titled}" };
        }

        foreach (CodexText text in entries.SelectMany(entry => entry.Blocks).SelectMany(block => block.TextEntries))
        {
            words[text.Id] = new { text = $"Text {text.Id}" };
        }

        File.WriteAllText(Path.Combine(directory, AresContent.CodexFile), JsonSerializer.Serialize(table));
        WriteTexts(directory, JsonSerializer.Serialize(new Dictionary<string, object> { ["en"] = words }));
    }

    /// <summary>Replaces the words of the Codex of a content folder.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="json">The new words, by language.</param>
    public static void WriteTexts(string directory, string json) => File.WriteAllText(Path.Combine(directory, AresContent.CodexTextsFile), json);
}
