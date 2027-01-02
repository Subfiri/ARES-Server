using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Routing;

public sealed partial class BackendRoutes
{
    private BackendRoute? _otherExpeditions;

    // The player's Expeditions; the caravans are projects. The path of the departure is not known: it is any other POST below theirs whose body says
    // whether the quests start over. Every other request below it is logged as received.
    private void AddExpeditions(JsonEventLog log, TimeProvider time)
    {
        // A raid's result moves the challenge of a departure on, so it is settled first.
        Player(Get, ProgressionPaths.Expeditions, async (_, player, token) =>
            ServiceReply.Ok((await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false)).Expeditions(time.GetUtcNow())));
        Player(Get, ProgressionPaths.Bonuses, (_, player) => player.Inventory.Bonuses(time.GetUtcNow()));
        // What a player missed in an earlier Expedition: ARES lets them go on with the same one, so there is nothing to catch up on.
        Add(Get, ProgressionPaths.ExpeditionsCatchUp, new ExpeditionCatchUpResponse([]));
        Player(Post, ProgressionPaths.ExpeditionsDepartedCounts, (request, player) => player.Inventory.DepartedCounts(request.Read<DepartedCountsRequest>()));
        _otherExpeditions = new BackendRoute(async (request, token) =>
        {
            bool? resetQuests = request.Method == Post ? request.Read<DepartRequest>().ResetQuests : null;
            log.Write(new JsonObject { [resetQuests is null ? "unknown_expedition_request" : "expedition_departure"] = $"{request.Method} {request.Path}", ["expedition_request_body"] = Body(request) });
            if (resetQuests is not { } reset)
            {
                return ServiceReply.Error(501, "unknown_expedition_request");
            }

            ServiceReply reply = await request.Player!.Matchmaking.ChangeInventoryAsync(request.Key, inventory => inventory.Depart(reset, time.GetUtcNow()), token, whenIdle: true)
                .ConfigureAwait(false);
            if (reply.Body is ErrorResponse error)
            {
                log.Write(new JsonObject { ["refused_departure"] = request.Player.Account.UserId, ["error"] = error.Error });
            }

            return reply;
        });
    }
}
