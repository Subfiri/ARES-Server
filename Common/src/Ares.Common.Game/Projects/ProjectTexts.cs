using System.Globalization;
using System.Text.Json.Serialization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Projects;

/// <summary>The words of a project in one language; null for what the language leaves out.</summary>
/// <param name="Title">The name.</param>
/// <param name="Description">The line below the name.</param>
/// <param name="LongDescription">The text on the project's own page.</param>
/// <param name="CompletedTitle">The headline once it is done.</param>
/// <param name="CompletedDescription">The text once it is done.</param>
/// <param name="About">The page behind its question mark.</param>
/// <param name="Steps">The words of its steps, by id.</param>
/// <param name="Goals">What its goals that take items by their worth take, by id.</param>
public sealed record ProjectText(
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("description")] string? Description = null,
    [property: JsonPropertyName("longDescription")] string? LongDescription = null,
    [property: JsonPropertyName("completedTitle")] string? CompletedTitle = null,
    [property: JsonPropertyName("completedDescription")] string? CompletedDescription = null,
    [property: JsonPropertyName("about")] ProjectTextPart? About = null,
    [property: JsonPropertyName("steps")] IReadOnlyDictionary<int, ProjectTextPart?>? Steps = null,
    [property: JsonPropertyName("goals")] IReadOnlyDictionary<int, string>? Goals = null);

/// <summary>The words of a step, or of the page about a project.</summary>
public sealed record ProjectTextPart(
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("description")] string? Description = null);

/// <summary>
/// The words of the projects, by language (<c>content/project-texts.json</c>) and project. Every project has an English title; what another
/// language leaves out is shown in English.
/// </summary>
public sealed class ProjectTexts
{
    /// <summary>The language every text exists in.</summary>
    public const string English = "en";

    private readonly Dictionary<string, IReadOnlyDictionary<int, ProjectText?>> _languages;

