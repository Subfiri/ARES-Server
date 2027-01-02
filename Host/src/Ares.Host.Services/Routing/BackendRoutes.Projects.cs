using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Routing;

public sealed partial class BackendRoutes
{
    // The player's projects. Refused changes are logged as received; they hold only ids.
    private void AddProjects(JsonEventLog log, TimeProvider time)
    {
        // A raid's result moves projects on, so it is settled first.
        Player(Post, ProgressionPaths.Projects, async (_, player, token) =>
            ServiceReply.Ok((await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false)).ProjectsResponse(time.GetUtcNow())));
        Change(ProgressionPaths.StartProject, (inventory, request) => inventory.StartProject(request, time.GetUtcNow()));
        Change(ProgressionPaths.CommitProjectItems, (inventory, request) => inventory.GiveToProject(request, time.GetUtcNow()));
        Change(ProgressionPaths.CompleteProjectStep, (inventory, request) => inventory.FinishProjectStep(request, time.GetUtcNow()));
        return;

        void Change(string path, Func<InventoryStore, ProjectRequest, ServiceReply> change) => Player(Post, path, async (request, player, token) =>
        {
            ProjectRequest wanted = request.Read<ProjectRequest>();
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory => change(inventory, wanted), token).ConfigureAwait(false);
            if (reply.Body is ErrorResponse error)
            {
                log.Write(new JsonObject { ["refused_project_change"] = path, ["error"] = error.Error, ["project_request_body"] = Body(request) });
            }

            return reply;
        });
    }
}
