using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Services.Routing;

public sealed partial class BackendRoutes
{
    // Which word the client claims with after this isn't known, see ProgressionPaths.ClaimCompensations.
    private const string OtherCompensationPaths = ProgressionPaths.Compensations + "/";

    // The inbox of the menu, and the items that come with its messages.
    private void AddMail(JsonEventLog log, TimeProvider time)
    {
        Player(Post, SocialPaths.InboxMessages, (request, player) => player.Inventory.InboxMessages(request.Read<InboxMessagesRequest>().IncludeSeenMessages));
        Player(Post, SocialPaths.MarkInboxMessagesSeen, (request, player) =>
        {
            player.Inventory.MarkMessagesSeen(request.Read<InboxMessageIdsRequest>().MessageIds ?? []);
            return EmptyResponse.Instance;
        });
        Player(Post, SocialPaths.DeleteInboxMessages, (request, player) =>
        {
            player.Inventory.DeleteMessages(request.Read<InboxMessageIdsRequest>().MessageIds ?? []);
            return EmptyResponse.Instance;
        });
        Player(Get, ProgressionPaths.Compensations, (_, player) => player.Inventory.Compensations());
        Player(Post, ProgressionPaths.ClaimCompensations, async (request, player, token) =>
        {
            ClaimCompensationsRequest wanted = request.Read<ClaimCompensationsRequest>();
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory => inventory.ClaimCompensations(wanted.CompensationIds ?? [], time.GetUtcNow()), token).ConfigureAwait(false);
            if (reply.Body is ErrorResponse error)
            {
                log.Write(new JsonObject { ["refused_compensation"] = string.Join(", ", wanted.CompensationIds ?? []), ["error"] = error.Error });
            }

            return reply;
        });
    }
}