    internal ProjectTexts(IReadOnlyDictionary<string, IReadOnlyDictionary<int, ProjectText?>?> languages, Func<string, AresContentException> invalid)
    {
        if (!languages.ContainsKey(English))
        {
            throw invalid($"must have the language {English}");
        }

        if (languages.Keys.GroupBy(language => language, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1) is { } repeated)
        {
            throw invalid($"has the language {repeated.Key} twice");
        }

        _languages = languages.ToDictionary(language => language.Key, language => language.Value ?? throw invalid($"{language.Key} must have an object of texts by project"),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The English title of a project.</summary>
    public string Title(int project) => _languages[English][project]!.Title!;

    /// <summary>The texts of a language, by the keys the definitions have for them (<see cref="ProjectDefinition.Description"/>).</summary>
    /// <param name="language">The language, such as <c>pt-BR</c>. One without texts gets the English ones.</param>
    /// <returns>Each key with its English text and what stands for it.</returns>
    public IReadOnlyList<(string Key, string English, string Text)> Of(string? language)
    {
        IReadOnlyDictionary<int, ProjectText?> texts = _languages.GetValueOrDefault(language ?? English) ?? _languages[English];
        List<(string Key, string English, string Text)> result = [];
        foreach ((int project, ProjectText? english) in _languages[English])
        {
            Dictionary<string, string> known = Words(project, texts.GetValueOrDefault(project)).ToDictionary(word => word.Key, word => word.Text, StringComparer.Ordinal);
            result.AddRange(Words(project, english).Select(word => (word.Key, word.Text, known.GetValueOrDefault(word.Key, word.Text))));
        }

        return result;
    }

    /// <summary>The definition with the keys of its texts.</summary>
    internal static ProjectDescription WithKeys(ProjectDescription project) => project with
    {
        Title = Key(project.Id, "title"),
        Description = Key(project.Id, "description"),
        LongDescription = Key(project.Id, "long"),
        CompletedTitle = Key(project.Id, "done_title"),
        CompletedDescription = Key(project.Id, "done"),
        AboutInfo = new ProjectAbout([new ProjectAboutPage(Key(project.Id, "about_title"), Key(project.Id, "about"))]),
        Phases =
        [
            .. project.Phases.Select(phase => phase with
            {
                Steps =
                [
                    .. phase.Steps.Select(step => step with
                    {
                        Title = Key(step.Id, "title"),
                        Description = Key(step.Id, "description"),
                        Goals = [.. step.Goals.Select(goal => goal.GoalType == ProjectGoalTypes.ContributeValue ? goal with { Title = Key(goal.Id, "goal") } : goal)],
                    }),
                ],
            }),
        ],
    };

    /// <summary>Checks that every project has its English texts, and that every text belongs to a project, step and goal there is.</summary>
    /// <exception cref="AresContentException">A text is missing or names an unknown project, step or goal.</exception>
    internal void Check(IReadOnlyList<ProjectDefinition> projects, Func<string, AresContentException> invalid)
    {
        Dictionary<int, (HashSet<int> Steps, HashSet<int> Goals)> known = projects.ToDictionary(project => project.Id,
            project => (project.Steps.Select(step => step.Id).ToHashSet(), TakingWorth(project).ToHashSet()));
        foreach ((string language, IReadOnlyDictionary<int, ProjectText?> texts) in _languages)
        {
            foreach ((int id, ProjectText? text) in texts)
            {
                if (!known.TryGetValue(id, out (HashSet<int> Steps, HashSet<int> Goals) of) || text?.Steps?.Keys.Any(step => !of.Steps.Contains(step)) == true
                    || text?.Goals?.Keys.Any(goal => !of.Goals.Contains(goal)) == true)
                {
                    throw invalid($"{language} has texts for project {id}, but {AresContent.ProjectsFile} does not have it, one of the steps, or one of the goals as one that takes items by their worth");
                }
            }
        }

        if (projects.FirstOrDefault(project => _languages[English].GetValueOrDefault(project.Id) is not { Title.Length: > 0 } text
                || project.Steps.Any(step => text.Steps?.GetValueOrDefault(step.Id) is not { Title.Length: > 0 })
                || TakingWorth(project).Any(goal => text.Goals?.GetValueOrDefault(goal) is not { Length: > 0 })) is { } nameless)
        {
            throw invalid($"must have an English title for project {nameless.Id}, each of its steps and each goal that takes items by their worth");
        }

        return;

        static IEnumerable<int> TakingWorth(ProjectDefinition project) => project.Goals.Where(goal => goal.GoalType == ProjectGoalTypes.ContributeValue).Select(goal => goal.Id);
    }

    private static IEnumerable<(string Key, string Text)> Words(int project, ProjectText? text)
    {
        IEnumerable<(string Key, string? Text)> words =
        [
            (Key(project, "title"), text?.Title),
            (Key(project, "description"), text?.Description),
            (Key(project, "long"), text?.LongDescription),
            (Key(project, "done_title"), text?.CompletedTitle),
            (Key(project, "done"), text?.CompletedDescription),
            (Key(project, "about_title"), text?.About?.Title),
            (Key(project, "about"), text?.About?.Description),
            .. (text?.Steps ?? new Dictionary<int, ProjectTextPart?>()).SelectMany(step => ((string, string?)[])[(Key(step.Key, "title"), step.Value?.Title), (Key(step.Key, "description"), step.Value?.Description)]),
            .. (text?.Goals ?? new Dictionary<int, string>()).Select(goal => (Key(goal.Key, "goal"), (string?)goal.Value)),
        ];
        return words.Where(word => !string.IsNullOrEmpty(word.Text)).Select(word => (word.Key, word.Text!));
    }

    // The client shows nothing for a key that starts like this and has no text.
    private static string Key(int id, string what) => string.Create(CultureInfo.InvariantCulture, $"l0c4l1z3d_project_{id}_{what}");
}
