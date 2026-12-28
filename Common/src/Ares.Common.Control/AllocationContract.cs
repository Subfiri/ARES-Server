using System.Text.Json;
using System.Text.Json.Serialization;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Structs.Net.Replication;

namespace Ares.Common.Control;

/// <summary>Host → Raid: reserve a raid for a matchmaking ticket.</summary>
/// <param name="TicketId">The matchmaking ticket (canonical UUID).</param>
/// <param name="ScenarioName">Matchmaking scenario; a Raid takes parties of the one it was started for.</param>
/// <param name="PartyMemberIds">Tenancy user ids of the players in the party.</param>
/// <param name="Loadouts">Optional inventory snapshot per player; omitted requests use empty loadouts.</param>
/// <param name="Profiles">Optional public squad profiles, one per player.</param>
/// <param name="Appearances">
/// Optional character appearance per player, keyed by user id; omitted requests use the default look.
/// </param>
/// <param name="MapCondition">Key of the map condition the party queued for, or null for a regular raid; a Raid takes parties of the one it was started for.</param>
public sealed record AllocationRequest(string TicketId, string ScenarioName, IReadOnlyList<long> PartyMemberIds,
    IReadOnlyList<PlayerLoadout>? Loadouts = null, IReadOnlyList<CompactPlayerProfile>? Profiles = null,
    IReadOnlyList<PlayerAppearance>? Appearances = null, string? MapCondition = null);

/// <summary>Host → Raid: poll a reservation. Several tickets can share one raid, so the ticket is the key.</summary>
/// <param name="MatchId">The match id returned by the reservation, or null to look up a persisted ticket.</param>
/// <param name="TicketId">The ticket the reservation was made for.</param>
public sealed record AllocationStatusRequest(string? MatchId, string? TicketId = null);

/// <summary>Raid → Host: the state of one reservation.</summary>
/// <param name="TicketId">The ticket the reservation was made for.</param>
/// <param name="MatchId">Raid-assigned match id (canonical UUID).</param>
/// <param name="ScenarioName">The reserved scenario.</param>
/// <param name="PartyMemberIds">Players admitted to the raid.</param>
/// <param name="State">See <see cref="AllocationStates"/>.</param>
/// <param name="ServerInitializationState">See <see cref="ServerInitializationStates"/>.</param>
/// <param name="PollingInterval">Seconds the client should wait between status polls.</param>
/// <param name="Gameserver">Where players connect.</param>
/// <param name="Routes">Each admitted player's own routing credential, in <paramref name="PartyMemberIds"/> order.</param>
/// <param name="Loadouts">Receipts for the loadouts accepted by Raid, absent for older allocation services.</param>
/// <param name="Results">Finished players' results awaiting settlement; absent while none.</param>
public sealed record Allocation(
    string TicketId,
    string MatchId,
    string ScenarioName,
    IReadOnlyList<long> PartyMemberIds,
    string State,
    string ServerInitializationState,
    double PollingInterval,
    GameServerEndpoint Gameserver,
    IReadOnlyList<PlayerRoute> Routes,
    IReadOnlyList<LoadoutReceipt>? Loadouts = null,
    IReadOnlyList<RaidResult>? Results = null)
{
    /// <summary>The routing credential that admits one of the allocation's players.</summary>
    /// <param name="userId">A player of <see cref="PartyMemberIds"/>.</param>
    /// <returns>Base64 of the player's 16-byte credential, or empty.</returns>
    /// <exception cref="KeyNotFoundException">The player is not part of the allocation.</exception>
    public string RoutingTokenFor(long userId)
    {
        foreach (PlayerRoute route in Routes)
        {
            if (route.UserId == userId)
            {
                return route.RoutingToken;
            }
        }

        throw new KeyNotFoundException("The player has no route in this allocation");
    }
}

/// <summary>One player's credential for an allocation: every party member connects with their own.</summary>
/// <param name="UserId">Tenancy user id.</param>
/// <param name="RoutingToken">Base64 of the 16-byte routing credential, or empty.</param>
public sealed record PlayerRoute(long UserId, string RoutingToken);

/// <summary>Host → Raid: confirms the results for these players are saved. Idempotent.</summary>
/// <param name="TicketId">The ticket the reservation was made for.</param>
/// <param name="MatchId">The match id of the reservation.</param>
/// <param name="UserIds">Players whose results Host has saved.</param>
public sealed record AllocationSettleRequest(string TicketId, string MatchId, IReadOnlyList<long> UserIds);

/// <summary>
/// Host → Raid: a reserved player's new look, which replaces the one the raid has; characters already shown change
/// with it. Repeating it changes nothing.
/// </summary>
/// <param name="TicketId">The ticket the reservation was made for.</param>
/// <param name="Appearance">The new look; its user is one of the ticket's players.</param>
public sealed record AllocationAppearanceRequest(string TicketId, PlayerAppearance Appearance);

/// <summary>The player-reachable raid endpoint of an allocation.</summary>
/// <param name="Name">Raid server name.</param>
/// <param name="Host">IPv4 address or DNS name players connect to.</param>
/// <param name="Port">UDP port.</param>
/// <param name="SecretKey">Unused; always empty.</param>
/// <param name="ProxyEnabled">Proxied transport; not implemented, always false.</param>
/// <param name="DatacenterIcaoCode">Datacenter label shown to the client.</param>
public sealed record GameServerEndpoint(
    string Name,
    string Host,
    int Port,
    string SecretKey,
    bool ProxyEnabled,
    string DatacenterIcaoCode);

/// <summary>Values of <see cref="Allocation.State"/>.</summary>
public static class AllocationStates
{
    /// <summary>Reserved; the raid is still preparing.</summary>
    public const string Waiting = "WAITING";

    /// <summary>The raid accepts its players.</summary>
    public const string Available = "AVAILABLE";

    /// <summary>The reservation was lost (Host-side state; never sent by Raid).</summary>
    public const string Expired = "EXPIRED";
}

/// <summary>Values of <see cref="Allocation.ServerInitializationState"/>.</summary>
public static class ServerInitializationStates
{
    /// <summary>Paired with <see cref="AllocationStates.Waiting"/>.</summary>
    public const string Initializing = "INITIALIZING";

    /// <summary>Paired with <see cref="AllocationStates.Available"/>.</summary>
    public const string Ready = "READY";

    /// <summary>Paired with <see cref="AllocationStates.Expired"/>.</summary>
    public const string Failure = "FAILURE";
}

/// <summary>Error body of a rejected allocation API call.</summary>
/// <param name="Error">Machine-readable reason.</param>
public sealed record AllocationError(string Error);

/// <summary>Paths and JSON settings of the allocation API.</summary>
public static class AllocationApi
{
    /// <summary>Reserve endpoint path.</summary>
    public const string ReservePath = "/allocations/reserve";

    /// <summary>Status endpoint path.</summary>
    public const string StatusPath = "/allocations/status";

    /// <summary>Settle endpoint path.</summary>
    public const string SettlePath = "/allocations/settle";

    /// <summary>Appearance update endpoint path.</summary>
    public const string AppearancePath = "/allocations/appearance";

    /// <summary>Largest request, and largest response without what plugins add to it, in bytes.</summary>
    public const int MaximumBodyBytes = 262144;

    /// <summary>
    /// Largest response, in bytes: what plugins add to the results of a party has room of its own, for more players than a party holds, so it
    /// cannot make a response too large.
    /// </summary>
    public const int MaximumResponseBytes = MaximumBodyBytes + (16 * PluginResults.MaximumPlayerBytes);

    /// <summary>camelCase JSON; missing or null required members are rejected.</summary>
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
    };
}
