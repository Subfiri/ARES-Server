using Ares.Common.Control;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Structs.Backend.Matchmaking;

namespace Ares.Host.Services.Matchmaking;

/// <summary>A started Raid server. It hosts one raid and exits once that raid is over.</summary>
public interface IRaidServer : IDisposable
{
    /// <summary>The server's allocation API.</summary>
    SessionAllocatorClient Allocator { get; }

    /// <summary>True once the server has exited.</summary>
    bool HasExited { get; }

    /// <summary>The last line the server wrote to its error output so far, or null.</summary>
    string? LastError { get; }
}

/// <summary>What the tickets of one raid have in common: a raid takes no ticket of another queue.</summary>
/// <param name="Scenario">Name of the matchmaking scenario.</param>
/// <param name="MapCondition">Name of the map condition, or null for a plain raid.</param>
public sealed record RaidQueue(string Scenario, string? MapCondition)
{
    /// <summary>Whether each of its raids is for one player alone, whatever the fleet lets into the others: nobody joins one, not even its player again.</summary>
    public bool IsPrivate => Scenario == ScenarioNames.Onboarding;
}

/// <summary>Starts Raid servers.</summary>
public interface IRaidStarter
{
    /// <summary>Starts the Raid server for <paramref name="slot"/>; each slot has its own ports.</summary>
    /// <param name="slot">0 up to the raid capacity minus one.</param>
    /// <param name="queue">The queue the raid is for.</param>
    /// <exception cref="AllocationUnavailableException">The server could not be started.</exception>
    IRaidServer Start(int slot, RaidQueue queue);
}

/// <summary>The raid of a ticket failed to start as many times in a row as the fleet allows; the fleet stopped trying for that ticket.</summary>
/// <param name="attempts">How many starts failed in a row.</param>
/// <param name="lastError">The last error line of the servers that failed, or null when none wrote one.</param>
public sealed class RaidStartFailedException(int attempts, string? lastError)
    : AllocationUnavailableException($"The raid failed to start {attempts} times in a row")
{
    /// <summary>How many starts failed in a row.</summary>
    public int Attempts => attempts;

    /// <summary>The last error line of the servers that failed, or null when none wrote one.</summary>
    public string? LastError => lastError;
}

/// <summary>A raid running on the fleet.</summary>
/// <param name="Slot">Its slot.</param>
/// <param name="Queue">The queue its tickets come from.</param>
/// <param name="MatchId">Its id, the match id; null while its server starts.</param>
/// <param name="Players">User ids of the players reserved in it.</param>
public sealed record RunningRaid(int Slot, RaidQueue Queue, string? MatchId, IReadOnlyList<long> Players);

/// <summary>A ticket placed in a raid.</summary>
/// <param name="MatchId">The raid.</param>
/// <param name="Joined">User ids of the ticket's players.</param>
/// <param name="Present">User ids of the players of the raid's other tickets.</param>
public sealed record RaidPlacement(string MatchId, IReadOnlyList<long> Joined, IReadOnlyList<long> Present);

