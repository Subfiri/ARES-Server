using System.Globalization;
using Ares.Common.Game.Content;

namespace Ares.Common.Game.Store;

/// <summary>
/// The titles of the store's sections, by language (<see cref="AresContent.StoreTextsFile"/>) and section. What another language leaves out
/// is shown in English.
/// </summary>
public sealed class StoreTexts
{
    /// <summary>The language every title exists in.</summary>
    public const string English = "en";

    private readonly Dictionary<string, IReadOnlyDictionary<long, string>> _languages;

    internal StoreTexts(IReadOnlyDictionary<string, IReadOnlyDictionary<long, string>?> languages, StoreContent store, Func<string, AresContentException> invalid)
    {
        _languages = new Dictionary<string, IReadOnlyDictionary<long, string>>(StringComparer.OrdinalIgnoreCase);
        if (languages.FirstOrDefault(language => language.Value is null).Key is { } empty)
        {
            throw invalid($"has no titles for the language {empty}");
        }

        if (languages.Keys.FirstOrDefault(language => !_languages.TryAdd(language, languages[language]!)) is { } repeated)
        {
            throw invalid($"has the language {repeated} twice");
        }

        if (!_languages.TryGetValue(English, out IReadOnlyDictionary<long, string>? titles))
        {
            throw invalid($"must have the language {English}");
        }

        if (titles.Keys.Except(store.Sections.Select(section => section.SectionId)).Cast<long?>().FirstOrDefault() is { } unknown)
        {
            throw invalid($"has a title for section {unknown}, which {AresContent.StoreFile} does not have");
        }

        if (_languages.Values.SelectMany(language => language.Keys).Except(titles.Keys).Cast<long?>().FirstOrDefault() is { } nameless)
        {
            throw invalid($"must have an English title for section {nameless}");
        }
    }

    /// <summary>The key a section has for its title; empty for a section without one.</summary>
    public string Key(long section) => _languages[English].ContainsKey(section) ? TextKey(section) : "";

    /// <summary>The titles in a language, by their keys.</summary>
    /// <param name="language">The language, such as <c>pt-BR</c>. One without titles gets the English ones.</param>
    /// <returns>Each key with its English title and what stands for it.</returns>
    public IEnumerable<(string Key, string English, string Text)> Of(string? language)
    {
        IReadOnlyDictionary<long, string> english = _languages[English];
        IReadOnlyDictionary<long, string> titles = _languages.GetValueOrDefault(language ?? English) ?? english;
        return english.Select(title => (TextKey(title.Key), title.Value, titles.GetValueOrDefault(title.Key, title.Value)));
    }

    // The client shows nothing for a key that starts like this and has no text.
    private static string TextKey(long section) => string.Create(CultureInfo.InvariantCulture, $"l0c4l1z3d_store_{section}_title");
}
