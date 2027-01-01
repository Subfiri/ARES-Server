using System.Globalization;
using System.Text.Json.Serialization;
using Ares.Common.Game.Content;

namespace Ares.Common.Game.Trials;

/// <summary>The words of the Trials and ranks in one language.</summary>
/// <param name="Trials">The words of each Trial, by id.</param>
/// <param name="Ranks">The words of each rank, by id.</param>
internal sealed record TrialLanguage(
    [property: JsonPropertyName("trials")] IReadOnlyDictionary<int, TrialText?>? Trials = null,
    [property: JsonPropertyName("ranks")] IReadOnlyDictionary<long, TrialText?>? Ranks = null);

/// <summary>The words of a Trial or a rank; null for what there is none of.</summary>
/// <param name="Title">The name of a rank.</param>
/// <param name="Description">What to do for a Trial; the name of a rank again.</param>
/// <param name="LongDescription">More about a Trial.</param>
internal sealed record TrialText(
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("description")] string? Description = null,
    [property: JsonPropertyName("longDescription")] string? LongDescription = null);

/// <summary>
/// The words of the Trials and ranks, by language (<see cref="AresContent.TrialTextsFile"/>). Every Trial has an English description and
/// every rank an English title; what another language leaves out is shown in English.
/// </summary>
public sealed class TrialTexts
{
    /// <summary>The language every text exists in.</summary>
    public const string English = "en";

    private readonly Dictionary<string, Dictionary<string, string>> _languages;

    internal TrialTexts(IReadOnlyDictionary<string, TrialLanguage?> languages, TrialContent content, Func<string, AresContentException> invalid)
    {
        _languages = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        HashSet<int> trials = [.. content.All.Select(trial => trial.Id)];
        HashSet<long> ranks = [.. content.Ranks.Select(rank => rank.Id)];
        foreach ((string language, TrialLanguage? texts) in languages)
        {
            if (texts is null || texts.Trials?.Values.Contains(null) == true || texts.Ranks?.Values.Contains(null) == true)
            {
                throw invalid($"has no texts for {language}, or for one of its Trials or ranks");
            }

            if (texts.Trials?.Keys.Any(trial => !trials.Contains(trial)) == true || texts.Ranks?.Keys.Any(rank => !ranks.Contains(rank)) == true)
            {
                throw invalid($"{language} has texts for a Trial or rank {AresContent.TrialsFile} does not have");
            }

            if (!_languages.TryAdd(language, Words(texts).Where(word => !string.IsNullOrEmpty(word.Text)).ToDictionary(word => word.Key, word => word.Text!, StringComparer.Ordinal)))
            {
                throw invalid($"has the language {language} twice");
            }
        }

        if (!_languages.TryGetValue(English, out Dictionary<string, string>? english)
            || trials.Any(trial => !english.ContainsKey(TrialKey(trial, DescriptionPart))) || ranks.Any(rank => !english.ContainsKey(RankKey(rank, TitlePart))))
        {
            throw invalid($"must have the language {English}, with a description of every Trial and a title of every rank");
        }
    }

    private const string TitlePart = "title";
    private const string DescriptionPart = "description";
    private const string LongPart = "long";

    /// <summary>The key of what to do for a Trial.</summary>
    public static string Description(int trial) => TrialKey(trial, DescriptionPart);

    /// <summary>The key of more about a Trial; empty for nothing.</summary>
    public string LongDescription(int trial) => Known(TrialKey(trial, LongPart));

    /// <summary>The key of a rank's name.</summary>
    public static string RankTitle(long rank) => RankKey(rank, TitlePart);

    /// <summary>The key of the text below a rank's name; empty for none.</summary>
    public string RankDescription(long rank) => Known(RankKey(rank, DescriptionPart));

    /// <summary>What to do for a Trial, in English.</summary>
    public string EnglishDescription(int trial) => _languages[English][Description(trial)];

    /// <summary>The name of a rank, in English.</summary>
    public string EnglishRank(long rank) => _languages[English][RankTitle(rank)];

    /// <summary>The texts in a language, by their keys.</summary>
    /// <param name="language">The language, such as <c>pt-BR</c>. One without texts gets the English ones.</param>
    /// <returns>Each key with its English text and what stands for it.</returns>
    public IEnumerable<(string Key, string English, string Text)> Of(string? language)
    {
        Dictionary<string, string> texts = _languages.GetValueOrDefault(language ?? English) ?? _languages[English];
        return _languages[English].Select(text => (text.Key, text.Value, texts.GetValueOrDefault(text.Key, text.Value)));
    }

    private string Known(string key) => _languages[English].ContainsKey(key) ? key : "";

    private static IEnumerable<(string Key, string? Text)> Words(TrialLanguage texts) =>
    [
        .. (texts.Trials ?? new Dictionary<int, TrialText?>()).SelectMany(trial => ((string, string?)[])
            [(TrialKey(trial.Key, DescriptionPart), trial.Value?.Description), (TrialKey(trial.Key, LongPart), trial.Value?.LongDescription)]),
        .. (texts.Ranks ?? new Dictionary<long, TrialText?>()).SelectMany(rank => ((string, string?)[])
            [(RankKey(rank.Key, TitlePart), rank.Value?.Title), (RankKey(rank.Key, DescriptionPart), rank.Value?.Description)]),
    ];

    // The client shows nothing for a key that starts like this and has no text.
    private static string TrialKey(int trial, string what) => string.Create(CultureInfo.InvariantCulture, $"l0c4l1z3d_trial_{trial}_{what}");

    private static string RankKey(long rank, string what) => string.Create(CultureInfo.InvariantCulture, $"l0c4l1z3d_rank_{rank}_{what}");
}
