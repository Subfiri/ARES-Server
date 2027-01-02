using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Identity;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Persistence;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Matchmaking;
using Ares.Structs.Backend.Profiles;
using Ares.Structs.Backend.Social;
using Ares.Structs.Net.Replication;

namespace Ares.Host.Services.Matchmaking;

/// <summary>One account's services a party ticket uses: what it reserves, shows and notifies.</summary>
/// <param name="UserId">The account's tenancy user id.</param>
/// <param name="Inventory">The loadout reserved for the raid.</param>
/// <param name="Profiles">The profile sent to the raid and shown in the squad.</param>
/// <param name="Notifications">The account's notification stream.</param>
/// <param name="Settings">Optional account settings used to read free-loadout selection.</param>
/// <param name="FreeLoadout">Optional free-loadout configuration.</param>
/// <param name="FreeLoadoutRng">Optional RNG function for deterministic free-loadout weapon rolls.</param>
public sealed record MatchMember(long UserId, InventoryStore Inventory, ProfileFactory Profiles, NotificationStream Notifications,
    AccountStore? Settings = null, FreeLoadoutConfig? FreeLoadout = null, Func<int, int>? FreeLoadoutRng = null);

/// <summary>
/// The tickets of parties with several members, shared by every member: the leader starts one, each other member
/// confirms it, and the first status poll after every member confirmed reserves the raid for all of them. A ticket
/// waits here until it is assigned or cancelled; members keep their own reference to it. Has its own lock and never
/// takes a player gate.
/// </summary>
public sealed class PartyMatches
{
    private readonly RaidFleet? _raids;
    private readonly JsonEventLog _log;
    private readonly int _maxPartySize;
    private readonly TimeSpan _confirmTimeout;
    private readonly TimeProvider? _time;
    private readonly Lock _lock = new();
    private readonly Dictionary<long, MatchMember> _members = [];
    private readonly Dictionary<string, PartyMatch> _waiting = new(StringComparer.Ordinal);

