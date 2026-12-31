using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Testing;

/// <summary>Made-up projects for tests.</summary>
public static class TestProjects
{
    /// <summary>A project without an end.</summary>
    /// <param name="id">The project's id.</param>
    /// <param name="steps">Its steps.</param>
    public static ProjectDescription Project(int id, params IReadOnlyList<ProjectStep> steps) =>
        new(id, 1, ProjectTypes.General, 0, 4_000_000_000, [new ProjectPhase(id + 1, steps)], TestQuests.Reward());

    /// <summary>A step.</summary>
    /// <param name="id">The step's id.</param>
    /// <param name="reward">What it gives.</param>
    /// <param name="goals">Its goals.</param>
    public static ProjectStep Step(int id, QuestRewardPackage reward, params IReadOnlyList<ProjectGoal> goals) => new(id, goals, reward);

    /// <summary>A goal to give items away.</summary>
    /// <param name="id">The goal's id.</param>
    /// <param name="item">Asset id of the item.</param>
    /// <param name="amount">How many.</param>
    public static ProjectGoal Items(int id, long item, long amount) => new(id, ProjectGoalTypes.ContributeItems, amount, [item], TestQuests.Reward());

    /// <summary>A goal to complete quests, all of them.</summary>
    /// <param name="id">The goal's id.</param>
    /// <param name="quests">The quests.</param>
    public static ProjectGoal Quests(int id, params IReadOnlyList<long> quests) => new(id, ProjectGoalTypes.CompleteQuests, quests.Count, quests, TestQuests.Reward());

    /// <summary>A quest of a project.</summary>
    /// <param name="id">The quest's id.</param>
    /// <param name="goal">Its goal.</param>
    public static QuestDescription Quest(int id, QuestObjectiveNode goal) =>
        TestQuests.Quest(id, [], goal) with { OwnerGameAssetId = 0, Cadence = QuestCadences.Project, AutoAccept = true };

    /// <summary>Replaces the projects of a content folder and their texts: each project and step is named by its id.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="projects">Its new projects.</param>
    /// <param name="quests">The quests they ask for.</param>
    public static void Write(string directory, IReadOnlyList<ProjectDescription> projects, IReadOnlyList<QuestDescription> quests)
    {
        File.WriteAllText(Path.Combine(directory, AresContent.ProjectsFile), JsonSerializer.Serialize(new { enabled = true, projects, quests }));
        Dictionary<int, object> texts = projects.DistinctBy(project => project.Id).ToDictionary(project => project.Id, object (project) => new
        {
            title = $"Project {project.Id}",
            steps = project.Phases.SelectMany(phase => phase.Steps).DistinctBy(step => step.Id).ToDictionary(step => step.Id, step => new { title = $"Step {step.Id}" }),
        });
        WriteTexts(directory, JsonSerializer.Serialize(new { en = texts }));
    }

    /// <summary>Replaces the project texts of a content folder.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="json">The new texts, by language.</param>
    public static void WriteTexts(string directory, string json) => File.WriteAllText(Path.Combine(directory, AresContent.ProjectTextsFile), json);
}