/// <summary>
/// The Raid servers Host starts during matchmaking: one per raid, at most <c>capacity</c> at once.
/// A new ticket joins a running raid of its queue that still takes parties, else starts a new server. A slot is
/// freed when its server exits, which it does once its raid is over. Every account shares one fleet,
/// so calls take turns. A server that exits, fails to start or does not answer in time before its raid
/// exists is a failed start of its ticket's raid; after <c>startAttempts</c> in a row the ticket gives up.
/// A ticket of a private queue (<see cref="RaidQueue.IsPrivate"/>) always starts a server of its own, in one of the <c>privateCapacity</c>
/// slots after the others, so that new players and everyone else don't wait for each other.
/// </summary>
/// <param name="starter">Starts the servers.</param>
/// <param name="capacity">Most raids running at once, without the private ones.</param>
/// <param name="players">Most players in one raid; above 1, a new ticket waits for a starting raid of its queue instead of starting another.</param>
/// <param name="time">Clock for the startup timeout.</param>
/// <param name="startAttempts">Failed starts in a row after which a ticket gives up.</param>
/// <param name="privateCapacity">Most private raids running at once, on top of the others.</param>
public sealed class RaidFleet(IRaidStarter starter, int capacity, int players, TimeProvider time, int startAttempts = HostSettings.DefaultRaidStartAttempts,
    int privateCapacity = HostSettings.DefaultOnboardingRaids) : IDisposable
{
    /// <summary>How long a new server may take to answer its allocation API.</summary>
    private static readonly TimeSpan s_startupTimeout = TimeSpan.FromSeconds(30);

    private readonly Dictionary<int, Slot> _slots = [];
    private readonly Dictionary<string, StartFailures> _startFailures = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _lock = new(1, 1);

    // Held, besides the turn lock, while the slots change, so that Running can read them without waiting its turn.
    private readonly Lock _state = new();

    /// <summary>Raised, outside the fleet's lock, each time a reservation places a ticket in a raid.</summary>
    public event Action<RaidPlacement>? Placed;

    /// <summary>
    /// Reserves a raid for <paramref name="request"/>: the ticket's own raid, a running raid that takes
    /// it, or a newly started server. Returns null while a server starts or while every slot is busy; the
    /// client keeps polling. A reservation clears the ticket's failed starts.
    /// </summary>
    /// <exception cref="RaidStartFailedException">The ticket's raid failed to start too many times in a row; the next call starts afresh.</exception>
    /// <exception cref="AllocationUnavailableException">The server failed to start or rejected the request.</exception>
    public async Task<Allocation?> ReserveAsync(AllocationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Allocation? allocation;
        long[] present = [];
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            allocation = await ReserveLockedAsync(request, cancellationToken).ConfigureAwait(false);
            if (allocation is not null)
            {
                _startFailures.Remove(request.TicketId);
                present = [.. _slots.Values.Where(slot => slot.MatchId == allocation.MatchId)
                    .SelectMany(slot => slot.Tickets.Where(ticket => ticket.Key != request.TicketId).SelectMany(ticket => ticket.Value))];
            }
        }
        finally
        {
            _lock.Release();
        }

        if (allocation is not null)
        {
            Placed?.Invoke(new RaidPlacement(allocation.MatchId, request.PartyMemberIds, present));
        }

        return allocation;
    }

    /// <summary>Polls a reservation.</summary>
    /// <exception cref="AllocationExpiredException">Its reservation or raid is over.</exception>
    /// <exception cref="AllocationUnavailableException">Its server is unreachable or replied inconsistently.</exception>
    public Task<Allocation> StatusAsync(Allocation allocation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        return ReservedAsync(allocation.TicketId, item => item.MatchId == allocation.MatchId,
            client => client.StatusAsync(allocation, cancellationToken), cancellationToken);
    }

    /// <summary>Looks up a persisted reservation by its ticket.</summary>
    /// <exception cref="AllocationExpiredException">No running raid holds the ticket.</exception>
    /// <exception cref="AllocationUnavailableException">Its server is unreachable or the reservation differs.</exception>
    public Task<Allocation> StatusByTicketAsync(string ticketId, PlayerLoadout loadout, CancellationToken cancellationToken)
    {
        return ReservedAsync(ticketId, item => item.MatchId is not null,
            client => client.StatusByTicketAsync(ticketId, loadout, cancellationToken), cancellationToken);
    }

    /// <summary>Confirms to the ticket's raid that the players' results are saved, so it drops them. Nothing to confirm once the raid is gone.</summary>
    /// <exception cref="AllocationUnavailableException">Its server is unreachable or rejected the request.</exception>
    public async Task SettleAsync(Allocation allocation, IReadOnlyList<long> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            RemoveExited();
            (_, Slot? slot) = Find(item => item.Tickets.ContainsKey(allocation.TicketId) && item.MatchId == allocation.MatchId);
            if (slot is not null)
            {
                await slot.Server.Allocator.SettleAsync(new AllocationSettleRequest(allocation.TicketId, allocation.MatchId, userIds), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Sends a reserved player's new look to the raid that holds their ticket.</summary>
    /// <param name="ticketId">The reserved ticket.</param>
    /// <param name="appearance">The new look.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Whether a running raid holds the ticket; nothing is sent otherwise.</returns>
    /// <exception cref="AllocationExpiredException">The raid no longer holds the ticket or the player.</exception>
    /// <exception cref="AllocationUnavailableException">Its server is unreachable or rejected the look.</exception>
    public async Task<bool> UpdateAppearanceAsync(string ticketId, PlayerAppearance appearance, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticketId);
        ArgumentNullException.ThrowIfNull(appearance);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            RemoveExited();
            (_, Slot? slot) = Find(item => item.MatchId is not null && item.Tickets.ContainsKey(ticketId));
            if (slot is null)
            {
                return false;
            }

            await slot.Server.Allocator.UpdateAppearanceAsync(new AllocationAppearanceRequest(ticketId, appearance), cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Stops the server started for a cancelled ticket that has no raid yet and forgets its failed starts.</summary>
    /// <param name="ticketId">The cancelled ticket.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Whether no running raid holds the ticket, so its loadout can be released.</returns>
    public async Task<bool> CancelAsync(string ticketId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _startFailures.Remove(ticketId);
            (int index, Slot? slot) = Find(item => item.MatchId is null && item.Tickets.ContainsKey(ticketId));
            if (slot is not null)
            {
                Stop(index);
            }

            RemoveExited();
            (_, Slot? running) = Find(item => item.Tickets.ContainsKey(ticketId));
            return running is null;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Takes a ticket out of its raid, whose player has left it for good. A raid without another ticket is stopped, so what it had yet to report is lost.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    public async Task LeaveAsync(string ticketId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            (int index, Slot? slot) = Find(item => item.Tickets.ContainsKey(ticketId));
            if (slot is not null)
            {
                Leave(index, slot, ticketId);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>The raids running now, in slot order, without waiting for a call in progress.</summary>
    /// <returns>Each raid's slot, its id (the match id; null while its server starts) and the players of its tickets.</returns>
    public IReadOnlyList<RunningRaid> Running()
    {
        lock (_state)
        {
            return [.. _slots.Where(pair => !pair.Value.Server.HasExited).OrderBy(pair => pair.Key)
                .Select(pair => new RunningRaid(pair.Key, pair.Value.Queue, pair.Value.MatchId, [.. pair.Value.Tickets.Values.SelectMany(ticketPlayers => ticketPlayers)]))];
        }
    }

    /// <summary>Runs an admin command on one running raid.</summary>
    /// <param name="raid">The raid's id (its match id), or the start of it when no other raid's id starts the same way; case is ignored.</param>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>
    /// The raid's match id (null when none was chosen), the HTTP status and the reply. No matching raid gives status 404 and
    /// <see cref="AdminApi.RaidNotFound"/>, several give 409 and <see cref="AdminApi.RaidAmbiguous"/>; a raid that cannot
    /// be reached gives 503 and <c>raid_unreachable</c>.
    /// </returns>
    public async Task<(string? MatchId, int StatusCode, AdminReply Reply)> AdminAsync(string raid, AdminCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(raid);
        ArgumentNullException.ThrowIfNull(command);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            RemoveExited();
            Slot[] matches = raid.Length == 0 ? [] : [.. _slots.OrderBy(pair => pair.Key).Select(pair => pair.Value)
                .Where(slot => slot.MatchId?.StartsWith(raid, StringComparison.OrdinalIgnoreCase) == true)];
            if (matches is not [{ MatchId: { } matchId } target])
            {
                return matches.Length == 0
                    ? (null, 404, new AdminReply([$"No running raid has the id {raid}."], AdminApi.RaidNotFound))
                    : (null, 409, new AdminReply([$"{matches.Length} running raids have ids starting with {raid}; type more of the id."], AdminApi.RaidAmbiguous));
            }

            try
            {
                (int status, AdminReply reply) = await target.Server.Allocator.AdminAsync(command, cancellationToken).ConfigureAwait(false);
                return (matchId, status, reply);
            }
            catch (AllocationUnavailableException error)
            {
                return (matchId, 503, new AdminReply([error.Message], "raid_unreachable"));
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Stops every server.</summary>
    public void Dispose()
    {
        _lock.Wait();
        try
        {
            foreach (int index in _slots.Keys.ToArray())
            {
                Stop(index);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<Allocation?> ReserveLockedAsync(AllocationRequest request, CancellationToken cancellationToken)
    {
        RemoveExited();
        ThrowIfGaveUp(request.TicketId);
        (int index, Slot? slot) = Find(item => item.Tickets.ContainsKey(request.TicketId));
        if (slot is null)
        {
            if (await JoinAsync(request, cancellationToken).ConfigureAwait(false) is { } joined)
            {
                return joined;
            }

            RaidQueue queue = QueueOf(request);
            index = FreeSlot(queue);
            if (index < 0 || (players > 1 && !queue.IsPrivate && _slots.Values.Any(item => item.MatchId is null && item.Queue == queue)))
            {
                return null;
            }

            IRaidServer server;
            try
            {
                server = starter.Start(index, queue);
            }
            catch (AllocationUnavailableException error)
            {
                CountFailedStart([request.TicketId], error.Message);
                ThrowIfGaveUp(request.TicketId);
                throw;
            }

            slot = new Slot(server, queue, time.GetTimestamp());
            lock (_state)
            {
                slot.Tickets[request.TicketId] = request.PartyMemberIds;
                _slots[index] = slot;
            }
        }

        Allocation? allocation;
        try
        {
            allocation = await slot.Server.Allocator.ReserveAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (AllocationUnavailableException error) when (error is not AllocationConflictException && slot.MatchId is null
            && !slot.Server.HasExited && time.GetElapsedTime(slot.Started) < s_startupTimeout)
        {
            return null;
        }
        catch (AllocationUnavailableException error) when (slot.MatchId is null)
        {
            string? lastError = slot.Server.LastError;
            Stop(index);
            if (error is AllocationConflictException)
            {
                throw;
            }

            // It exited or did not answer in time.
            CountFailedStart(slot.Tickets.Keys, lastError);
            ThrowIfGaveUp(request.TicketId);
            throw;
        }

        if (allocation is null)
        {
            // The raid no longer holds this ticket; the next poll looks for another raid.
            Leave(index, slot, request.TicketId);
            return null;
        }

        lock (_state)
        {
            slot.MatchId = allocation.MatchId;
        }

        return allocation;
    }

    // The first slot a raid of a queue can start in; -1 when they are all busy.
    private int FreeSlot(RaidQueue queue)
    {
        (int first, int count) = queue.IsPrivate ? (capacity, privateCapacity) : (0, capacity);
        return Enumerable.Range(first, count).FirstOrDefault(slot => !_slots.ContainsKey(slot), -1);
    }

    private static RaidQueue QueueOf(AllocationRequest request) => new(request.ScenarioName, request.MapCondition);

    /// <summary>Offers the ticket to each running raid of its queue that still takes parties; a private raid takes none.</summary>
    private async Task<Allocation?> JoinAsync(AllocationRequest request, CancellationToken cancellationToken)
    {
        RaidQueue queue = QueueOf(request);
        if (queue.IsPrivate)
        {
            return null;
        }

        foreach (Slot slot in _slots.OrderBy(pair => pair.Key).Select(pair => pair.Value)
            .Where(item => item.MatchId is not null && !item.Full && item.Queue == queue))
        {
            Allocation? allocation;
            bool unavailable = false;
            try
            {
                allocation = await slot.Server.Allocator.ReserveAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (AllocationUnavailableException)
            {
                unavailable = true;
                allocation = null;
            }

            if (allocation?.MatchId != slot.MatchId)
            {
                // Only close the slot permanently if a solo ticket was actually rejected (window closed or raid stopped taking
                // players), never on a transient network/HTTP outage. A larger squad rejection shouldn't block smaller backfills.
                if (!unavailable && request.PartyMemberIds.Count == 1)
                {
                    slot.Full = true;
                }

                continue;
            }

            lock (_state)
            {
                slot.Tickets[request.TicketId] = request.PartyMemberIds;
            }

            return allocation;
        }

        return null;
    }

    private async Task<Allocation> ReservedAsync(string ticketId, Func<Slot, bool> match, Func<SessionAllocatorClient, Task<Allocation>> status,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            RemoveExited();
            (int index, Slot? slot) = Find(item => item.Tickets.ContainsKey(ticketId) && match(item));
            if (slot is null)
            {
                throw new AllocationExpiredException("The raid is over");
            }

            try
            {
                return await status(slot.Server.Allocator).ConfigureAwait(false);
            }
            catch (AllocationExpiredException)
            {
                // This ticket's reservation is over; the server exits on its own once its raid is.
                Leave(index, slot, ticketId);
                throw;
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private (int Index, Slot? Slot) Find(Func<Slot, bool> match)
    {
        foreach ((int index, Slot slot) in _slots)
        {
            if (match(slot))
            {
                return (index, slot);
            }
        }

        return (-1, null);
    }

    /// <summary>Forgets a ticket; a raid left without tickets is stopped.</summary>
    private void Leave(int index, Slot slot, string ticketId)
    {
        lock (_state)
        {
            slot.Tickets.Remove(ticketId);
        }

        if (slot.Tickets.Count == 0)
        {
            Stop(index);
        }
    }

    /// <summary>Stops exited servers; one that exited before its raid existed counts as a failed start of its tickets.</summary>
    private void RemoveExited()
    {
        foreach ((int index, Slot slot) in _slots.ToArray())
        {
            if (!slot.Server.HasExited)
            {
                continue;
            }

            if (slot.MatchId is null)
            {
                CountFailedStart(slot.Tickets.Keys, slot.Server.LastError);
            }

            Stop(index);
        }
    }

    private void CountFailedStart(IEnumerable<string> tickets, string? lastError)
    {
        foreach (string ticket in tickets)
        {
            StartFailures previous = _startFailures.GetValueOrDefault(ticket);
            _startFailures[ticket] = new StartFailures(previous.Count + 1, lastError ?? previous.LastError);
        }
    }

    /// <summary>Gives up on a ticket whose raid failed to start too many times in a row; its next reservation starts afresh.</summary>
    private void ThrowIfGaveUp(string ticketId)
    {
        if (!_startFailures.TryGetValue(ticketId, out StartFailures failures) || failures.Count < startAttempts)
        {
            return;
        }

        _startFailures.Remove(ticketId);
        throw new RaidStartFailedException(failures.Count, failures.LastError);
    }

    private void Stop(int index)
    {
        Slot? slot;
        lock (_state)
        {
            _slots.Remove(index, out slot);
        }

        slot?.Server.Dispose();
    }

    private sealed class Slot(IRaidServer server, RaidQueue queue, long started)
    {
        /// <summary>The queue of the raid; only its tickets join.</summary>
        public RaidQueue Queue { get; } = queue;

        /// <summary>Tickets reserved in this raid, with their players.</summary>
        public Dictionary<string, IReadOnlyList<long>> Tickets { get; } = [];

        public IRaidServer Server { get; } = server;

        public long Started { get; } = started;

        public string? MatchId { get; set; }

        /// <summary>True once the raid turned a party away; it is not offered more.</summary>
        public bool Full { get; set; }
    }

    /// <summary>A ticket's failed raid starts in a row and the last error line they wrote.</summary>
    private readonly record struct StartFailures(int Count, string? LastError);
}