    /// <summary>Creates the waiting-ticket registry enforcing positive <paramref name="maxPartySize"/> and non-negative <paramref name="confirmTimeout"/>.</summary>
    public PartyMatches(RaidFleet? raids, JsonEventLog log, int maxPartySize, TimeSpan confirmTimeout, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(log);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPartySize);
        ArgumentOutOfRangeException.ThrowIfLessThan(confirmTimeout, TimeSpan.Zero);
        _raids = raids;
        _log = log;
        _maxPartySize = maxPartySize;
        _confirmTimeout = confirmTimeout;
        _time = time;
    }

    /// <summary>Most players in one party, the squad size of a party raid.</summary>
    public int MaxPartySize => _maxPartySize;

    /// <summary>How long members have to confirm a started ticket.</summary>
    public TimeSpan ConfirmTimeout => _confirmTimeout;

    /// <summary>Makes a loaded account available to party tickets.</summary>
    public void Register(MatchMember member)
    {
        ArgumentNullException.ThrowIfNull(member);
        lock (_lock)
        {
            _members[member.UserId] = member;
        }
    }

    /// <summary>Forgets an unloaded account and cancels any waiting tickets that include it.</summary>
    public void Unregister(long userId)
    {
        PartyMatch[] affected;
        lock (_lock)
        {
            _members.Remove(userId);
            affected = [.. _waiting.Values.Where(match => match.Members.Any(member => member.UserId == userId))];
        }

        foreach (PartyMatch match in affected)
        {
            _ = CancelAsync(match, userId);
        }
    }

    /// <summary>Cancels the waiting tickets of a party a player joined or left.</summary>
    public void OnPartyChanged(PartyChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        PartyMatch[] affected;
        lock (_lock)
        {
            affected = [.. _waiting.Values.Where(match => match.Members.Any(member => member.UserId == change.Player || change.Members.Contains(member.UserId)))];
        }

        foreach (PartyMatch match in affected)
        {
            _ = CancelAsync(match, change.Player);
        }
    }

    /// <summary>Returns true when any loaded member in <paramref name="roster"/> currently has a free loadout selected.</summary>
    internal bool AnyFreeLoadout(PartyRoster roster)
    {
        ArgumentNullException.ThrowIfNull(roster);
        lock (_lock)
        {
            return roster.Members.Any(entry => _members.TryGetValue(entry.UserId, out MatchMember? member) && member.Settings?.IsFreeLoadoutSelected() == true);
        }
    }

    /// <summary>
    /// Starts the party ticket <paramref name="ticketId"/> for every member of <paramref name="roster"/>, the leader
    /// confirmed, and tells the other members. The raid gets <paramref name="mapCondition"/>, null for none. Null when a member is not loaded.
    /// </summary>
    internal PartyMatch? Start(string ticketId, string scenarioName, string? mapCondition, string region, PartyRoster roster, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(roster);
        if (string.IsNullOrWhiteSpace(ticketId) || roster.Members.Count == 0 || roster.Members.Count > _maxPartySize)
        {
            return null;
        }

        PartyMatch match;
        lock (_lock)
        {
            List<MatchMember> members = [];
            foreach (PartyRosterMember member in roster.Members)
            {
                if (!_members.TryGetValue(member.UserId, out MatchMember? loaded))
                {
                    return null;
                }

                members.Add(loaded);
            }

            match = new PartyMatch(ticketId, scenarioName, mapCondition, region, roster.PartyId, members, now, _log, _time ?? TimeProvider.System);
            _waiting[ticketId] = match;
        }

        SocialMatchmakingStartNotification start = new(region, ticketId, roster.PartyId);
        foreach (MatchMember member in match.Members.Skip(1))
        {
            member.Notifications.Publish(start);
        }

        _log.Write(new JsonObject { ["local_matchmaking"] = "party_started", ["party"] = roster.PartyId, ["members"] = match.Members.Count });
        return match;
    }

    /// <summary>The waiting ticket <paramref name="ticketId"/>, or null.</summary>
    internal PartyMatch? Find(string? ticketId)
    {
        lock (_lock)
        {
            return ticketId is null ? null : _waiting.GetValueOrDefault(ticketId);
        }
    }

    /// <summary>Stops waiting for a ticket that was assigned a raid or whose raid failed to start.</summary>
    internal void Finished(PartyMatch match)
    {
        lock (_lock)
        {
            _waiting.Remove(match.TicketId);
        }
    }

    /// <summary>
    /// Cancels a ticket that has no raid yet on behalf of <paramref name="by"/>: stops its starting server, releases
    /// every member's reservation for it and tells the other members.
    /// </summary>
    /// <returns>False when the ticket already has a raid or was cancelled before.</returns>
    internal async Task<bool> CancelAsync(PartyMatch match, long by)
    {
        if (!await match.CancelAsync(by).ConfigureAwait(false))
        {
            return false;
        }

        lock (_lock)
        {
            _waiting.Remove(match.TicketId);
        }

        try
        {
            if (_raids is not null)
            {
                await _raids.CancelAsync(match.TicketId, CancellationToken.None).ConfigureAwait(false);
            }

            foreach (MatchMember member in match.Members)
            {
                member.Inventory.Release(match.TicketId);
            }
        }
        catch (Exception error) when (error is AllocationUnavailableException or InvalidOperationException or InvalidDataException)
        {
            _log.Write("local_matchmaking_cancel_error", error.Message);
        }

        SocialMatchmakingCancelNotification cancelled = new(match.TicketId);
        foreach (MatchMember member in match.Members.Where(member => member.UserId != by))
        {
            member.Notifications.Publish(cancelled);
        }

        _log.Write(new JsonObject { ["local_matchmaking"] = "party_cancelled", ["party"] = match.PartyId, ["by"] = by });
        return true;
    }
}

