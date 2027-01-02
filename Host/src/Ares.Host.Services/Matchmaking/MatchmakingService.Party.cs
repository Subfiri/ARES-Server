using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Matchmaking;

namespace Ares.Host.Services.Matchmaking;

/// <summary>This player's side of a party ticket shared with the other members.</summary>
public sealed partial class MatchmakingService
{
    /// <summary>
    /// <c>POST /v1/shared/match/confirmPartyMatch</c>: a member joins the ticket the leader started and gets it back, as
    /// <c>match/start</c> returns it to the leader. Polls of that ticket then reach the shared ticket.
    /// </summary>
    public async Task<ServiceReply> ConfirmAsync(TicketRequest request, CancellationToken cancellationToken)
    {
        using BackendGate.Releaser held = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
        if (matches.Find(request.TicketId) is not { } match || match.Members.All(member => member.UserId != userId))
        {
            return ServiceReply.Error(404, "unknown_local_ticket");
        }

        if (!match.Confirm(userId))
        {
            return ServiceReply.Error(409, "local_matchmaking_cancelled");
        }

        await LeaveOnboardingLockedAsync(cancellationToken).ConfigureAwait(false);
        _match = match;
        _ticket = match.View();
        _failedTicket = null;
        _cancelledTicketId = null;
        _assignment = null;
        _assignmentExpired = false;
        _revision++;
        log.Write(new JsonObject { ["local_matchmaking"] = "party_confirmed", ["party"] = match.PartyId });
        return ServiceReply.Ok(_ticket);
    }

    // The leader starts the shared ticket once every other member is ready.
    private ServiceReply StartPartyLocked(PartyRoster roster, MatchmakingScenario scenario, string? mapCondition, string region, bool noFreeLoadout)
    {
        if (roster.Leader != userId)
        {
            return ServiceReply.Error(409, "local_party_leader_required");
        }

        if (roster.Members.Count > Math.Min(matches.MaxPartySize, scenario.Parameters.MaxSquadSize))
        {
            return ServiceReply.Error(409, "local_party_too_large");
        }

        if (roster.Members.Any(member => member.UserId != userId && !member.Ready))
        {
            return ServiceReply.Error(409, "local_party_not_ready");
        }

        if (noFreeLoadout && roster.Members.Any(member => member.Settings?.IsFreeLoadoutSelected() == true))
        {
            return ServiceReply.Error(409, "free_loadout_not_allowed");
        }

        if (matches.Start(inventory.ReservedTicketId ?? Guid.NewGuid().ToString("D"), scenario.Name, mapCondition, region, roster, time.GetUtcNow()) is not { } match)
        {
            return ServiceReply.Error(409, "local_party_member_unavailable");
        }

        _match = match;
        _ticket = match.View();
        _failedTicket = null;
        _cancelledTicketId = null;
        _assignment = null;
        _revision++;
        return ServiceReply.Ok(_ticket);
    }

    // Refreshes this player's view from the shared ticket: its state, its raid, or its end.
    private void SyncMatchLocked()
    {
        if (_match is not { } match)
        {
            return;
        }

        MatchTicket view = match.View();
        if (match.Failed)
        {
            _failedTicket = view;
            _cancelledTicketId = view.TicketId;
            _ticket = null;
            _assignment = null;
            _match = null;
            _revision++;
            return;
        }

        if (_assignment is null && !_assignmentExpired && match.Allocation is { } allocation)
        {
            _assignment = allocation;
            _revision++;
        }

        if (_assignment is null || _assignment.TicketId == view.TicketId)
        {
            _ticket = view;
        }
    }

    // Reserves the raid once every member confirmed; cancels the ticket when a member did not confirm in time.
    private async Task<ServiceReply> PartyStatusLockedAsync(PartyMatch match, RaidFleet fleet)
    {
        if (!match.AllConfirmed)
        {
            if (match.Unconfirmed(time.GetUtcNow(), matches.ConfirmTimeout) is not { } late)
            {
                return ServiceReply.Ok(match.View());
            }

            await matches.CancelAsync(match, late).ConfigureAwait(false);
            SyncMatchLocked();
            return ServiceReply.Ok(_failedTicket ?? match.View());
        }

        (ServiceReply? error, Allocation? allocation) = await match.ReserveAsync(fleet).ConfigureAwait(false);
        if (error is not null)
        {
            return error;
        }

        if (allocation is not null || match.Failed)
        {
            matches.Finished(match);
        }

        SyncMatchLocked();
        return ServiceReply.Ok(_ticket ?? _failedTicket ?? match.View());
    }

    // Cancels the shared ticket for every member; a ticket that got its raid meanwhile stays assigned.
    private async Task<ServiceReply> CancelPartyLockedAsync(PartyMatch match)
    {
        if (!await matches.CancelAsync(match, userId).ConfigureAwait(false))
        {
            SyncMatchLocked();
            if (_assignment is not null)
            {
                return ServiceReply.Ok(new CancelMatchResponse(match.TicketId, HasAssignment: true));
            }
        }

        _ticket = null;
        _match = null;
        _failedTicket = null;
        _assignment = null;
        _assignmentExpired = false;
        _cancelledTicketId = match.TicketId;
        _revision++;
        party.SetReadyLocked(false);
        log.Write("local_matchmaking", "cancelled");
        return ServiceReply.Ok(new CancelMatchResponse(match.TicketId, HasAssignment: false));
    }
}
