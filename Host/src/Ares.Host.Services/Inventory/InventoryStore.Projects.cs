using Ares.Common.Game.Projects;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>A project, for the operator console.</summary>
/// <param name="Project">The project.</param>
/// <param name="Title">Its English title.</param>
/// <param name="StepsDone">How many of its steps the player finished; null when they did not begin it.</param>
public sealed record PlayerProjectLine(ProjectDefinition Project, string Title, int? StepsDone);

public sealed partial class InventoryStore
{
    /// <summary>The projects the player began (<c>POST /v1/pioneer/projects/list</c>).</summary>
    public ProjectsResponse ProjectsResponse() => new(Catalog.ProjectBook.States(_userId, Inventory.Projects));

    /// <summary>Begins a project (<c>POST /v1/pioneer/projects/start</c>). Beginning one again changes nothing.</summary>
    public ServiceReply StartProject(ProjectRequest request, DateTimeOffset now) => ChangeProject(request, now, (project, etag, updatedAt) =>
        (_rules.StartProject(_state, project, etag, updatedAt), ""));

    /// <summary>Gives items away for a goal of a project (<c>POST /v1/pioneer/projects/commit-items</c>).</summary>
    public ServiceReply GiveToProject(ProjectRequest request, DateTimeOffset now) => ChangeProject(request, now, (project, etag, updatedAt) =>
        (_rules.GiveToProject(_state, project, request, etag, updatedAt, out string rejection), rejection));

    /// <summary>Finishes a step of a project (<c>POST /v1/pioneer/projects/complete-step</c>). Finishing a finished one changes nothing.</summary>
    public ServiceReply FinishProjectStep(ProjectRequest request, DateTimeOffset now) => ChangeProject(request, now, (project, etag, updatedAt) =>
    {
        if (_state.Projects?.Of(project.Id)?.Steps.Contains(request.StepAssetId) == true)
        {
            return (_state, "");
        }

        PlayerInventory? finished = _rules.FinishProjectStep(_state, project, etag, updatedAt, out string rejection);
        return (finished, rejection);
    });

    /// <summary>Every project there is, with how far the player is.</summary>
    public IReadOnlyList<PlayerProjectLine> ProjectLines()
    {
        PlayerProjects? projects = Inventory.Projects;
        return [.. Catalog.Projects.All.Select(project => new PlayerProjectLine(project, Catalog.ProjectTitle(project), projects?.Of(project.Id)?.Steps.Count))];
    }

    /// <summary>Finishes a project from the local operator console, open or not: it gives every reward and takes no items.</summary>
    /// <returns>Why it was refused, or null.</returns>
    public string? FinishProject(ProjectDefinition project, DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return "the player is in a raid, try again once it is over";
            }

            if (_state.Projects?.Of(project.Id) is { Completed: true })
            {
                return "the player has finished it already";
            }

            if (_rules.FinishProject(_state, project, NextETag(), now.ToUnixTimeMilliseconds()) is not { } finished)
            {
                return "the wallet has no room for what it gives";
            }

            _ = SaveItems(finished, overflow: true);
            return null;
        }
    }

    private ServiceReply ChangeProject(ProjectRequest request, DateTimeOffset now, Func<ProjectDefinition, string, long, (PlayerInventory? Changed, string Rejection)> change)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            PlayerProjects? before = _state.Projects;
            if (Catalog.ProjectBook.Find(_userId, request) is not { } project || !Catalog.ProjectBook.IsOpen(project, before ?? PlayerProjects.None, now.ToUnixTimeSeconds()))
            {
                return ServiceReply.Error(400, "project_not_open");
            }

            (PlayerInventory? changed, string rejection) = change(project, NextETag(), now.ToUnixTimeMilliseconds());
            if (changed is null)
            {
                return ServiceReply.Error(400, rejection);
            }

            Changeset items = ReferenceEquals(changed, _state) ? Changeset.Empty : SaveItems(changed, overflow: true);
            return ServiceReply.Ok(new ProjectChangeResponse(items with
            {
                Projects = Catalog.ProjectBook.Changes(_userId, before, _state.Projects),
                Quests = items.Quests with { Created = Catalog.ProjectBook.Created(_userId, before, _state.Projects, now.ToUnixTimeSeconds()) },
            }, Catalog.ProjectBook.States(_userId, _state.Projects).FirstOrDefault(state => state.ProjectAssetId == project.Id)));
        }
    }
}