/// <summary>One party ticket. Its state has its own lock; one reservation attempt runs at a time.</summary>
internal sealed class PartyMatch(string ticketId, string scenarioName, string? mapCondition, string region, string partyId, IReadOnlyList<MatchMember> members,
    DateTimeOffset started, JsonEventLog log, TimeProvider time)
{
    private readonly Lock _lock = new();
    private readonly HashSet<long> _confirmed = [members[0].UserId];

    // Each member's free loadout, or null for their own, the same for every try: a Raid server that answered too late already
    // holds the ticket with them. Only the reservation attempt in progress adds to it, under the lock.
    private readonly Dictionary<long, PlayerLoadoutState?> _generated = [];
    private Task<(ServiceReply? Error, Allocation? Allocation)>? _reserving;
    private Allocation? _allocation;
    private long? _cancelledBy;
    private bool _startFailed;

    public string TicketId => ticketId;

    public string PartyId => partyId;

    /// <summary>The map condition in force when the leader started the ticket, or null for none.</summary>
    public string? MapCondition => mapCondition;

    /// <summary>The members, leader first.</summary>
    public IReadOnlyList<MatchMember> Members => members;

    /// <summary>The raid reserved for every member, once there is one.</summary>
    public Allocation? Allocation
    {
        get
        {
            lock (_lock)
            {
                return _allocation;
            }
        }
    }

    /// <summary>True once the ticket ended without a raid: a member cancelled it or its raid failed to start.</summary>
    public bool Failed
    {
        get
        {
            lock (_lock)
            {
                return _cancelledBy is not null || _startFailed;
            }
        }
    }

    /// <summary>The ticket as every member sees it.</summary>
    public MatchTicket View()
    {
        lock (_lock)
        {
            string state = _cancelledBy is not null || _startFailed ? MatchStates.Failed : _allocation is not null ? MatchStates.Completed : MatchStates.Matching;
            return new MatchTicket(ticketId, MatchmakingService.PollingInterval, region, state, 0, [.. members.Select(member => member.UserId)],
                [.. members.Select(member => member.UserId).Where(_confirmed.Contains)], scenarioName,
                _allocation is null ? null : new RedirectInfo(RedirectTargets.GameServer, _allocation.MatchId), _cancelledBy);
        }
    }

    /// <summary>Adds a member's confirmation; false once the ticket ended or when <paramref name="userId"/> is not a member.</summary>
    public bool Confirm(long userId)
    {
        lock (_lock)
        {
            if (_cancelledBy is not null || _startFailed || members.All(member => member.UserId != userId))
            {
                return false;
            }

            _confirmed.Add(userId);
            return true;
        }
    }

    /// <summary>The first member who has not confirmed once the confirmation time is over on a waiting ticket, else null.</summary>
    public long? Unconfirmed(DateTimeOffset now, TimeSpan timeout)
    {
        lock (_lock)
        {
            if (_allocation is not null || _cancelledBy is not null || _startFailed || now - started < timeout)
            {
                return null;
            }

            foreach (MatchMember member in members.Where(member => !_confirmed.Contains(member.UserId)))
            {
                return member.UserId;
            }

            return null;
        }
    }

    /// <summary>True when every member confirmed.</summary>
    public bool AllConfirmed
    {
        get
        {
            lock (_lock)
            {
                return members.All(member => _confirmed.Contains(member.UserId));
            }
        }
    }

    /// <summary>
    /// Whether a member the ticket already has a loadout of has since chosen a free loadout instead of their own, or the
    /// other way round.
    /// </summary>
    public bool LoadoutChoiceChanged()
    {
        lock (_lock)
        {
            return members.Any(member => _generated.TryGetValue(member.UserId, out PlayerLoadoutState? free)
                && (free is not null) != (member.Settings?.IsFreeLoadoutSelected() == true));
        }
    }

    /// <summary>
    /// Reserves every member's loadout and a raid for all of them, or joins the attempt in progress. A null
    /// allocation without error means the raid is not ready yet or failed to start too many times (<see cref="Failed"/>);
    /// the members' reservations are then released.
    /// </summary>
    public Task<(ServiceReply? Error, Allocation? Allocation)> ReserveAsync(RaidFleet raids)
    {
        lock (_lock)
        {
            if (_allocation is not null || _cancelledBy is not null || _startFailed)
            {
                return Task.FromResult<(ServiceReply?, Allocation?)>((null, _allocation));
            }

            if (_reserving is not { IsCompleted: false })
            {
                _reserving = Task.Run(() => ReserveOnceAsync(raids));
            }

            return _reserving;
        }
    }

    /// <summary>Marks the ticket cancelled by <paramref name="by"/> after any reservation attempt in progress.</summary>
    /// <returns>False when the ticket has a raid or already ended.</returns>
    public async Task<bool> CancelAsync(long by)
    {
        Task? reserving;
        lock (_lock)
        {
            reserving = _reserving;
        }

        if (reserving is not null)
        {
            try
            {
                await reserving.ConfigureAwait(false);
            }
            catch (Exception error) when (error is PersistenceException or InvalidDataException)
            {
                // The failed attempt reserved nothing that stays; the ticket can still be cancelled.
            }
        }

        lock (_lock)
        {
            if (_allocation is not null || _cancelledBy is not null || _startFailed)
            {
                return false;
            }

            _cancelledBy = by;
            return true;
        }
    }

    private async Task<(ServiceReply? Error, Allocation? Allocation)> ReserveOnceAsync(RaidFleet raids)
    {
        List<MatchMember> reserved = [];
        Allocation? allocation;
        try
        {
            List<PlayerLoadout> loadouts = [];
            List<CompactPlayerProfile> profiles = [];
            List<PlayerAppearance> appearances = [];
            foreach (MatchMember member in members)
            {
                if (!_generated.TryGetValue(member.UserId, out PlayerLoadoutState? generated))
                {
                    if (member.Settings?.IsFreeLoadoutSelected() == true)
                    {
                        if (member.FreeLoadout is null)
                        {
                            Release(reserved);
                            return (ServiceReply.Error(500, "free_loadout_not_configured"), null);
                        }

                        generated = member.FreeLoadout.BuildLoadoutState(time.GetUtcNow(), member.FreeLoadoutRng);
                    }
                    else
                    {
                        generated = null;
                    }

                    lock (_lock)
                    {
                        _generated.Add(member.UserId, generated);
                    }
                }

                loadouts.Add(member.Inventory.Reserve(ticketId, generated, time.GetUtcNow()));
                reserved.Add(member);
                EmbarkProfile profile = member.Profiles.Create();
                profiles.Add(new CompactPlayerProfile(new TenancyUserId((ulong)profile.TenancyUserId), profile.DisplayName.Name, profile.DisplayName.Discriminator,
                    profile.ThirdPartyUserId, profile.ThirdPartyLastSeenAccountName));
                appearances.Add(member.Inventory.Appearance());
            }

            allocation = await raids.ReserveAsync(new AllocationRequest(ticketId, scenarioName, [.. members.Select(member => member.UserId)], loadouts, profiles,
                appearances, mapCondition), CancellationToken.None).ConfigureAwait(false);
        }
        catch (PersistenceException error)
        {
            log.Write("database_error", error.Message);
            Release(reserved);
            return (ServiceReply.Error(503, "database_unavailable"), null);
        }
        catch (InvalidOperationException)
        {
            Release(reserved);
            return (ServiceReply.Error(409, "inventory_reserved"), null);
        }
        catch (AllocationConflictException)
        {
            return (ServiceReply.Error(409, "session_allocation_conflict"), null);
        }
        catch (RaidStartFailedException error)
        {
            Release(reserved);
            lock (_lock)
            {
                _startFailed = true;
            }

            log.Write(MatchmakingService.RaidStartFailedEvent(error, partyId));
            return (null, null);
        }
        catch (AllocationUnavailableException)
        {
            return (ServiceReply.Error(503, "session_allocation_unavailable"), null);
        }

        if (allocation is null)
        {
            Release(reserved);
            return (null, null);
        }

        lock (_lock)
        {
            _allocation = allocation;
        }

        SocialMatchmakingCompleteNotification complete = new(allocation.MatchId);
        foreach (MatchMember member in members.Skip(1))
        {
            member.Notifications.Publish(complete);
        }

        log.Write(new JsonObject { ["local_matchmaking"] = "party_session_allocated", ["session_state"] = allocation.State, ["members"] = members.Count });
        return (null, allocation);
    }

    private void Release(List<MatchMember> reserved)
    {
        foreach (MatchMember member in reserved)
        {
            member.Inventory.Release(ticketId);
        }
    }
}
