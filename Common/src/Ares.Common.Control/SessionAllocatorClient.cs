using System.Net;
using System.Text.Json;
using Ares.Common.Endpoints;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Security;

namespace Ares.Common.Control;

/// <summary>
/// Host side of the allocation API of one Raid server. It only talks to that server; it never
/// starts a server or a client. Replies are validated before Host relays anything to players.
/// </summary>
public sealed class SessionAllocatorClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _token;

    /// <summary>Creates a client for the Raid control API at <paramref name="baseUrl"/>.</summary>
    /// <param name="baseUrl">Plain HTTP only on loopback; HTTPS otherwise. No path, query or credentials.</param>
    /// <param name="operatorToken">The operator token shared with Raid.</param>
    /// <param name="handler">Optional message handler (tests). Redirects are never followed.</param>
    /// <param name="timeout">Request timeout; 3 seconds by default.</param>
    /// <exception cref="ArgumentException">Invalid URL or token.</exception>
    public SessionAllocatorClient(Uri baseUrl, string operatorToken, HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        ValidateBaseUrl(baseUrl);
        _token = OperatorToken.Validate(operatorToken);
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(baseUrl.GetLeftPart(UriPartial.Authority)),
            Timeout = timeout ?? TimeSpan.FromSeconds(3),
        };
    }

    /// <summary>
    /// Reserves a raid for <paramref name="request"/>. Returns null when Raid has no capacity
    /// for it yet (HTTP 409).
    /// </summary>
    /// <exception cref="AllocationUnavailableException">Raid unreachable, rejected the request or replied inconsistently.</exception>
    public async Task<Allocation?> ReserveAsync(AllocationRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Loadouts is not null)
        {
            request = request with { Loadouts = InventorySnapshots.ForPlayers(request.PartyMemberIds, request.Loadouts) };
        }

        if (request.Profiles is not null)
        {
            request = request with { Profiles = SquadProfiles.ForPlayers(request.PartyMemberIds, request.Profiles) };
        }

        if (request.Appearances is not null)
        {
            request = request with { Appearances = PlayerAppearances.ForPlayers(request.PartyMemberIds, request.Appearances) };
        }

        Allocation? reply = await PostAsync(AllocationApi.ReservePath, request, cancellationToken).ConfigureAwait(false);
        if (reply is not null && (reply.TicketId != request.TicketId || reply.ScenarioName != request.ScenarioName
            || !reply.PartyMemberIds.SequenceEqual(request.PartyMemberIds)))
        {
            throw new AllocationUnavailableException("Session allocation does not match the ticket");
        }

        if (reply is not null && request.Loadouts is not null && (reply.Loadouts is null
            || !request.Loadouts.Select(InventorySnapshots.Receipt).OrderBy(receipt => receipt.UserId)
                .SequenceEqual(reply.Loadouts.OrderBy(receipt => receipt.UserId))))
        {
            throw new AllocationUnavailableException("Raid did not acknowledge the requested loadout");
        }

        return reply;
    }

    /// <summary>Polls an existing reservation.</summary>
    /// <exception cref="AllocationExpiredException">Raid no longer knows the reservation (HTTP 404).</exception>
    /// <exception cref="AllocationUnavailableException">Raid unreachable or the reservation's identity changed.</exception>
    public async Task<Allocation> StatusAsync(Allocation allocation, CancellationToken cancellationToken = default)
    {
        Allocation? reply = await PostAsync(AllocationApi.StatusPath, new AllocationStatusRequest(allocation.MatchId, allocation.TicketId), cancellationToken).ConfigureAwait(false);
        if (reply is null || reply.MatchId != allocation.MatchId || reply.TicketId != allocation.TicketId
            || reply.ScenarioName != allocation.ScenarioName || !reply.PartyMemberIds.SequenceEqual(allocation.PartyMemberIds)
            || (allocation.Loadouts is not null && (reply.Loadouts is null
                || !allocation.Loadouts.OrderBy(receipt => receipt.UserId).SequenceEqual(reply.Loadouts.OrderBy(receipt => receipt.UserId)))))
        {
            throw new AllocationUnavailableException("Session allocation identity changed");
        }

        return reply.Routes.SequenceEqual(allocation.Routes)
            ? reply
            : throw new AllocationUnavailableException("Session routing credential changed within an allocation");
    }

    /// <summary>
    /// Looks up a persisted reservation after Host has lost its in-memory match id. <paramref name="loadout"/> is one
    /// player's reserved loadout; on a party ticket, the other players' loadouts are not checked.
    /// </summary>
    /// <exception cref="AllocationExpiredException">Raid no longer knows the ticket.</exception>
    /// <exception cref="AllocationUnavailableException">Raid unreachable or the ticket's player/loadout differs.</exception>
    public async Task<Allocation> StatusByTicketAsync(string ticketId, PlayerLoadout loadout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(loadout);
        Allocation? reply = await PostAsync(AllocationApi.StatusPath, new AllocationStatusRequest(null, ticketId), cancellationToken).ConfigureAwait(false);
        if (reply is null || reply.TicketId != ticketId || !reply.PartyMemberIds.Contains(loadout.UserId)
            || reply.Loadouts is not { } receipts || receipts.Count != reply.PartyMemberIds.Count
            || !receipts.Contains(InventorySnapshots.Receipt(loadout)))
        {
            throw new AllocationUnavailableException("Session allocation does not match the persisted reservation");
        }

        return reply;
    }

    /// <summary>
    /// Confirms that the results of the listed players are saved. Raid forgetting the reservation
    /// (HTTP 404) counts as settled.
    /// </summary>
    /// <exception cref="AllocationUnavailableException">Raid unreachable or rejected the request.</exception>
    public async Task SettleAsync(AllocationSettleRequest request, CancellationToken cancellationToken = default)
    {
        await PostAsync(AllocationApi.SettlePath, request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sends a reserved player's new look to this Raid server, which replaces the one it has.</summary>
    /// <param name="request">The ticket and the new look.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <exception cref="InvalidDataException">The look is not a non-empty selection of a player.</exception>
    /// <exception cref="AllocationExpiredException">Raid holds no reservation with that ticket and player (HTTP 404).</exception>
    /// <exception cref="AllocationUnavailableException">Raid unreachable or rejected the request.</exception>
    public async Task UpdateAppearanceAsync(AllocationAppearanceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request = request with { Appearance = PlayerAppearances.ForPlayer(request.Appearance) };
        await PostAsync(AllocationApi.AppearancePath, request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs an admin command on this Raid server (its admin API shares the allocation API's port and token).</summary>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The HTTP status and the reply, also for a refused command.</returns>
    /// <exception cref="AllocationUnavailableException">Raid unreachable or replied without an admin reply.</exception>
    public async Task<(int StatusCode, AdminReply Reply)> AdminAsync(AdminCommand command, CancellationToken cancellationToken = default)
    {
        HttpResponseMessage response;
        try
        {
            using HttpRequestMessage message = new(HttpMethod.Post, AdminApi.CommandPath);
            message.Content = JsonContent(command);
            message.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _token);
            response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException)
        {
            throw new AllocationUnavailableException("Raid admin API unavailable");
        }

        using (response)
        {
            try
            {
                byte[] raw = await ReadLimitedAsync(response.Content, cancellationToken).ConfigureAwait(false);
                AdminReply reply = JsonSerializer.Deserialize<AdminReply>(raw, AllocationApi.JsonOptions)
                    ?? throw new JsonException("Empty admin reply");
                return ((int)response.StatusCode, reply);
            }
            catch (Exception error) when (error is JsonException or InvalidDataException or IOException or TaskCanceledException)
            {
                throw new AllocationUnavailableException("Raid admin API replied without a readable result");
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _http.Dispose();
    }

    private async Task<Allocation?> PostAsync<TRequest>(string path, TRequest body, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            using HttpRequestMessage message = new(HttpMethod.Post, path);
            message.Content = JsonContent(body);
            message.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _token);
            response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException)
        {
            throw new AllocationUnavailableException("Session allocation service unavailable or incompatible");
        }

        using (response)
        {
            switch (response.StatusCode)
            {
                case HttpStatusCode.Conflict when path == AllocationApi.ReservePath:
                    AllocationError? error;
                    try
                    {
                        error = JsonSerializer.Deserialize<AllocationError>(await ReadLimitedAsync(response.Content, cancellationToken).ConfigureAwait(false), AllocationApi.JsonOptions);
                    }
                    catch (Exception failure) when (failure is JsonException or IOException or TaskCanceledException)
                    {
                        throw new AllocationUnavailableException("Invalid allocation conflict response");
                    }

                    return error?.Error == "session_capacity_reached"
                        ? null
                        : throw new AllocationConflictException("Session allocation conflicts with an existing reservation");
                case HttpStatusCode.NotFound when path is AllocationApi.StatusPath or AllocationApi.AppearancePath:
                    throw new AllocationExpiredException("Session allocation no longer exists");
                case HttpStatusCode.NotFound when path == AllocationApi.SettlePath:
                    return null;
                default:
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new AllocationUnavailableException("Session allocation service rejected the request");
                    }

                    if (path is AllocationApi.SettlePath or AllocationApi.AppearancePath)
                    {
                        return null;
                    }

                    break;
            }

            try
            {
                byte[] raw = await ReadLimitedAsync(response.Content, cancellationToken).ConfigureAwait(false);
                Allocation reply = JsonSerializer.Deserialize<Allocation>(raw, AllocationApi.JsonOptions)
                    ?? throw new JsonException("Empty allocation reply");
                Validate(reply);
                return reply;
            }
            catch (Exception error) when (error is JsonException or ArgumentException or InvalidDataException or IOException or TaskCanceledException)
            {
                throw new AllocationUnavailableException("Session allocation service unavailable or incompatible");
            }
        }
    }

    private static ByteArrayContent JsonContent<T>(T body)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(body, AllocationApi.JsonOptions);
        if (data.Length > AllocationApi.MaximumBodyBytes)
        {
            throw new AllocationUnavailableException("Session allocation request is too large");
        }

        ByteArrayContent content = new(data);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        return content;
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using Stream stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        byte[] buffer = new byte[AllocationApi.MaximumBodyBytes + 1];
        int total = 0;
        int read;
        while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total == AllocationApi.MaximumBodyBytes + 1)
            {
                Array.Resize(ref buffer, AllocationApi.MaximumResponseBytes + 1);
            }
        }

        return total <= AllocationApi.MaximumResponseBytes
            ? buffer[..total]
            : throw new InvalidDataException("Oversized allocation response");
    }

    /// <summary>Checks a reply the way Host relies on it; see the allocation API notes.</summary>
    /// <exception cref="InvalidDataException">The reply is not a consistent allocation.</exception>
    public static void Validate(Allocation reply)
    {
        if (!IsCanonicalUuid(reply.MatchId) || !IsCanonicalUuid(reply.TicketId) || string.IsNullOrEmpty(reply.ScenarioName))
        {
            throw new InvalidDataException("Unsupported session allocation identity");
        }

        if (reply is not { State: AllocationStates.Waiting, ServerInitializationState: ServerInitializationStates.Initializing }
            and not { State: AllocationStates.Available, ServerInitializationState: ServerInitializationStates.Ready })
        {
            throw new InvalidDataException("Unsupported session allocation state");
        }

        if (reply.PartyMemberIds.Count == 0 || reply.PartyMemberIds.Any(id => id <= 0)
            || !double.IsFinite(reply.PollingInterval) || reply.PollingInterval is < 0.1 or > 30)
        {
            throw new InvalidDataException("Invalid allocation membership or polling interval");
        }

        if (reply.Loadouts is { } loadouts && (loadouts.Count != reply.PartyMemberIds.Count
            || loadouts.Any(receipt => receipt is not { Revision: >= 0, Sha256.Length: 64 }
                || receipt.Sha256.Any(character => character is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            || !loadouts.Select(receipt => receipt.UserId).Order().SequenceEqual(reply.PartyMemberIds.Order())))
        {
            throw new InvalidDataException("Invalid allocation loadout receipt");
        }

        foreach (RaidResult result in reply.Results ?? [])
        {
            RaidResults.Validate(result);
            if (result.TicketId != reply.TicketId || !reply.PartyMemberIds.Contains(result.UserId))
            {
                throw new InvalidDataException("Raid result does not belong to the allocation");
            }
        }

        GameServerEndpoint endpoint = reply.Gameserver;
        ConnectionHost.Validate(endpoint.Host);
        if (endpoint.Port is < 1 or > 65535)
        {
            throw new InvalidDataException("Invalid allocation endpoint");
        }

        if (!reply.Routes.Select(route => route.UserId).SequenceEqual(reply.PartyMemberIds))
        {
            throw new InvalidDataException("Invalid allocation routes");
        }

        Span<byte> raw = stackalloc byte[18];
        foreach (PlayerRoute route in reply.Routes)
        {
            if (route.RoutingToken.Length > 0 && (route.RoutingToken.Length != 24 || !Convert.TryFromBase64String(route.RoutingToken, raw, out int written)
                || written != 16 || Convert.ToBase64String(raw[..16]) != route.RoutingToken))
            {
                throw new InvalidDataException("Invalid allocation routing credential");
            }
        }

        if (reply.Routes.Where(route => route.RoutingToken.Length > 0).GroupBy(route => route.RoutingToken).Any(group => group.Count() > 1))
        {
            throw new InvalidDataException("Allocation routing credentials are shared between players");
        }

        if (endpoint.ProxyEnabled)
        {
            throw new InvalidDataException("Proxy session allocation is not implemented");
        }
    }

    /// <summary>True for a lowercase, hyphenated UUID string (the only form ARES issues).</summary>
    public static bool IsCanonicalUuid(string? value)
    {
        return value is not null && Guid.TryParseExact(value, "D", out Guid parsed) && parsed.ToString("D") == value;
    }

    private static void ValidateBaseUrl(Uri url)
    {
        if (!url.IsAbsoluteUri || url.Scheme is not ("http" or "https") || string.IsNullOrEmpty(url.Host)
            || url.UserInfo.Length > 0 || url.Query.Length > 0 || url.Fragment.Length > 0
            || url.AbsolutePath is not ("" or "/")
            || (url.Scheme == "http" && !Loopback.IsLoopbackHost(url.Host)))
        {
            throw new ArgumentException("Session control requires loopback HTTP or verified HTTPS", nameof(url));
        }
    }
}

/// <summary>The allocation service could not be used.</summary>
public class AllocationUnavailableException(string message) : Exception(message);

/// <summary>The ticket already has a reservation with different players or loadout data.</summary>
public sealed class AllocationConflictException(string message) : AllocationUnavailableException(message);

/// <summary>The reservation no longer exists (e.g. Raid restarted).</summary>
public sealed class AllocationExpiredException(string message) : AllocationUnavailableException(message);
