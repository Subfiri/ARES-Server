using System.Text.Json.Serialization;

namespace Ares.Host.Services.Inventory;

/// <summary>What a player has of the projects.</summary>
/// <param name="Projects">The projects the player began, in the order they did.</param>
/// <param name="Quests">The quests of the steps the player reached.</param>
public sealed record PlayerProjects(IReadOnlyList<PlayerProjectState> Projects, IReadOnlyList<PlayerQuestState> Quests)
{
    internal static PlayerProjects None { get; } = new([], []);

    internal PlayerProjectState? Of(int project) => Projects.FirstOrDefault(state => state.ProjectId == project);

    internal PlayerProjects With(PlayerProjectState project) => this with
    {
        Projects = Of(project.ProjectId) is null ? [.. Projects, project] : [.. Projects.Select(state => state.ProjectId == project.ProjectId ? project : state)],
    };
}

/// <summary>A project a player began.</summary>
/// <param name="ProjectId">The project's definition.</param>
/// <param name="Goals">The goals with progress.</param>
/// <param name="Steps">The steps the player finished, by id.</param>
/// <param name="Completed">Every step is finished.</param>
public sealed record PlayerProjectState(int ProjectId, IReadOnlyList<ProjectGoalAmount> Goals, IReadOnlyList<int> Steps, bool Completed)
{
    /// <summary>It is an Expedition the player departed with.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Departed { get; init; }

    internal long Amount(int goal) => Goals.FirstOrDefault(amount => amount.GoalId == goal)?.Amount ?? 0;

    internal PlayerProjectState With(int goal, long amount) => this with { Goals = [.. Goals.Where(other => other.GoalId != goal), new ProjectGoalAmount(goal, amount)] };
}

/// <summary>How much of a project's goal is done.</summary>
/// <param name="GoalId">The goal's definition.</param>
/// <param name="Amount">How much is done, above zero.</param>
public sealed record ProjectGoalAmount(int GoalId, long Amount);
