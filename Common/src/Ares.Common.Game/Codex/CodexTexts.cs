using System.Text.Json.Serialization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Codex;

/// <summary>The words of a category, a part of one, an entry or a text in one language; null for what it does not have.</summary>
/// <param name="Title">The title.</param>
/// <param name="Preview">The line about it.</param>
/// <param name="Text">The words of a text.</param>
public sealed record CodexWords(
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("preview")] string? Preview = null,
    [property: JsonPropertyName("text")] string? Text = null);

/// <summary>
/// The words of the Codex, by language (<c>content/codex-texts.json</c>) and by the id of what they are of. Every text exists in
/// English; what another language leaves out is shown in English.
/// </summary>
public sealed class CodexTexts
{
    /// <summary>The language every text exists in.</summary>
    public const string English = "en";

    // The client shows nothing for a key that starts like this and has no text, and any other key as it is.
    private const string KeyStart = "l0c4l1z3d_codex_";

    private readonly Dictionary<string, IReadOnlyDictionary<int, CodexWords?>> _languages;

    internal CodexTexts(IReadOnlyDictionary<string, IReadOnlyDictionary<int, CodexWords?>?> languages, Func<string, AresContentException> invalid)
    {
        if (!languages.ContainsKey(English))
        {
            throw invalid($"must have the language {English}");
        }

        if (languages.Keys.GroupBy(language => language, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1) is { } repeated)
        {
            throw invalid($"has the language {repeated.Key} twice");
        }

        _languages = languages.ToDictionary(language => language.Key, language => language.Value ?? throw invalid($"{language.Key} must have an object of texts by id"),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The languages there are texts in.</summary>
    public IEnumerable<string> Languages => _languages.Keys;

    /// <summary>The texts of a language, by the keys the definitions have for them (<see cref="CodexDefinition.Table"/>).</summary>
    /// <param name="language">The language, such as <c>pt-BR</c>. One without texts gets the English ones.</param>
    /// <returns>Each key with its English text and what stands for it.</returns>
    public IReadOnlyList<(string Key, string English, string Text)> Of(string? language)
    {
        IReadOnlyDictionary<int, CodexWords?> texts = _languages.GetValueOrDefault(language ?? English) ?? _languages[English];
        List<(string Key, string English, string Text)> result = [];
        foreach ((int id, CodexWords? english) in _languages[English])
        {
            CodexWords? words = texts.GetValueOrDefault(id);
            Add(TitleKey(id), english?.Title, words?.Title);
            Add(PreviewKey(id), english?.Preview, words?.Preview);
            Add(TextKey(id), english?.Text, words?.Text);
        }

        return result;

        void Add(string key, string? english, string? translation)
        {
            if (!string.IsNullOrEmpty(english))
            {
                result.Add((key, english, string.IsNullOrEmpty(translation) ? english : translation));
            }
        }
    }

    /// <summary>The Codex with the keys of its texts.</summary>
    internal static CodexTable WithKeys(CodexTable codex)
    {
        return new CodexTable([.. codex.Categories.Select(Category)]);

        static CodexCategory Category(CodexCategory category) => category with
        {
            Title = TitleKey(category.Id),
            PreviewText = PreviewKey(category.Id),
            SubCategories = [.. category.SubCategories.Select(Subcategory)],
        };

        static CodexSubcategory Subcategory(CodexSubcategory subcategory) => subcategory with
        {
            Title = TitleKey(subcategory.Id),
            PreviewText = PreviewKey(subcategory.Id),
            Entries = [.. subcategory.Entries.Select(Entry)],
        };

        static CodexEntry Entry(CodexEntry entry) => entry with
        {
            Title = TitleKey(entry.Id),
            PreviewText = PreviewKey(entry.Id),
            Blocks = [.. entry.Blocks.Select(block => block with { TextEntries = [.. block.TextEntries.Select(text => text with { Text = TextKey(text.Id) })] })],
        };
    }

    /// <summary>Checks that everything in the Codex has a title or words, and that every text belongs to something in it.</summary>
    /// <exception cref="AresContentException">A text is missing in English, or names nothing of the Codex.</exception>
    internal void Check(CodexDefinition codex, Func<string, AresContentException> invalid)
    {
        IReadOnlyDictionary<int, CodexWords?> english = _languages[English];
        CodexSubcategory[] subcategories = [.. codex.Table.Categories.SelectMany(category => category.SubCategories)];
        HashSet<int> titled =
        [
            .. codex.Table.Categories.Select(category => category.Id), .. subcategories.Select(subcategory => subcategory.Id),
            .. subcategories.SelectMany(subcategory => subcategory.Entries).Select(entry => entry.Id),
        ];
        if (titled.Where(id => string.IsNullOrWhiteSpace(english.GetValueOrDefault(id)?.Title)).Cast<int?>().FirstOrDefault() is { } untitled)
        {
            throw invalid($"{English} must have a title for {untitled} of {AresContent.CodexFile}");
        }

        if (codex.ById.Keys.Where(id => string.IsNullOrWhiteSpace(english.GetValueOrDefault(id)?.Text)).Cast<int?>().FirstOrDefault() is { } wordless)
        {
            throw invalid($"{English} must have a text for {wordless} of {AresContent.CodexFile}");
        }

        foreach ((string language, IReadOnlyDictionary<int, CodexWords?> texts) in _languages)
        {
            if (texts.Keys.Where(id => !titled.Contains(id) && !codex.ById.ContainsKey(id)).Cast<int?>().FirstOrDefault() is { } unknown)
            {
                throw invalid($"{language} has texts for {unknown}, which {AresContent.CodexFile} does not have");
            }
        }
    }

    private static string TitleKey(int id) => $"{KeyStart}{id}_title";

    private static string PreviewKey(int id) => $"{KeyStart}{id}_preview";

    private static string TextKey(int id) => $"{KeyStart}{id}_text";
}
