using System.Globalization;
using Ares.Common.Game.Projects;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>Which projects a player began, how far they are, and what the client hears of them and of their quests.</summary>
internal sealed class ProjectBook(ProjectContent content)
{
    private readonly QuestBook _quests = new(content.Quests);
    private readonly Dictionary<int, ProjectDefinition> _byId = content.All.ToDictionary(project => project.Id);
    private readonly Dictionary<int, QuestDefinition> _questsById = content.Quests.ToDictionary(quest => quest.Id);
    private readonly Dictionary<int, ProjectGoal> _goals = content.All.SelectMany(project => project.Goals).ToDictionary(goal => goal.Id);

    /// <summary>The definition of a project, or null when the content no longer has it.</summary>
    internal ProjectDefinition? Definition(int id) => _byId.GetValueOrDefault(id);

    /// <summary>The definition of a quest of a project, or null when the content no longer has it.</summary>
    internal QuestDefinition? Quest(int id) => _questsById.GetValueOrDefault(id);

    /// <summary>The project a request is about, by its asset or by the player's own id of it; null when there is none.</summary>
    internal ProjectDefinition? Find(long userId, ProjectRequest request) => request.ProjectId is { Length: > 0 } instance
        ? content.All.FirstOrDefault(project => string.Equals(InstanceId(userId, project.Id), instance, StringComparison.OrdinalIgnoreCase))
        : Definition(request.ProjectAssetId);

    /// <summary>Whether the player can begin the project or go on with it at <paramref name="now"/>, in Unix seconds.</summary>
    internal bool IsOpen(ProjectDefinition project, PlayerProjects projects, long now) => content.Enabled && project.Description.StartDate <= now && now < project.Description.EndDate
        && project.Prerequisites.All(before => projects.Projects.Any(state => state.ProjectId == before && state.Completed));

    /// <summary>The step the player is at, or null when all are finished.</summary>
    internal static ProjectStep? Step(ProjectDefinition project, PlayerProjectState state) => project.Steps.FirstOrDefault(step => !state.Steps.Contains(step.Id));

    /// <summary>The player's projects as the client gets them.</summary>
    internal IReadOnlyList<PlayerProject> States(long userId, PlayerProjects? projects) =>
        [.. Known(projects).Select(state => new PlayerProject(InstanceId(userId, state.ProjectId), state.ProjectId, State(state.Completed),
            [.. Goals(state).Select(goal => new PlayerProjectGoal(GoalInstanceId(userId, goal.GoalId), goal.GoalId, goal.Amount, State(goal)))]))];

    /// <summary>What the client hears when the player's projects went from <paramref name="before"/> to <paramref name="after"/>.</summary>
    internal ProjectChanges Changes(long userId, PlayerProjects? before, PlayerProjects? after)
    {
        PlayerProjectState[] changed = [.. Known(after).Where(state => before?.Of(state.ProjectId) != state)];
        ILookup<bool, ChangedProject> projects = changed.ToLookup(state => before?.Of(state.ProjectId) is null,
            state => new ChangedProject(InstanceId(userId, state.ProjectId), state.ProjectId, State(state.Completed)));
        ILookup<bool, ChangedProjectGoal> goals = changed.SelectMany(state => Goals(state).Select(goal => (state.ProjectId, Goal: goal, Had: before?.Of(state.ProjectId)?.Amount(goal.GoalId) ?? 0)))
            .Where(change => change.Had != change.Goal.Amount)
            .ToLookup(change => change.Had == 0,
                change => new ChangedProjectGoal(InstanceId(userId, change.ProjectId), GoalInstanceId(userId, change.Goal.GoalId), change.Goal.GoalId, change.Goal.Amount, State(change.Goal)));
        return new ProjectChanges([.. projects[true]], [.. projects[false]], [.. goals[true]], [.. goals[false]]);
    }

    /// <summary>The quests of the steps the player reached, as the client gets them.</summary>
    internal IReadOnlyList<QuestState> Quests(long userId, PlayerProjects? projects) =>
        content.Enabled && projects is not null ? [.. _quests.Project(userId, projects.Quests).Where(quest => projects.Quests.Any(state => state.QuestId == quest.GameAssetId))] : [];

    /// <summary>The quests the client has in <paramref name="after"/> and did not have in <paramref name="before"/>.</summary>
    internal IReadOnlyList<CreatedQuest> Created(long userId, PlayerProjects? before, PlayerProjects? after) =>
        [.. Quests(userId, after).Where(quest => before?.Quests.Any(state => state.QuestId == quest.GameAssetId) != true)
            .Select(quest => new CreatedQuest(quest.InstanceId, quest.GameAssetId, quest.State, quest.ETag, quest.ExpiresAt, quest.UpdatedAt))];

    /// <summary>The quests of projects the player takes into a raid.</summary>
    internal IReadOnlyList<AcceptedQuest> Accepted(PlayerProjects? projects) => content.Enabled && projects is not null ? _quests.Accepted(projects.Quests) : [];

    /// <summary>The player's quests of projects after a raid, those that are done not yet completed.</summary>
    internal IReadOnlyList<PlayerQuestState> WithProgress(IReadOnlyList<PlayerQuestState> quests, IReadOnlyList<QuestProgress> progress, string etag, long updatedAt) =>
        _quests.WithProgress(quests, progress, etag, updatedAt);

    /// <summary>An accepted quest with the goals done that raids can't count yet, see <see cref="QuestBook.WithPassed"/>.</summary>
    internal PlayerQuestState WithPassed(PlayerQuestState state) =>
        _quests.WithPassed(state, goal => state.Goals.FirstOrDefault(amount => amount.GoalId == goal.Id)?.Amount ?? 0);

    // An update of the definitions can take a project or a goal away that the player had begun.
    private IEnumerable<PlayerProjectState> Known(PlayerProjects? projects) =>
        content.Enabled && projects is not null ? projects.Projects.Where(state => _byId.ContainsKey(state.ProjectId)) : [];

    private IEnumerable<ProjectGoalAmount> Goals(PlayerProjectState state) => state.Goals.Where(goal => _goals.ContainsKey(goal.GoalId));

    private string State(ProjectGoalAmount goal) => State(goal.Amount >= _goals[goal.GoalId].Amount);

    private static string State(bool completed) => completed ? ProjectStates.Completed : ProjectStates.InProgress;

    private static string InstanceId(long userId, int project) => InventoryProjection.StructuralId(userId, "projects/" + project.ToString(CultureInfo.InvariantCulture));

    private static string GoalInstanceId(long userId, int goal) => InventoryProjection.StructuralId(userId, "projects/goals/" + goal.ToString(CultureInfo.InvariantCulture));
}
