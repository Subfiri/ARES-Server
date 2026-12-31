using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Services.Social;

/// <summary>
/// Every party on this Host, by id, with each player in at most one. It has its own lock and never takes a player
/// gate: callers may hold their own gate while calling in (gate, then directory lock). Notifications are decided under
/// the lock and published to the members' streams after it is released. Parties live in memory only; a player without
/// one gets a party of their own on their next party request.
/// </summary>
public sealed class PartyDirectory
{
    private readonly int _maxPartySize;
    private readonly JsonEventLog _log;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, PartyRecord> _parties = new(StringComparer.Ordinal);
    private readonly Dictionary<long, PartyRecord> _partyOf = [];

    /// <summary>Creates a party directory enforcing a positive <paramref name="maxPartySize"/>.</summary>
    public PartyDirectory(int maxPartySize, JsonEventLog log)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPartySize);
        ArgumentNullException.ThrowIfNull(log);
        _maxPartySize = maxPartySize;
        _log = log;
    }

    /// <summary>Raised, outside the lock, each time a player joins or leaves a party shared with others.</summary>
    public event Action<PartyChange>? Changed;

    /// <summary>The party of <paramref name="userId"/>, or null when they have none.</summary>
    public PartyRoster? RosterOf(long userId)
    {
        lock (_lock)
        {
            return _partyOf.GetValueOrDefault(userId)?.Roster();
        }
    }

    /// <summary>
    /// <c>POST /v1/shared/social/party/v2/create</c>. The game asks for this when it signs in, and signing out
    /// leaves the party: a player still in a party with others leaves it for a new one of their own. A player alone in a party
    /// gets it reset with the requested settings.
    /// </summary>
    public ServiceReply Create(PartyIdentity self, CreatePartyRequest request)
    {
        ArgumentNullException.ThrowIfNull(self);
        ArgumentNullException.ThrowIfNull(request);
        PartyOutbox outbox = new();
        ServiceReply reply;
        lock (_lock)
        {
            LeaveSharedLocked(self.UserId, outbox);
            PartyRecord party = _partyOf.GetValueOrDefault(self.UserId) ?? NewPartyLocked(self);
            PartyMemberState member = party.Member(self.UserId)!;
            member.Refresh(self);
            member.CrossplayEnabled = request.CrossplayEnabled ?? true;
            member.PlatformSessionId = request.PlatformSessionId ?? "";
            member.Language = request.Language ?? "en";
            member.Ready = false;
            member.ReadinessReported = false;
            party.Attributes.Clear();
            party.Privacy = PartyPrivacies.InviteOnly;
            party.InvitePermission = request.InvitePermission ?? InvitePermissions.AnyMember;
            outbox.Add(self.Notifications, party.Arrange(self.UserId));
            reply = ServiceReply.Ok(new CreatePartyResponse(party.Snapshot(self.UserId), _maxPartySize));
        }

        outbox.Publish(Changed);
        return reply;
    }

    /// <summary><c>GET /v1/shared/social/party/get</c>: the player's party, a new one of their own when they have none.</summary>
    public PartyStateResponse Get(PartyIdentity self)
    {
        ArgumentNullException.ThrowIfNull(self);
        PartyOutbox outbox = new();
        PartyStateResponse state;
        lock (_lock)
        {
            state = EnsureLocked(self, outbox).State(self.UserId, _maxPartySize);
        }

        outbox.Publish(Changed);
        return state;
    }

    /// <summary><c>PATCH /v1/shared/social/party/v2/update-party-attributes</c>. Only the leader's changes apply.</summary>
    public ServiceReply UpdateAttributes(PartyIdentity self, UpdatePartyAttributesRequest request)
    {
        ArgumentNullException.ThrowIfNull(self);
        ArgumentNullException.ThrowIfNull(request);
        PartyOutbox outbox = new();
        lock (_lock)
        {
            if (_partyOf.GetValueOrDefault(self.UserId) is not { } party || request.PartyId != party.Id)
            {
                return ServiceReply.Error(409, "unknown_local_party");
            }

            if (party.Leader != self.UserId)
            {
                _log.Write(new JsonObject { ["local_party"] = party.Id, ["ignored_member_attributes"] = self.UserId });
                return ServiceReply.Ok(EmptyResponse.Instance);
            }

            IReadOnlyDictionary<string, JsonElement> modified = request.Attributes ?? new Dictionary<string, JsonElement>();
            foreach ((string key, JsonElement value) in modified)
            {
                party.Attributes[key] = value.Clone();
            }

            party.NotifyAll(outbox, new PartyAttributesChangedNotification(self.UserId, party.Id,
                new Dictionary<string, JsonElement>(modified), new Dictionary<string, JsonElement>(party.Attributes)));
        }

        outbox.Publish(Changed);
        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary>
    /// <c>POST /v1/shared/social/party/v2/update-party-member-data</c>. The member is told about their own platform session
    /// id and crossplay changes; the other members get the change without platform session values.
    /// </summary>
    public ServiceReply UpdateMember(PartyIdentity self, UpdatePartyMemberDataRequest request)
    {
        ArgumentNullException.ThrowIfNull(self);
        ArgumentNullException.ThrowIfNull(request);
        PartyOutbox outbox = new();
        lock (_lock)
        {
            if (_partyOf.GetValueOrDefault(self.UserId) is not { } party || request.PartyId != party.Id)
            {
                return ServiceReply.Error(409, "unknown_local_party");
            }

            PartyMemberState member = party.Member(self.UserId)!;
            member.Refresh(self);
            member.CrossplayEnabled = request.CrossplayEnabled ?? member.CrossplayEnabled;
            member.PlatformSessionId = request.PlatformSessionId ?? member.PlatformSessionId;
            member.Language = request.Language ?? member.Language;
            member.Ready = request.ReadyForMatchmaking ?? member.Ready;
            if (request.PlatformSessionId is not null)
            {
                outbox.Add(self.Notifications, new PartyPlayerPlatformSessionIdNotification(party.Id, self.UserId, member.PlatformSessionId));
            }

            if (request.CrossplayEnabled is not null)
            {
                outbox.Add(self.Notifications, new PartyPlayerCrossplayEnabledNotification(party.Id, self.UserId, member.CrossplayEnabled));
            }

            SocialUpdatePartyMemberDataNotification shared = new(party.Id, self.UserId, PlatformData: "", PlatformProvider: "", PlatformSessionId: "",
                member.CrossplayEnabled, request.UnknownCrossplay, member.Language);
            foreach (PartyMemberState other in party.Members.Where(other => other.UserId != self.UserId))
            {
                outbox.Add(other.Notifications, shared);
            }
        }

        outbox.Publish(Changed);
        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary>Sets the player's matchmaking readiness and tells every member, in both notification forms the client reads.</summary>
    public ServiceReply SetReady(PartyIdentity self, bool ready)
    {
        ArgumentNullException.ThrowIfNull(self);
        PartyOutbox outbox = new();
        lock (_lock)
        {
            if (_partyOf.GetValueOrDefault(self.UserId) is not { } party)
            {
                return ServiceReply.Error(409, "no_local_party");
            }

            PartyMemberState member = party.Member(self.UserId)!;
            member.Ready = ready;
            member.ReadinessReported = true;
            party.NotifyAll(outbox, new PartyPlayerReadyForMatchmakingNotification(self.UserId, party.Id, ready));
            party.NotifyAll(outbox, new SocialReadyForMatchmakingNotification(self.UserId, party.Id, ready));
        }

        outbox.Publish(Changed);
        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary><c>POST /v1/pioneer/inventory/party</c>: tells the player's party members that their loadout changed.</summary>
    public ServiceReply PublishInventoryChanged(PartyIdentity self)
    {
        ArgumentNullException.ThrowIfNull(self);
        PartyOutbox outbox = new();
        lock (_lock)
        {
            if (_partyOf.GetValueOrDefault(self.UserId) is { } party)
            {
                PartyInventoryChangedNotification changed = new(self.UserId);
                foreach (PartyMemberState other in party.Members.Where(other => other.UserId != self.UserId))
                {
                    outbox.Add(other.Notifications, changed);
                }
            }
        }

        outbox.Publish(Changed);
        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary>
    /// <c>POST /v1/shared/social/party/update-party-data</c>: the leader sets who may join and invite. Platform sessions
    /// are not kept or shared.
    /// </summary>
    public ServiceReply UpdatePartyData(PartyIdentity self, UpdatePartyDataRequest request)
    {
        ArgumentNullException.ThrowIfNull(self);
        ArgumentNullException.ThrowIfNull(request);
        PartyOutbox outbox = new();
        lock (_lock)
        {
            if (_partyOf.GetValueOrDefault(self.UserId) is not { } party || (request.PartyId is not null && request.PartyId != party.Id))
            {
                return ServiceReply.Error(409, "unknown_local_party");
            }

            if (party.Leader != self.UserId)
            {
                return ServiceReply.Ok(EmptyResponse.Instance);
            }

            if (request.PrivacySettings?.PartyPrivacy is PartyPrivacies.Open or PartyPrivacies.InviteOnly)
            {
                party.Privacy = request.PrivacySettings.PartyPrivacy;
            }

            if (!string.IsNullOrWhiteSpace(request.PrivacySettings?.InvitePermission))
            {
                party.InvitePermission = request.PrivacySettings.InvitePermission.Trim();
            }

            party.NotifyAll(outbox, new SocialUpdatePartyDataNotification(party.Id, new PartyPrivacySettings(party.Privacy, party.InvitePermission)));
        }

        outbox.Publish(Changed);
        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary>
    /// <c>POST /v1/shared/social/party/invite</c>: invites <paramref name="invitee"/> to the player's party.
    /// <paramref name="inviteeNotifications"/> is the invited player's stream while they are connected.
    /// </summary>
    public ServiceReply Invite(PartyIdentity self, long invitee, NotificationStream? inviteeNotifications)
    {
        ArgumentNullException.ThrowIfNull(self);
        if (invitee <= 0 || invitee == self.UserId)
        {
            return ServiceReply.Error(400, "invalid_local_player_id");
        }

        PartyOutbox outbox = new();
        lock (_lock)
        {
            PartyRecord party = EnsureLocked(self, outbox);
            if (party.Member(invitee) is not null)
            {
                return ServiceReply.Ok(EmptyResponse.Instance);
            }

            if (party.Members.Count >= _maxPartySize)
            {
                return ServiceReply.Error(409, "local_party_full");
            }

            if (!party.Invites.TryAdd(invitee, self.UserId))
            {
                return ServiceReply.Ok(EmptyResponse.Instance);
            }

            PartyMemberState inviter = party.Member(self.UserId)!;
            if (inviteeNotifications is not null)
            {
                outbox.Add(inviteeNotifications, new SocialPartyInvitationNotification(party.Id, inviter.Profile.AccountId, self.UserId, InviterProvider: "",
                    InviterPlatformData: "", inviter.ShortProfile));
            }

            party.NotifyAll(outbox, new PartyPlayerInviteNotification(party.Id, self.UserId, SenderProvider: "", SenderPlatformData: "", inviter.ShortProfile));
            _log.Write(new JsonObject { ["local_party"] = party.Id, ["invited"] = invitee, ["by"] = self.UserId });
        }

        outbox.Publish(Changed);
        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary>
    /// <c>POST /v1/shared/social/party/v2/join</c>: joins a party the player was invited to, or an open one, leaving their
    /// previous party.
    /// </summary>
    public ServiceReply Join(PartyIdentity self, JoinPartyRequest request)
    {
        ArgumentNullException.ThrowIfNull(self);
        ArgumentNullException.ThrowIfNull(request);
        PartyOutbox outbox = new();
        PartyStateResponse state;
        lock (_lock)
        {
            if (string.IsNullOrEmpty(request.PartyId) || !_parties.TryGetValue(request.PartyId, out PartyRecord? party))
            {
                return ServiceReply.Error(404, "unknown_local_party");
            }

            if (party.Member(self.UserId) is { } existing)
            {
                existing.Refresh(self);
                return ServiceReply.Ok(party.State(self.UserId, _maxPartySize));
            }

            if (!party.Invites.ContainsKey(self.UserId) && party.Privacy != PartyPrivacies.Open)
            {
                return ServiceReply.Error(403, "local_party_invite_required");
            }

            if (party.Members.Count >= _maxPartySize)
            {
                return ServiceReply.Error(409, "local_party_full");
            }

            if (_partyOf.GetValueOrDefault(self.UserId) is { } previous)
            {
                RemoveLocked(previous, self.UserId, outbox);
            }

            PartyMemberState member = new(self)
            {
                CrossplayEnabled = request.CanUserCrossPlay is not { ValueKind: JsonValueKind.False },
                PlatformSessionId = request.PlatformSessionId is { ValueKind: JsonValueKind.String } session ? session.GetString()! : "",
                Language = request.Language is { ValueKind: JsonValueKind.String } language ? language.GetString()! : "en",
            };
            AddMemberLocked(party, member, outbox);
            state = party.State(self.UserId, _maxPartySize);
            _log.Write(new JsonObject { ["local_party"] = party.Id, ["joined"] = self.UserId, ["members"] = party.Members.Count });
        }

        outbox.Publish(Changed);
        return ServiceReply.Ok(state);
    }

    /// <summary>
    /// <c>POST /v1/shared/social/party/leave</c>: the player leaves their party (the next member leads when the leader
    /// leaves) and gets a new party of their own, which the reply holds.
    /// </summary>
    public PartyStateResponse Leave(PartyIdentity self)
    {
        ArgumentNullException.ThrowIfNull(self);
        PartyOutbox outbox = new();
        PartyStateResponse state;
        lock (_lock)
        {
            LeaveSharedLocked(self.UserId, outbox);
            state = EnsureLocked(self, outbox).State(self.UserId, _maxPartySize);
        }

        outbox.Publish(Changed);
        return state;
    }

    /// <summary>
    /// <c>POST /v1/shared/social/party/kick</c>: the leader removes a member, who gets a new party of their own. Every
    /// member, the removed one included, is told.
    /// </summary>
    public ServiceReply Kick(PartyIdentity self, long kicked)
    {
        ArgumentNullException.ThrowIfNull(self);
        PartyOutbox outbox = new();
        lock (_lock)
        {
            if (_partyOf.GetValueOrDefault(self.UserId) is not { } party || party.Leader != self.UserId)
            {
                return ServiceReply.Error(403, "local_party_leader_required");
            }

            if (kicked == self.UserId || party.Member(kicked) is not { } member)
            {
                return ServiceReply.Error(404, "unknown_local_party_member");
            }

            party.NotifyAll(outbox, new PartyPlayerKickNotification(party.Id, kicked));
            party.Members.Remove(member);
            RevokeInvitesByLocked(party, kicked);
            _partyOf.Remove(kicked);
            outbox.Changed(kicked, party);
            party.NotifyAll(outbox, viewer => party.Arrange(viewer.UserId));
            _ = EnsureLocked(new PartyIdentity(member.UserId, member.Profile, member.Notifications), outbox);
            _log.Write(new JsonObject { ["local_party"] = party.Id, ["kicked"] = kicked });
        }

        outbox.Publish(Changed);
        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary>A player whose client went offline leaves a party they share with others and keeps a party of their own.</summary>
    public void Disconnect(long userId)
    {
        PartyOutbox outbox = new();
        lock (_lock)
        {
            if (_partyOf.GetValueOrDefault(userId) is not { Members.Count: > 1 } party)
            {
                return;
            }

            PartyMemberState member = party.Member(userId)!;
            RemoveLocked(party, userId, outbox);
            _ = EnsureLocked(new PartyIdentity(userId, member.Profile, member.Notifications), outbox);
            _log.Write(new JsonObject { ["local_party"] = party.Id, ["left_offline"] = userId });
        }

        outbox.Publish(Changed);
    }

    /// <summary>Removes a deleted account from its party and clears any pending invites targeting it.</summary>
    public void Forget(long userId)
    {
        PartyOutbox outbox = new();
        lock (_lock)
        {
            foreach (PartyRecord other in _parties.Values)
            {
                other.Invites.Remove(userId);
            }

            if (_partyOf.GetValueOrDefault(userId) is { } party)
            {
                RemoveLocked(party, userId, outbox);
            }
        }

        outbox.Publish(Changed);
    }

    // Adds the member and tells everyone: the others that they joined, all of them the new arrangement.
    private void AddMemberLocked(PartyRecord party, PartyMemberState member, PartyOutbox outbox)
    {
        party.NotifyAll(outbox, new PartyPlayerJoinNotification(party.Id, member.UserId, member.ShortProfile));
        party.Members.Add(member);
        party.Invites.Remove(member.UserId);
        _partyOf[member.UserId] = party;
        outbox.Changed(member.UserId, party);
        party.NotifyAll(outbox, viewer => party.Arrange(viewer.UserId));
    }

    // Takes the player out of a party they share with others; they then have none.
    private void LeaveSharedLocked(long userId, PartyOutbox outbox)
    {
        if (_partyOf.GetValueOrDefault(userId) is not { Members.Count: > 1 } party)
        {
            return;
        }

        RemoveLocked(party, userId, outbox);
        _log.Write(new JsonObject { ["local_party"] = party.Id, ["left"] = userId });
    }

    // Takes the member out; revokes invites they sent, the next member leads when the leader leaves, and an empty party is dropped.
    private void RemoveLocked(PartyRecord party, long userId, PartyOutbox outbox)
    {
        party.Members.RemoveAll(member => member.UserId == userId);
        RevokeInvitesByLocked(party, userId);
        _partyOf.Remove(userId);
        if (party.Members.Count == 0)
        {
            _parties.Remove(party.Id);
            return;
        }

        outbox.Changed(userId, party);
        party.NotifyAll(outbox, new PartyPlayerLeaveNotification(party.Id, userId, party.Leader));
        party.NotifyAll(outbox, viewer => party.Arrange(viewer.UserId));
    }

    private static void RevokeInvitesByLocked(PartyRecord party, long inviter)
    {
        foreach (long invitee in party.Invites.Where(pair => pair.Value == inviter).Select(pair => pair.Key).ToList())
        {
            party.Invites.Remove(invitee);
        }
    }

    // The player's party, a new one of their own (announced to them) when they have none.
    private PartyRecord EnsureLocked(PartyIdentity self, PartyOutbox outbox)
    {
        if (_partyOf.GetValueOrDefault(self.UserId) is { } party)
        {
            party.Member(self.UserId)!.Refresh(self);
            return party;
        }

        PartyRecord created = NewPartyLocked(self);
        outbox.Add(self.Notifications, created.Arrange(self.UserId));
        return created;
    }

    // A party with only the player, under a new id: a client that remembers an earlier party id must not find a
    // different party under it, or it never creates its own.
    private PartyRecord NewPartyLocked(PartyIdentity self)
    {
        PartyRecord party = new(Guid.NewGuid().ToString("D"));
        party.Members.Add(new PartyMemberState(self));
        _parties.Add(party.Id, party);
        _partyOf[self.UserId] = party;
        return party;
    }
}
