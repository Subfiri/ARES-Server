using System.Text.Json;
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
using Ares.Structs.Backend.Progression;
using Ares.Structs.Net.Replication;
using GameServerStates = Ares.Structs.Backend.Matchmaking.GameServerStates;
using ServerInitializationStates = Ares.Structs.Backend.Matchmaking.ServerInitializationStates;

namespace Ares.Host.Services.Matchmaking;

/// <summary>
/// Normal queue lifecycle: start a ticket, start a Raid server and reserve its raid while the
/// client polls, relay the game server, and cancel. Without configured Raid servers, tickets
/// stay <c>MATCHING</c>. A party with several members shares one ticket (<see cref="PartyMatches"/>): this
/// player's view of it is refreshed from the shared ticket on each request.
/// </summary>
public sealed partial class MatchmakingService(BackendGate gate, PartyService party, ProfileFactory profiles, RaidScenarios scenarios, RaidFleet? raids,
    JsonEventLog log, InventoryStore inventory, long userId, TimeProvider time, PartyMatches matches,
    AccountStore? settings = null, FreeLoadoutConfig? freeLoadout = null, Func<int, int>? freeLoadoutRng = null)
{
    /// <summary>Seconds between client polls.</summary>
    internal const double PollingInterval = 2.0;

    private readonly Lock _looks = new();
    private MatchTicket? _ticket;

    // The map condition in force when the player started the ticket; the raid has it even if the next one begins meanwhile.
    private string? _mapCondition;
    private bool _freeLoadout;

    // The ticket's free loadout, the same for every try: a Raid server that answered too late already holds the ticket with it.
    private PlayerLoadoutState? _generatedLoadout;
    private string? _cancelledTicketId;
    private long _revision;
    private Allocation? _assignment;
    private bool _assignmentExpired;
    private string? _rejectedTicketId;
    private PartyMatch? _match;
    private MatchTicket? _failedTicket;

    // Looks waiting to reach the reserved raid: the latest one, and the push sending them one at a time.
    private ReservedLook? _nextLook;
    private bool _pushingLooks;
    private Task _lookPushes = Task.CompletedTask;

    /// <summary>Reconciles a persisted inventory lock independently of menu or matchmaking traffic.</summary>
    public async Task ReconcileInventoryAsync(CancellationToken cancellationToken)
    {
        using BackendGate.Releaser held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        await RefreshAssignmentLockedAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>GET /v1/pioneer/inventory</c>: the saved inventory, first reconciled with a raid result Raid
    /// still holds while a loadout is reserved.
    /// </summary>
    public async Task<InventoryResponse> InventoryAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await TryReconcileInventoryAsync(cancellationToken).ConfigureAwait(false);
        return new InventoryResponse(inventory.Items(now));
    }

    /// <summary>
    /// <c>GET /v1/pioneer/timed-offers/transactions</c> (<see cref="InventoryStore.TimedOfferTransactions"/>), first reconciled
    /// like the inventory: a raid's result gives Scrappy a find.
    /// </summary>
    public async Task<TimedOfferTransactionsResponse> TimedOfferTransactionsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await TryReconcileInventoryAsync(cancellationToken).ConfigureAwait(false);
        return inventory.TimedOfferTransactions(now);
    }

    /// <summary>
    /// <c>GET /v1/pioneer/quests</c> (<see cref="InventoryStore.QuestsResponse"/>), first reconciled like the inventory: a raid's result moves quests on. The
    /// feats of a new day are in it.
    /// </summary>
    public async Task<QuestsResponse> QuestsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        _ = await RefreshFeatsAsync(now, cancellationToken).ConfigureAwait(false);
        return inventory.QuestsResponse(now);
    }

    /// <summary><c>POST /v1/pioneer/quests/reconcile</c>, which the menu also sends once its feats are over: the feats of a new day (<see cref="InventoryStore.RefreshFeats"/>).</summary>
    public async Task<ReconcileResponse> RefreshFeatsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await TryReconcileInventoryAsync(cancellationToken).ConfigureAwait(false);
        return new ReconcileResponse(inventory.RefreshFeats(now));
    }

    /// <summary>Swaps a feat (<see cref="InventoryStore.RerollFeat"/>) before the next allocation freezes the feats.</summary>
    public Task<ServiceReply> RerollFeatAsync(string? instanceId, DateTimeOffset now, CancellationToken cancellationToken) =>
        ChangeInventoryAsync(() => inventory.RerollFeat(instanceId, now), cancellationToken);

    /// <summary>What the player owns and did, first reconciled like the inventory: a raid's result adds to their Codex and statistics.</summary>
    public async Task<InventoryStore> SettledInventoryAsync(CancellationToken cancellationToken)
    {
        await TryReconcileInventoryAsync(cancellationToken).ConfigureAwait(false);
        return inventory;
    }

    /// <summary>
    /// Saves the result of an onboarding raid that just ended. The client reads on its way back to the menu whether the player extracted,
    /// often before it asks for the inventory, and starts the raid again when it does not find that.
    /// </summary>
    public async Task SettleOnboardingRaidAsync(CancellationToken cancellationToken)
    {
        if (settings?.HasOnboardingRaid == true)
        {
            await TryReconcileInventoryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // If Raid is unreachable or its reply is unusable, the saved inventory is served and the background reconcile retries.
    private async Task TryReconcileInventoryAsync(CancellationToken cancellationToken)
    {
        if (inventory.ReservedTicketId is null)
        {
            return;
        }

        try
        {
            await ReconcileInventoryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is AllocationUnavailableException or InvalidDataException)
        {
        }
    }

    /// <summary>The live raid assignment, shared by every member of a party ticket; null when there is none.</summary>
    public Allocation? CurrentRaid => _assignmentExpired ? null : _assignment;

    /// <summary><c>POST /v1/shared/match/start</c>.</summary>
    public async Task<ServiceReply> StartAsync(MatchStartRequest request, CancellationToken cancellationToken)
    {
        // Only an account in its first start has an onboarding raid, and only until it finished it.
        if (scenarios.Find(request.MatchmakingScenario) is not { } scenario || (scenario.Name == ScenarioNames.Onboarding && settings?.HasOnboardingRaid != true))
        {
            return ServiceReply.Error(400, "unknown_local_scenario");
        }

        if (!TryGetSquadSize(request.PreferredSquadSize, out long squadSize) || squadSize < 1 || squadSize > scenario.Menu.Parameters.MaxSquadSize)
        {
            return ServiceReply.Error(400, "invalid_local_squad_size");
        }

        using BackendGate.Releaser held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        if (party.Roster is not { } roster)
        {
            return ServiceReply.Error(409, "no_local_party");
        }

        SyncMatchLocked();

        // A Raid restart loses the reservation: start a fresh ticket instead of
        // handing the client a dead match again.
        try
        {
            await RefreshAssignmentLockedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (AllocationUnavailableException)
        {
            if (_ticket is null && inventory.ReservedTicketId is not null)
            {
                return ServiceReply.Error(503, "session_allocation_unavailable");
            }
        }

        if (_assignmentExpired)
        {
            _ticket = null;
            _assignment = null;
            _assignmentExpired = false;
        }

        await LeaveOnboardingLockedAsync(cancellationToken).ConfigureAwait(false);

        // The client only names the scenario; its map condition is the one in force now.
        Ares.Structs.Game.World.RoundConfiguration? condition = scenario.Conditions?.At(time.GetUtcNow());
        string? mapCondition = condition?.Key;
        if (_ticket is { } left && left.ScenarioName == scenario.Name && _assignment is null)
        {
            await DropOutdatedLockedAsync(left, mapCondition, cancellationToken).ConfigureAwait(false);
        }

        if (_ticket is not null)
        {
            return _ticket.ScenarioName != scenario.Name
                ? ServiceReply.Error(409, "local_matchmaking_already_started")
                : ServiceReply.Ok(_ticket);
        }

        if (scenario.IsOptional && mapCondition is null)
        {
            return ServiceReply.Error(409, "map_condition_not_active");
        }

        string region = !string.IsNullOrEmpty(request.PreferredRegion) ? request.PreferredRegion
            : !string.IsNullOrEmpty(request.Region) ? request.Region : "europe";
        bool freeLoadoutForbidden = condition is { AllowsFreeLoadout: false };
        if (roster.Members.Count > 1)
        {
            return StartPartyLocked(roster, scenario.Menu, mapCondition, region, freeLoadoutForbidden);
        }

        long user = party.LeaderLocked;
        bool onboarding = scenario.Name == ScenarioNames.Onboarding;
        bool freeLoadout = !onboarding && settings?.IsFreeLoadoutSelected() == true;
        if (freeLoadoutForbidden && freeLoadout)
        {
            return ServiceReply.Error(409, "free_loadout_not_allowed");
        }

        _mapCondition = mapCondition;
        _freeLoadout = freeLoadout;
        _generatedLoadout = null;
        // A raid that still holds the player's loadout takes the ticket back, but never as an onboarding raid.
        string ticketId = (onboarding ? null : inventory.ReservedTicketId) ?? Guid.NewGuid().ToString("D");
        _ticket = new MatchTicket(ticketId, PollingInterval, region, MatchStates.Matching, 0, [user], [user], scenario.Name);
        _cancelledTicketId = null;
        _failedTicket = null;
        _match = null;
        _assignment = null;
        _revision++;
        log.Write("local_matchmaking", "started");
        return ServiceReply.Ok(_ticket);
    }

    // Ends the onboarding raid of a player who starts or joins a ticket: they left it, and it starts over instead of taking them back.
    private async Task LeaveOnboardingLockedAsync(CancellationToken cancellationToken)
    {
        if (inventory.ReservedOnboardingTicketId is not { } left)
        {
            return;
        }

        if (raids is not null)
        {
            await raids.LeaveAsync(left, cancellationToken).ConfigureAwait(false);
        }

        inventory.Release(left);
        _ticket = null;
        _assignment = null;
        log.Write("local_matchmaking", "onboarding_left");
    }

    // Ends a ticket without a raid that its client left without cancelling and that no longer fits what the player starts now: it is
    // from another turn of the map's conditions, or a player has chosen a free loadout, or their own, since. A party's ticket is its
    // leader's to start again; the others then confirm the new one.
    private async Task DropOutdatedLockedAsync(MatchTicket ticket, string? mapCondition, CancellationToken cancellationToken)
    {
        if (_match is { } match)
        {
            if ((match.MapCondition == mapCondition && !match.LoadoutChoiceChanged()) || match.Members[0].UserId != userId)
            {
                return;
            }

            await matches.CancelAsync(match, userId).ConfigureAwait(false);
            SyncMatchLocked();
            return;
        }

        if (_mapCondition == mapCondition && _freeLoadout == (settings?.IsFreeLoadoutSelected() == true))
        {
            return;
        }

        // A raid that still runs with the ticket settles the loadout itself.
        if (raids is null || await raids.CancelAsync(ticket.TicketId, cancellationToken).ConfigureAwait(false))
        {
            inventory.Release(ticket.TicketId);
        }

        _ticket = null;
    }

    /// <summary>
    /// Commits menu edits before the next allocation freezes the selected loadout. A new look saved while a raid is
    /// reserved reaches that raid before the reply (<see cref="PushLook"/>).
    /// </summary>
    public Task<ServiceReply> CommitInventoryAsync(InventoryOperationsRequest request, DateTimeOffset now, CancellationToken cancellationToken) =>
        ChangeInventoryAsync(() => inventory.Commit(request, now), cancellationToken);

    /// <summary>Collects what Scrappy gathered, like a menu edit.</summary>
    public Task<ServiceReply> CollectScrappyAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        ChangeInventoryAsync(() => inventory.CollectScrappy(now), cancellationToken);

    /// <summary>Spends a skill point (<see cref="InventoryStore.UpgradeSkill"/>) before the next allocation freezes the skills.</summary>
    public Task<ServiceReply> UpgradeSkillAsync(UpgradeSkillRequest request, CancellationToken cancellationToken) =>
        ChangeInventoryAsync(() => inventory.UpgradeSkill(request.NodeId), cancellationToken);

    /// <summary>Takes back the player's skill points (<see cref="InventoryStore.RefundSkills"/>) before the next allocation freezes the skills.</summary>
    public Task<ServiceReply> RefundSkillsAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        ChangeInventoryAsync(() => inventory.RefundSkills(now), cancellationToken);

    /// <summary>Accepts a quest (<see cref="InventoryStore.AcceptQuest(string?, DateTimeOffset)"/>) before the next allocation freezes the quests.</summary>
    public Task<ServiceReply> AcceptQuestAsync(string? instanceId, DateTimeOffset now, CancellationToken cancellationToken) =>
        ChangeInventoryAsync(() => inventory.AcceptQuest(instanceId, now), cancellationToken);

    /// <summary>Completes a quest (<see cref="InventoryStore.CompleteQuest(string?, DateTimeOffset)"/>) before the next allocation freezes the quests.</summary>
    public Task<ServiceReply> CompleteQuestAsync(string? instanceId, DateTimeOffset now, CancellationToken cancellationToken) =>
        ChangeInventoryAsync(() => inventory.CompleteQuest(instanceId, now), cancellationToken);

    /// <summary>Changes a project (<see cref="InventoryStore.StartProject"/> and the like) before the next allocation freezes its quests.</summary>
    public Task<ServiceReply> ChangeProjectAsync(Func<InventoryStore, ServiceReply> change, CancellationToken cancellationToken) =>
        ChangeInventoryAsync(() => change(inventory), cancellationToken);

    /// <summary>Buys products of the store (<see cref="InventoryStore.BuyProducts"/>).</summary>
    public Task<ServiceReply> BuyProductsAsync(PurchaseProductsRequest request, DateTimeOffset now, CancellationToken cancellationToken) =>
        ChangeInventoryAsync(() => inventory.BuyProducts(request, now), cancellationToken);

    // Makes one inventory change under the gate, once a raid result still held is settled and a lost raid's reservation released.
    private async Task<ServiceReply> ChangeInventoryAsync(Func<ServiceReply> change, CancellationToken cancellationToken)
    {
        using BackendGate.Releaser held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Ready saves inventory before starting matchmaking. Reconcile the previous
            // assignment here too, so a confirmed lost raid cannot reject that save.
            await RefreshAssignmentLockedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (AllocationUnavailableException)
        {
            return ServiceReply.Error(503, "session_allocation_unavailable");
        }

        ServiceReply reply = change();
        Task pushes;
        lock (_looks)
        {
            pushes = _lookPushes;
        }

        await pushes.ConfigureAwait(false);
        return reply;
    }

    /// <summary>
    /// Sends a look saved while the inventory is reserved (<see cref="InventoryStore.ReservedLookChanged"/>) to the raid
    /// that holds the ticket, in the background: one push at a time, the latest look last. Nothing is sent while no
    /// raid holds the ticket; the allocation then carries the look. A failed push is logged and leaves the raid with
    /// the look it had.
    /// </summary>
    /// <param name="look">The reserved ticket and its new look.</param>
    public void PushLook(ReservedLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        if (raids is null)
        {
            return;
        }

        lock (_looks)
        {
            _nextLook = look;
            if (_pushingLooks)
            {
                return;
            }

            _pushingLooks = true;
            _lookPushes = Task.Run(() => PushLooksAsync(raids));
        }
    }

    private async Task PushLooksAsync(RaidFleet fleet)
    {
        while (true)
        {
            ReservedLook look;
            lock (_looks)
            {
                if (_nextLook is null)
                {
                    _pushingLooks = false;
                    return;
                }

                (look, _nextLook) = (_nextLook, null);
            }

            try
            {
                if (await fleet.UpdateAppearanceAsync(look.TicketId, look.Appearance, CancellationToken.None).ConfigureAwait(false))
                {
                    log.Write("raid_appearance", "updated");
                }
            }
            catch (Exception error) when (error is AllocationUnavailableException or InvalidDataException or ObjectDisposedException)
            {
                log.Write("raid_appearance", "update_failed");
            }
        }
    }

    /// <summary><c>POST /v1/shared/match/status</c>: reserves a raid while the ticket has none.</summary>
    public async Task<ServiceReply> StatusAsync(TicketRequest request, CancellationToken cancellationToken)
    {
        using BackendGate.Releaser held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        return await StatusLockedAsync(request.TicketId, allocate: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>POST /v1/shared/gameserver/status</c>: relays the reserved raid's state and endpoint.</summary>
    public async Task<ServiceReply> GameServerAsync(GameServerStatusRequest request, CancellationToken cancellationToken)
    {
        using BackendGate.Releaser held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        SyncMatchLocked();
        if (_assignment is null || raids is null || request.MatchId != _assignment.MatchId)
        {
            return ServiceReply.Error(404, "unknown_local_match");
        }

        Allocation allocation;
        try
        {
            allocation = await raids.StatusAsync(_assignment, cancellationToken).ConfigureAwait(false);
        }
        catch (AllocationExpiredException)
        {
            // The client treats EXPIRED as a failed allocation. Never keep returning a stale
            // endpoint after the Raid server lost the reservation.
            inventory.Release(_assignment.TicketId);
            _assignmentExpired = true;
            return ServiceReply.Ok(new GameServerStatusResponse(GameServerStates.Expired, _assignment.MatchId, PollingInterval, ServerInitializationStates.Failure));
        }
        catch (AllocationUnavailableException)
        {
            return ServiceReply.Error(503, "session_allocation_unavailable");
        }

        GameServerEndpoint endpoint = allocation.Gameserver;
        return ServiceReply.Ok(new GameServerStatusResponse(allocation.State, allocation.MatchId, allocation.PollingInterval, allocation.ServerInitializationState,
            new GameServer(endpoint.Name, endpoint.Host, endpoint.Port, endpoint.SecretKey, allocation.RoutingTokenFor(userId), endpoint.ProxyEnabled, endpoint.DatacenterIcaoCode)));
    }

    /// <summary><c>POST /v1/shared/squad/layout</c>.</summary>
    public async Task<ServiceReply> SquadLayoutAsync(TicketRequest request, CancellationToken cancellationToken)
    {
        using BackendGate.Releaser held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        SyncMatchLocked();
        string? ticketId = request.TicketId == "" && _assignment is not null ? _ticket?.TicketId : request.TicketId;
        ServiceReply status = await StatusLockedAsync(ticketId, allocate: false, cancellationToken).ConfigureAwait(false);
        if (status.StatusCode != 200)
        {
            return status;
        }

        if (_assignment is null)
        {
            return ServiceReply.Error(409, "local_match_not_assigned");
        }

        if (_match is null)
        {
            return ServiceReply.Ok(new SquadLayoutResponse([new Squad(_assignment.MatchId, [new SquadMember(profiles.Create())])], 1, 1, 1, 1));
        }

        int members = _match.Members.Count;
        return ServiceReply.Ok(new SquadLayoutResponse([new Squad(_assignment.MatchId, [.. _match.Members.Select(member => new SquadMember(member.Profiles.Create()))])],
            members, matches.MaxPartySize, 1, members));
    }

    /// <summary><c>POST /v1/shared/match/v2/cancel</c>.</summary>
    public async Task<ServiceReply> CancelAsync(TicketRequest request, CancellationToken cancellationToken)
    {
        using BackendGate.Releaser held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        SyncMatchLocked();
        if (_cancelledTicketId is not null && request.TicketId == _cancelledTicketId)
        {
            return ServiceReply.Ok(new CancelMatchResponse(_cancelledTicketId, HasAssignment: false));
        }

        if (_match is { Allocation: null } waiting && request.TicketId == waiting.TicketId)
        {
            return await CancelPartyLockedAsync(waiting).ConfigureAwait(false);
        }

        ServiceReply status = await StatusLockedAsync(request.TicketId, allocate: false, cancellationToken).ConfigureAwait(false);
        if (status.StatusCode != 200)
        {
            return status;
        }

        MatchTicket ticket = (MatchTicket)status.Body;
        if (ticket.MatchState == MatchStates.Completed && !_assignmentExpired)
        {
            return ServiceReply.Ok(new CancelMatchResponse(ticket.TicketId, HasAssignment: true));
        }

        // A raid that still runs with the ticket settles the loadout itself.
        if (raids is null || await raids.CancelAsync(ticket.TicketId, cancellationToken).ConfigureAwait(false))
        {
            inventory.Release(ticket.TicketId);
        }

        _ticket = null;
        _match = null;
        _assignment = null;
        _assignmentExpired = false;
        _cancelledTicketId = ticket.TicketId;
        _revision++;
        party.SetReadyLocked(false);
        log.Write("local_matchmaking", "cancelled");
        return ServiceReply.Ok(new CancelMatchResponse(ticket.TicketId, HasAssignment: false));
    }

    /// <summary><c>POST /v1/shared/player/activity</c>.</summary>
    public async Task<PlayerActivityResponse> ActivityAsync(CancellationToken cancellationToken)
    {
        using BackendGate.Releaser held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        SyncMatchLocked();
        MatchTicket? ticket = _assignmentExpired ? null : _ticket;
        bool assigned = ticket?.MatchState == MatchStates.Completed;
        string state = assigned ? PlayerActivityStates.InMatch : ticket is not null ? PlayerActivityStates.Matchmaking : PlayerActivityStates.Idle;
        return new PlayerActivityResponse(1, state, $"ares-host-activity-{_revision}", ticket?.TicketId ?? "",
            assigned ? _assignment!.MatchId : "", "", "",
            new ScenarioMetadata(ticket?.ScenarioName ?? "", AllowReconnects: assigned && ticket?.ScenarioName != ScenarioNames.Onboarding));
    }

    private async Task RefreshAssignmentLockedAsync(CancellationToken cancellationToken)
    {
        SyncMatchLocked();
        if (_assignmentExpired || raids is null || _match is { Allocation: null })
        {
            return;
        }

        string? ticket = _assignment?.TicketId ?? inventory.ReservedTicketId;
        if (ticket is null)
        {
            return;
        }

        try
        {
            Allocation allocation = _assignment is not null
                ? await raids.StatusAsync(_assignment, cancellationToken).ConfigureAwait(false)
                : await raids.StatusByTicketAsync(ticket, inventory.Reserve(ticket, now: time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
            await SettleResultsAsync(raids, allocation, cancellationToken).ConfigureAwait(false);
        }
        catch (AllocationExpiredException)
        {
            inventory.Release(ticket);
            _assignmentExpired = _assignment is not null;
            log.Write(new JsonObject { ["inventory_reservation"] = "released_lost_raid", ["player"] = userId });
        }
    }

    /// <summary>
    /// Saves this player's finished raid result and then confirms it to Raid, which drops the result once
    /// confirmed. A repeated result is confirmed again. A rejected result stays on Raid and keeps the lock.
    /// Once confirmed the assignment is over, so the player can queue for the next raid.
    /// </summary>
    private async Task SettleResultsAsync(RaidFleet fleet, Allocation allocation, CancellationToken cancellationToken)
    {
        foreach (RaidResult result in allocation.Results ?? [])
        {
            if (result.UserId != userId)
            {
                continue;
            }

            RaidSettlement settlement;
            try
            {
                settlement = inventory.Settle(result, time.GetUtcNow());
            }
            catch (InvalidDataException error)
            {
                if (_rejectedTicketId != result.TicketId)
                {
                    _rejectedTicketId = result.TicketId;
                    log.Write(new JsonObject { ["inventory_reservation"] = "rejected_raid_result", ["player"] = userId, ["outcome"] = result.Outcome, ["reason"] = error.Message });
                }

                continue;
            }

            if (allocation.ScenarioName == ScenarioNames.Onboarding && result.Outcome == RaidOutcomes.Extracted)
            {
                settings?.FinishOnboardingRaid();
            }

            // Logged before the confirmation, which can fail: the result is saved then, and a repeated one finds nothing to settle.
            if (settlement != RaidSettlement.NotReserved)
            {
                // A returned loadout stands out: a player who gets it again and again may have found an error they can cause.
                log.Write(new JsonObject
                {
                    ["inventory_reservation"] = settlement == RaidSettlement.SavedAsLost ? "returned_loadout_held_too_much_settled_as_lost"
                        : result.Outcome == RaidOutcomes.Returned ? "returned_loadout_after_server_error" : "settled_raid_result",
                    ["player"] = userId,
                    ["outcome"] = result.Outcome,
                    ["experience"] = result.Experience,
                });
            }

            await fleet.SettleAsync(allocation, [userId], cancellationToken).ConfigureAwait(false);
            if (_assignment?.TicketId == allocation.TicketId)
            {
                _assignmentExpired = true;
            }
        }
    }

    private async Task<ServiceReply> StatusLockedAsync(string? ticketId, bool allocate, CancellationToken cancellationToken)
    {
        SyncMatchLocked();
        if (_ticket is null && _failedTicket is not null && ticketId == _failedTicket.TicketId)
        {
            return ServiceReply.Ok(_failedTicket);
        }

        if (_ticket is null || ticketId != _ticket.TicketId)
        {
            return ServiceReply.Error(404, "unknown_local_ticket");
        }

        if (!allocate || raids is null || _assignment is not null)
        {
            return ServiceReply.Ok(_ticket);
        }

        if (_match is not null)
        {
            return await PartyStatusLockedAsync(_match, raids).ConfigureAwait(false);
        }

        Allocation? allocation;
        try
        {
            if (_freeLoadout)
            {
                _generatedLoadout ??= (freeLoadout ?? throw new InvalidOperationException("Free loadout configuration is required when free loadout is selected."))
                    .BuildLoadoutState(time.GetUtcNow(), freeLoadoutRng);
            }

            PlayerLoadout loadout = _ticket.ScenarioName == ScenarioNames.Onboarding
                ? inventory.ReserveOnboarding(_ticket.TicketId)
                : inventory.Reserve(_ticket.TicketId, _generatedLoadout, time.GetUtcNow());
            EmbarkProfile profile = profiles.Create();
            CompactPlayerProfile compact = new(new TenancyUserId((ulong)profile.TenancyUserId), profile.DisplayName.Name, profile.DisplayName.Discriminator,
                profile.ThirdPartyUserId, profile.ThirdPartyLastSeenAccountName);
            PlayerAppearance appearance = inventory.Appearance();
            allocation = await raids.ReserveAsync(new AllocationRequest(_ticket.TicketId, _ticket.ScenarioName, _ticket.PartyMemberIds, [loadout], [compact], [appearance],
                _mapCondition), cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException error) when (error is not PersistenceException)
        {
            return ServiceReply.Error(409, "inventory_reserved");
        }
        catch (AllocationConflictException)
        {
            return ServiceReply.Error(409, "session_allocation_conflict");
        }
        catch (RaidStartFailedException error)
        {
            // The ticket ends as FAILED, the client's failed matchmaking; the loadout stays in the inventory.
            inventory.Release(_ticket.TicketId);
            _failedTicket = _ticket with { MatchState = MatchStates.Failed };
            _ticket = null;
            _revision++;
            log.Write(RaidStartFailedEvent(error));
            return ServiceReply.Ok(_failedTicket);
        }
        catch (AllocationUnavailableException)
        {
            return ServiceReply.Error(503, "session_allocation_unavailable");
        }

        if (allocation is null)
        {
            inventory.Release(_ticket.TicketId);
            return ServiceReply.Ok(_ticket);
        }

        _assignment = allocation;
        _ticket = _ticket with
        {
            MatchState = MatchStates.Completed,
            RedirectInfo = new RedirectInfo(RedirectTargets.GameServer, allocation.MatchId),
        };
        _revision++;
        log.Write(new JsonObject { ["local_matchmaking"] = "session_allocated", ["session_state"] = allocation.State });

        return ServiceReply.Ok(_ticket);
    }

    /// <summary>The event logged when matchmaking gives up on a ticket whose raid kept failing to start.</summary>
    internal static JsonObject RaidStartFailedEvent(RaidStartFailedException error, string? party = null)
    {
        JsonObject logged = new() { ["local_matchmaking"] = "raid_start_failed", ["attempts"] = error.Attempts, ["raid_error"] = error.LastError };
        if (party is not null)
        {
            logged["party"] = party;
        }

        return logged;
    }

    private static bool TryGetSquadSize(JsonElement? value, out long size)
    {
        size = 1;
        if (value is null)
        {
            return true;
        }

        JsonElement element = value.Value;
        string raw = element.GetRawText();
        return element.ValueKind == JsonValueKind.Number && raw.IndexOfAny(['.', 'e', 'E']) < 0 && element.TryGetInt64(out size);
    }
}
