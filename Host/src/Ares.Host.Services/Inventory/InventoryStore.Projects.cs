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
    public ProjectsResponse ProjectsResponse(DateTimeOffset now) => new(Catalog.ProjectBook.States(_userId, Catalog.ExpeditionBook.Shown(Inventory.Projects, now.ToUnixTimeSeconds())));

    /// <summary>Begins a project (<c>POST /v1/pioneer/projects/start</c>). Beginning one again changes nothing.</summary>
    public ServiceReply StartProject(ProjectRequest request, DateTimeOffset now) => ChangeProject(request, now, (project, etag, updatedAt) =>
        (_rules.StartProject(project.IsExpedition ? WithShownExpeditions(_state, now.ToUnixTimeSeconds()) : _state, project, etag, updatedAt), ""));

    /// <summary>Gives items away for a goal of a project (<c>POST /v1/pioneer/projects/commit-items</c>).</summary>
    public ServiceReply GiveToProject(ProjectRequest request, DateTimeOffset now) => ChangeProject(request, now, (project, etag, updatedAt) =>
        (_rules.GiveToProject(_state, project, request, etag, updatedAt, out string rejection), rejection));

    /// <summary>
    /// Finishes a step of a project (<c>POST /v1/pioneer/projects/complete-step</c>). Finishing a finished one changes nothing. The last step of an
    /// Expedition signs the player up for the departure.
    /// </summary>
    public ServiceReply FinishProjectStep(ProjectRequest request, DateTimeOffset now) => ChangeProject(request, now, (project, etag, updatedAt) =>
    {
        if (_state.Projects?.Of(project.Id)?.Steps.Contains(request.StepAssetId) == true)
        {
            return (_state, "");
        }

        PlayerInventory? finished = project.IsExpedition && request.StepAssetId == project.Steps[^1].Id ? SignUp(_state, project, now.ToUnixTimeSeconds(), out string rejection)
            : _rules.FinishProjectStep(_state, project, etag, updatedAt, out rejection);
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
        ArgumentNullException.ThrowIfNull(project);
        if (project.IsExpedition)
        {
            return "an Expedition ends with the departure, see the command expedition";
        }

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

            long seconds = now.ToUnixTimeSeconds();
            PlayerProjects? before = Catalog.ExpeditionBook.Shown(_state.Projects, seconds);
            if (Catalog.ProjectBook.Find(_userId, request) is not { } project || !Catalog.ProjectBook.IsOpen(project, before ?? PlayerProjects.None, seconds)
                || (project.IsExpedition && !(Catalog.OpensExpeditions(_state) && Catalog.ExpeditionBook.Current(before, seconds) == project)))
            {
                return ServiceReply.Error(400, "project_not_open");
            }

            (PlayerInventory? changed, string rejection) = change(project, NextETag(), now.ToUnixTimeMilliseconds());
            if (changed is null)
            {
                return ServiceReply.Error(400, rejection);
            }

            Changeset items;
            try
            {
                items = ReferenceEquals(changed, _state) ? Changeset.Empty : SaveItems(changed, overflow: true);
            }
            catch (InvalidDataException)
            {
                // Such as without the augment they gave, whose places hold items.
                return ServiceReply.Error(400, "invalid_inventory_change");
            }

            PlayerProjects? after = Catalog.ExpeditionBook.Shown(_state.Projects, seconds);
            return ServiceReply.Ok(new ProjectChangeResponse(items with
            {
                Projects = Catalog.ProjectBook.Changes(_userId, before, after),
                Quests = items.Quests with { Created = Catalog.ProjectBook.Created(_userId, before, after, seconds) },
            }, Catalog.ProjectBook.States(_userId, after).FirstOrDefault(state => state.ProjectAssetId == project.Id)));
        }
    }
}
