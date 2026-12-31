using System.Text.Json.Serialization;
using Ares.Common.Game.Content;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Projects;

/// <summary>
/// The projects (<see cref="AresContent.ProjectsFile"/>): steps a player finishes one after the other, by giving items away and with quests
/// that only the project has.
/// </summary>
public sealed class ProjectContent
{
    internal ProjectContent(ProjectsDocument file, QuestTexts texts, IReadOnlyList<QuestDefinition> others, Func<string, AresContentException> invalid)
    {
        Enabled = file.Enabled;
        Quests = QuestContent.Resolve(file.Quests, texts, invalid);
        All = [.. file.Projects.Select(project => new ProjectDefinition(project))];
        if (Quests.FirstOrDefault(quest => quest.Description.Cadence != QuestCadences.Project) is { } foreign)
        {
            throw invalid($"quest {foreign.Id} must have the cadence {QuestCadences.Project}");
        }

        CheckOnce("quest or goal", others.Concat(Quests).SelectMany(quest => quest.Goals.Keys.Append(quest.Id)));
        CheckOnce("project", All.Select(project => project.Id));
        CheckOnce("step", All.SelectMany(project => project.Steps).Select(step => step.Id));
        CheckOnce("goal", All.SelectMany(project => project.Goals).Select(goal => goal.Id));
        HashSet<long> quests = [.. Quests.Select(quest => (long)quest.Id)];
        foreach (ProjectDefinition project in All)
        {
            Check(project, quests, problem => invalid($"project {project.Id} {problem}"));
        }

        // A quest leads to one goal, which it moves on once it is done.
        CheckOnce("a goal for quest", All.SelectMany(project => project.Goals).Where(goal => goal.GoalType == ProjectGoalTypes.CompleteQuests).SelectMany(goal => goal.TargetIds)
            .Select(quest => (int)quest));
        CheckOrder(invalid);
        return;

        void CheckOnce(string what, IEnumerable<int> ids)
        {
            if (ids.GroupBy(id => id).FirstOrDefault(id => id.Key == 0 || id.Count() > 1) is { } twice)
            {
                throw invalid($"defines {what} {twice.Key} twice, or it is 0");
            }
        }
    }

    /// <summary>Whether there are projects.</summary>
    public bool Enabled { get; }

    /// <summary>The projects, in serving order.</summary>
    public IReadOnlyList<ProjectDefinition> All { get; }

    /// <summary>The quests the projects ask for.</summary>
    public IReadOnlyList<QuestDefinition> Quests { get; }

    private static void Check(ProjectDefinition project, HashSet<long> quests, Func<string, AresContentException> invalid)
    {
        ProjectDescription description = project.Description;
        if (description.StartDate >= description.EndDate || project.Steps.Count == 0)
        {
            throw invalid("must end after it starts, and have a step");
        }

        if (description.Requirements?.ItemRequirements is [_, ..])
        {
            throw invalid("requires items, which is not supported yet");
        }

        if (project.Steps.FirstOrDefault(step => step.Goals.Count == 0) is { } empty)
        {
            throw invalid($"has no goal in step {empty.Id}");
        }

        if (project.Rewards.Any(package => package.RandomRewards.Pools is [_, ..] || package.RewardedItems?.Any(item => item is not { GameAssetId: not 0, Amount: > 0 }) == true))
        {
            throw invalid("must give positive amounts of items, and no random ones");
        }

        foreach (ProjectGoal goal in project.Goals)
        {
            if (goal is not { Required: true, CanRepeat: false, Amount: > 0, TargetIds.Count: > 0 })
            {
                throw invalid($"goal {goal.Id} must be required, not repeat, and have a positive amount and targetIds");
            }

            if (goal.GoalType == ProjectGoalTypes.CompleteQuests)
            {
                if (goal.Amount > goal.TargetIds.Count || goal.TargetIds.Any(quest => !quests.Contains(quest)))
                {
                    throw invalid($"goal {goal.Id} must name quests of this file, at least as many as its amount");
                }
            }
            else if (goal.GoalType != ProjectGoalTypes.ContributeItems)
            {
                throw invalid($"goal {goal.Id} has the unknown goalType {goal.GoalType} (known: {ProjectGoalTypes.ContributeItems}, {ProjectGoalTypes.CompleteQuests})");
            }
        }
    }

    // Every project must open at some point: those before it exist, and none waits for itself.
    private void CheckOrder(Func<string, AresContentException> invalid)
    {
        HashSet<long> opened = [];
        List<ProjectDefinition> waiting = [.. All];
        while (waiting.Count > 0)
        {
            ProjectDefinition[] next = [.. waiting.Where(project => project.Prerequisites.All(opened.Contains))];
            if (next.Length == 0)
            {
                throw invalid($"project {waiting[0].Id} never opens: it requires a project that does not exist or that waits for it");
            }

            opened.UnionWith(next.Select(project => (long)project.Id));
            _ = waiting.RemoveAll(project => opened.Contains(project.Id));
        }
    }
}

/// <summary>A project of <c>content/projects.json</c>, checked, with its steps in one list.</summary>
public sealed class ProjectDefinition
{
    internal ProjectDefinition(ProjectDescription description)
    {
        Description = ProjectTexts.WithKeys(description);
        Steps = [.. description.Phases.SelectMany(phase => phase.Steps)];
    }

    /// <summary>The definition as the game's menu gets it, with the keys of its texts.</summary>
    public ProjectDescription Description { get; }

    /// <summary>The project's id.</summary>
    public int Id => Description.Id;

    /// <summary>The steps of all phases, in the order they are done.</summary>
    public IReadOnlyList<ProjectStep> Steps { get; }

    /// <summary>The goals of all steps.</summary>
    public IEnumerable<ProjectGoal> Goals => Steps.SelectMany(step => step.Goals);

    /// <summary>The projects that must be completed before this one opens.</summary>
    public IEnumerable<long> Prerequisites => (Description.Requirements?.ProjecRequirements ?? []).Select(project => project.GameAssetId);

    /// <summary>Everything it gives.</summary>
    public IEnumerable<QuestRewardPackage> Rewards => Steps.Select(step => step.RewardPackage).Concat(Goals.Select(goal => goal.RewardPackage)).Append(Description.Rewards);
}

/// <summary>The projects file.</summary>
/// <param name="Enabled">Whether there are projects.</param>
/// <param name="Projects">The projects.</param>
/// <param name="Quests">The quests they ask for.</param>
internal sealed record ProjectsDocument(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("projects")] IReadOnlyList<ProjectDescription> Projects,
    [property: JsonPropertyName("quests")] IReadOnlyList<QuestDescription?> Quests);
