using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Players;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Routing;

public sealed partial class BackendRoutes
{
    // Any other request about quests, see AddQuests.
    private const string OtherQuestPaths = ProgressionPaths.Quests + "/";

    // How many texts of such a request are looked at for a quest.
    private const int MaximumTexts = 32;

    // Bytes of a request's body that are logged.
    private const int MaximumLoggedBody = 2048;

    private const string Accept = "accept";
    private const string Complete = "complete";
    private const string Reroll = "reroll";

    private static readonly string[] s_questChanges = [Accept, Complete, Reroll];

    private BackendRoute? _otherQuests;

    // The player's quests. Which path completes a quest or swaps a feat and how a request names it are not certain yet: any other
    // POST below the quests' path that says "accept", "complete" or "reroll" does the same, and the quest or feat is the first of the
    // player's the path or body names. Requests that are not as expected, or refused, are logged as received; they hold only ids.
    private void AddQuests(JsonEventLog log, TimeProvider time)
    {
        Player(Get, ProgressionPaths.Quests, async (_, player, token) => ServiceReply.Ok(await player.Matchmaking.QuestsAsync(time.GetUtcNow(), token).ConfigureAwait(false)));
        // Which quests are open follows from the completed ones, so the list the client asks for first is always up to date. Only feats change with
        // time, and the menu also sends this once they are over.
        Player(Post, ProgressionPaths.ReconcileQuests, async (request, player, token) =>
        {
            InventoryStore inventory = await player.Matchmaking.SettledInventoryAsync(token).ConfigureAwait(false);
            return inventory.Once(request.Key, () => ServiceReply.Ok(new ReconcileResponse(inventory.RefreshFeats(time.GetUtcNow()))));
        }, TimeSpan.FromSeconds(20));
        Player(Get, ProgressionPaths.QuestRerollCost, (_, player) => player.Inventory.RerollCost(time.GetUtcNow()));
        Player(Post, ProgressionPaths.AcceptQuest, (request, player, token) => Change(Accept, request, player, token));
        Player(Post, ProgressionPaths.CompleteQuest, (request, player, token) => Change(Complete, request, player, token));
        Player(Post, ProgressionPaths.RerollQuest, (request, player, token) => Change(Reroll, request, player, token));
        _otherQuests = new BackendRoute((request, token) =>
        {
            log.Write(new JsonObject { ["unknown_quest_request"] = $"{request.Method} {request.Path}", ["quest_request_body"] = Body(request) });
            return request.Method == Post && s_questChanges.FirstOrDefault(request.Path.Split('/', '-').Contains) is { } change
                ? Change(change, request, request.Player!, token) : Task.FromResult(ServiceReply.Error(501, "unknown_quest_request"));
        });
        return;

        async Task<ServiceReply> Change(string change, BackendRequest request, PlayerServices player, CancellationToken token)
        {
            Func<string?, string?> title = change == Reroll ? player.Inventory.FeatTitle : player.Inventory.QuestTitle;
            string? quest = request.Path.Split('/').Concat(request.Json is { } json ? Texts(json) : []).Take(MaximumTexts)
                .FirstOrDefault(text => title(text) is not null);
            ServiceReply reply = await player.Matchmaking.ChangeInventoryAsync(request.Key, inventory => change switch
            {
                Accept => inventory.AcceptQuest(quest, time.GetUtcNow()),
                Reroll => inventory.RerollFeat(quest, time.GetUtcNow()),
                _ => inventory.CompleteQuest(quest, time.GetUtcNow()),
            }, token).ConfigureAwait(false);
            if (reply.Body is ErrorResponse error)
            {
                log.Write(new JsonObject
                {
                    ["refused_quest_change"] = change,
                    ["quest"] = title(quest),
                    ["error"] = error.Error,
                    ["quest_request_body"] = Body(request),
                });
            }

            return reply;
        }
    }

    // A body for the log: only its size when it is longer than any that names a quest.
    private static JsonNode? Body(BackendRequest request) => request.Body.Length > MaximumLoggedBody ? $"{request.Body.Length} bytes"
        : request.Json is { } body ? JsonNode.Parse(body.GetRawText()) : null;

    private static IEnumerable<string> Texts(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(member => Texts(member.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Texts),
        JsonValueKind.String => [element.GetString()!],
        _ => [],
    };
}
