using System.Globalization;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Structs.Backend.Voice;

namespace Ares.Host.Services.Voice;

/// <summary>
/// Issues voice rooms on the voice server: a party room per party (per player outside a party), and per game server a
/// squad room and a proximity room. Each room gets a fresh random participant token, which <see cref="VoiceTickets"/>
/// remembers.
/// </summary>
public static class VoiceCredentials
{
    /// <summary>Builds the reply for <paramref name="request"/> and logs which channels were issued (never the tokens).</summary>
    /// <param name="voiceUrl">Voice server URL the client connects to.</param>
    /// <param name="tickets">Participant tokens.</param>
    /// <param name="userId">The requesting player.</param>
    /// <param name="partyId">The player's party, if any; its members share one party room.</param>
    /// <param name="request">The requested channels.</param>
    /// <param name="log">Event log.</param>
    /// <returns>The reply.</returns>
    public static VoiceChatCredentials Issue(string voiceUrl, VoiceTickets tickets, long userId, string? partyId, VoiceChatCredentialsRequest request,
        JsonEventLog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(voiceUrl);
        ArgumentNullException.ThrowIfNull(tickets);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(log);
        string server = request.GameServerName?.Trim() ?? "";
        string? partyKey = string.IsNullOrWhiteSpace(partyId) ? null : partyId.Trim();
        bool inRaid = server.Length > 0;
        VoiceChatCredentials reply = new(
            request.Party ? Room($"party-vc-{partyKey ?? userId.ToString(CultureInfo.InvariantCulture)}") : null,
            request.Squad && inRaid ? Room($"squad-vc-{server}") : null,
            request.Proximity && inRaid ? Room(VoicePaths.ProximityRoomPrefix + server) : null);
        log.Write("voice_credentials", new JsonObject
        {
            ["user_id"] = userId,
            ["game_server"] = server,
            ["requested"] = new JsonObject { ["party"] = request.Party, ["squad"] = request.Squad, ["proximity"] = request.Proximity },
            ["issued"] = new JsonObject
            {
                ["party"] = reply.Party?.RoomId,
                ["squad"] = reply.Squad?.RoomId,
                ["proximity"] = reply.Proximity?.RoomId,
            },
        });
        return reply;

        VoiceChannel Room(string roomId) => new(roomId, voiceUrl, tickets.Issue(roomId, userId));
    }
}
