using System.Text.Json.Serialization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Quests;

/// <summary>The words of a quest in one language; null for what the language leaves out.</summary>
/// <param name="Title">The name.</param>
/// <param name="Description">What the trader says about it.</param>
/// <param name="Goals">The lines of its goals and groups, by id.</param>
public sealed record QuestText(
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("description")] string? Description = null,
    [property: JsonPropertyName("goals")] IReadOnlyDictionary<int, QuestGoalText?>? Goals = null);

/// <summary>The lines of a goal or group; <c>{0}</c> in them stands for the goal's amount.</summary>
/// <param name="Title">Its line.</param>
/// <param name="Description">More about it, shown when the mouse is on it, and its line when it has no title.</param>
public sealed record QuestGoalText(
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("description")] string? Description = null);

/// <summary>
/// The words of the quests, by language (<c>content/quest-texts.json</c>). English is the main language: quest definitions carry
/// the English words, and every other language is a translation of those. What a language leaves out is shown in English.
/// </summary>
public sealed class QuestTexts
{
    /// <summary>The language every text exists in.</summary>
    public const string English = "en";

    private readonly Dictionary<string, IReadOnlyDictionary<int, QuestText?>> _languages;

    internal QuestTexts(IReadOnlyDictionary<string, IReadOnlyDictionary<int, QuestText?>?> languages, Func<string, AresContentException> invalid)
    {
        if (!languages.ContainsKey(English))
        {
            throw invalid($"must have the language {English}");
        }

        if (languages.Keys.GroupBy(language => language, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1) is { } repeated)
        {
            throw invalid($"has the language {repeated.Key} twice");
        }

        _languages = languages.ToDictionary(language => language.Key, language => language.Value ?? throw invalid($"{language.Key} must have an object of texts by quest"),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The texts of <paramref name="quests"/> in a language: each English text of their definitions with what stands for it.
    /// Goals that share an English line share its first translation too.
    /// </summary>
    /// <param name="quests">The quests.</param>
    /// <param name="language">The language, such as <c>pt-BR</c>. One without texts gets the English ones.</param>
    public IReadOnlyDictionary<string, string> Translations(IEnumerable<QuestDefinition> quests, string? language)
    {
        ArgumentNullException.ThrowIfNull(quests);
        IReadOnlyDictionary<int, QuestText?> texts = _languages.GetValueOrDefault(language ?? English) ?? _languages[English];
        Dictionary<string, string> result = new(StringComparer.Ordinal);
        foreach (QuestDefinition quest in quests)
        {
            QuestText? text = texts.GetValueOrDefault(quest.Id);
            Add(quest.Description.Title, text?.Title);
            Add(quest.Description.Description, text?.Description);
            foreach (QuestObjectiveNode node in quest.Description.QuestObjectiveNodes)
            {
                QuestGoalText? goal = text?.Goals?.GetValueOrDefault(node.GameAssetId);
                Add(node.Title, goal?.Title);
                Add(node.Description, goal?.Description);
            }
        }

        return result;

        void Add(string english, string? translation)
        {
            if (english.Length > 0 && (!result.TryGetValue(english, out string? known) || known == english))
            {
                result[english] = string.IsNullOrEmpty(translation) ? english : translation;
            }
        }
    }

    /// <summary>The definition with its English texts. Texts the file leaves out stay as the definition has them.</summary>
    internal QuestDescription WithEnglish(QuestDescription quest)
    {
        if (_languages[English].GetValueOrDefault(quest.GameAssetId) is not { } text)
        {
            return quest;
        }

        return quest with
        {
            Title = text.Title ?? quest.Title,
            Description = text.Description ?? quest.Description,
            QuestObjectiveNodes = [.. quest.QuestObjectiveNodes.Select(node => text.Goals?.GetValueOrDefault(node.GameAssetId) is { } goal
                ? node with { Title = goal.Title ?? node.Title, Description = goal.Description ?? node.Description }
                : node)],
        };
    }

    /// <summary>Checks that every text belongs to a quest and goal there is.</summary>
    /// <exception cref="AresContentException">A text names an unknown quest or goal.</exception>
    internal void Check(IReadOnlyList<QuestDefinition> quests, Func<string, AresContentException> invalid)
    {
        Dictionary<int, QuestDefinition> byId = quests.ToDictionary(quest => quest.Id);
        foreach ((string language, IReadOnlyDictionary<int, QuestText?> texts) in _languages)
        {
            foreach ((int id, QuestText? text) in texts)
            {
                if (!byId.TryGetValue(id, out QuestDefinition? quest))
                {
                    throw invalid($"{language} has texts for quest {id}, which none of {AresContent.QuestsFile}, {AresContent.FeatsFile} and {AresContent.ProjectsFile} has");
                }

                if (text?.Goals?.Keys.Where(goal => !quest.Goals.ContainsKey(goal)).Cast<int?>().FirstOrDefault() is { } unknown)
                {
                    throw invalid($"{language} has a text for goal {unknown}, which quest {id} does not have");
                }
            }
        }
    }
}
