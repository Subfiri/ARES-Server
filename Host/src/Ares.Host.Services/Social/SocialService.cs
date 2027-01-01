using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Identity;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Persistence;
using Ares.Host.Services.Players;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Profiles;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Services.Social;

/// <summary>
/// Friends, recently played with and presence across accounts. Friendships and shared raids are stored; presence is
/// kept in memory for connected players only. Other players are notified through their <see cref="NotificationStream"/>,
/// so no player gate is ever taken here. What one player learns about another carries only ARES ids, ARES names and
/// the presence the player set, with platform identifiers removed from its attributes.
/// </summary>
public sealed partial class SocialService(HostDatabase database, AccountDirectory accounts, PlayerRegistry players, JsonEventLog log, TimeProvider time,
    int maxBlockedPlayers = HostSettings.DefaultMaxBlockedPlayers)
{
    /// <summary>Most players listed as recently played with.</summary>
    private const int RecentlyPlayedLimit = 50;

    // Presence attribute names that identify a player on their platform; they are never shared.
    private static readonly string[] s_platformIdentifiers = ["SessionId", "PlatformId", "PlatformUser", "ThirdParty", "AccountId", "Email"];

    private readonly Lock _lock = new();
    private readonly Dictionary<long, PresenceState> _presence = [];

    /// <summary><c>GET /v1/shared/social/friends/get-friends</c>: friends and pending requests of <paramref name="userId"/>.</summary>
    public GetFriendsResponse Friends(long userId)
    {
        List<FriendshipInfo> friends = [];
        foreach (FriendshipRecord friendship in database.FriendshipsOf(userId))
        {
            if (accounts.Find(friendship.Other(userId)) is { } other)
            {
                friends.Add(Info(friendship, userId, other));
            }
        }

        return new GetFriendsResponse(friends);
    }

    /// <summary><c>GET /v1/shared/social/recently-played-with</c>: the players <paramref name="userId"/> shared raids with, newest first.</summary>
    public GetRecentlyPlayedWithResponse RecentlyPlayedWith(long userId)
    {
        List<RecentlyPlayedWith> recent = [];
        foreach ((long other, long playedAt) in database.PlayedWith(userId, RecentlyPlayedLimit))
        {
            if (accounts.Find(other) is not { } account)
            {
                continue;
            }

            EmbarkProfile profile = ProfileOf(account);
            recent.Add(new RecentlyPlayedWith(Id(other), IsoTime(playedAt), new ShortProfile(profile.AccountId, profile.TenancyUserId,
                profile.DisplayName, profile.ThirdPartyUserId, profile.ThirdPartyLastSeenAccountName)));
        }

        return new GetRecentlyPlayedWithResponse(recent);
    }

    /// <summary>
    /// <c>POST /v1/shared/social/presence/set-rich-presence</c>: keeps the player's presence and sends it to their
    /// connected friends and to the connected additional recipients.
    /// </summary>
    public EmptyResponse SetPresence(Account account, SetRichPresenceRequest request)
    {
        ArgumentNullException.ThrowIfNull(account);
        PresenceState presence = new(account.Record.EmbarkUserId, request.RichPresence ?? "", request.Platform ?? "", Shareable(request.Attributes),
            time.GetUtcNow().ToUnixTimeSeconds());
        lock (_lock)
        {
            _presence[account.UserId] = presence;
        }

        HashSet<long> recipients = Friends(account.UserId, acceptedOnly: true);
        recipients.UnionWith((request.AdditionalRecipients ?? []).Select(ParseId).OfType<long>());
        int notified = Notify(account.UserId, recipients, presence.Update(account.UserId, isOnline: true));
        log.Write(new JsonObject { ["social_presence"] = account.UserId, ["rich_presence"] = presence.RichPresence, ["notified"] = notified });
        return EmptyResponse.Instance;
    }

    /// <summary>Forgets the presence of a player who went offline and tells their connected friends.</summary>
    public void ReportOffline(long userId)
    {
        PresenceState? presence;
        lock (_lock)
        {
            _presence.Remove(userId, out presence);
        }

        if (presence is null)
        {
            return;
        }

        try
        {
            PresenceState offline = presence with
            {
                RichPresence = "",
                Attributes = new Dictionary<string, JsonElement>(),
                UpdatedAt = time.GetUtcNow().ToUnixTimeSeconds(),
            };
            int notified = Notify(userId, Friends(userId, acceptedOnly: true), offline.Update(userId, isOnline: false));
            log.Write(new JsonObject { ["social_presence"] = userId, ["offline"] = true, ["notified"] = notified });
        }
        catch (Exception error) when (error is PersistenceException or InvalidDataException)
        {
            log.Write("database_error", error.Message);
        }
    }

    /// <summary>
    /// <c>POST /v1/shared/social/presence/get-rich-presence</c>: the presence of each asked player; players who are not
    /// connected are offline.
    /// </summary>
    public GetRichPresenceResponse GetPresence(GetRichPresenceRequest request)
    {
        return new GetRichPresenceResponse([.. (request.TenancyUserIds ?? []).Select(ParseId).OfType<long>().Distinct().Select(PresenceOf)]);
    }

    /// <summary>The presence other players see for <paramref name="userId"/>.</summary>
    public UserRichPresence PresenceOf(long userId)
    {
        if (players.Online(userId) is not { } player)
        {
            return new UserRichPresence(Id(userId), null, IsOnline: false, null, null, null, null);
        }

        PresenceState? presence;
        lock (_lock)
        {
            presence = _presence.GetValueOrDefault(userId);
        }

        long embarkUserId = player.Account.Record.EmbarkUserId;
        return presence is null
            ? new UserRichPresence(Id(userId), Id(embarkUserId), IsOnline: true, null, null, null, null)
            : new UserRichPresence(Id(userId), Id(embarkUserId), IsOnline: true, presence.RichPresence, presence.Platform, presence.Attributes,
                IsoTime(presence.UpdatedAt));
    }

    /// <summary>Makes two accounts friends (accepting a pending request between them) and notifies whichever is connected.</summary>
    /// <returns>False when they already were friends or are the same account.</returns>
    public bool AddFriends(Account first, Account second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.UserId == second.UserId || database.AcceptFriendship(first.UserId, second.UserId, time.GetUtcNow().ToUnixTimeSeconds()) is not { } added)
        {
            return false;
        }

        log.Write(new JsonObject { ["social_friendship"] = "added", ["players"] = new JsonArray(first.UserId, second.UserId) });
        NotifyFriendList(first, second, added, FriendListUpdates.Added);
        return true;
    }

    /// <summary>Ends the friendship or request between two accounts and notifies whichever is connected.</summary>
    /// <returns>False when there was none.</returns>
    public bool RemoveFriends(Account first, Account second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (database.DeleteFriendship(first.UserId, second.UserId) is not { } removed)
        {
            return false;
        }

        log.Write(new JsonObject { ["social_friendship"] = "removed", ["players"] = new JsonArray(first.UserId, second.UserId) });
        NotifyFriendList(first, second, removed, FriendListUpdates.Removed);
        return true;
    }

    /// <summary>Records that the players placed in a raid played with everyone already in it and with each other.</summary>
    public void RecordRaid(RaidPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        long[] joined = [.. placement.Joined.Distinct()];
        long[] present = [.. placement.Present.Distinct().Except(joined)];
        List<(long Player, long Other)> pairs = [];
        foreach (long player in joined)
        {
            pairs.AddRange(joined.Concat(present).Where(other => other != player).Select(other => (player, other)));
            pairs.AddRange(present.Select(other => (other, player)));
        }

        try
        {
            database.RecordPlayedWith(pairs, placement.MatchId, time.GetUtcNow().ToUnixTimeSeconds());
        }
        catch (PersistenceException error)
        {
            log.Write("database_error", error.Message);
        }
    }

    /// <summary>A time as the social API writes it: ISO 8601 UTC with milliseconds.</summary>
    internal static string IsoTime(long unixSeconds) =>
        DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    // Presence attributes without the ones that identify the player on their platform.
    private static Dictionary<string, JsonElement> Shareable(IReadOnlyDictionary<string, JsonElement>? attributes)
    {
        Dictionary<string, JsonElement> shared = new(StringComparer.Ordinal);
        foreach ((string key, JsonElement value) in attributes ?? new Dictionary<string, JsonElement>())
        {
            if (!s_platformIdentifiers.Any(marker => key.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            {
                shared[key] = value.Clone();
            }
        }

        return shared;
    }

    private HashSet<long> Friends(long userId, bool acceptedOnly)
    {
        return [.. database.FriendshipsOf(userId).Where(friendship => !acceptedOnly || friendship.Accepted).Select(friendship => friendship.Other(userId))];
    }

    // Publishes the update to each connected recipient other than the player; returns how many received it.
    private int Notify(long userId, IEnumerable<long> recipients, NotificationPayload update)
    {
        int notified = 0;
        foreach (long recipient in recipients.Where(recipient => recipient != userId))
        {
            if (players.Online(recipient) is not { } online)
            {
                continue;
            }

            online.Notifications.Publish(update);
            notified++;
        }

        return notified;
    }

    // Tells each connected side about the other. The acting player gets its own notification too: only that keeps its
    // client's friend records in line (its own replies change only what the player sees).
    private void NotifyFriendList(Account first, Account second, FriendshipRecord friendship, string update)
    {
        Notify(first, second, friendship, update);
        Notify(second, first, friendship, update);
    }

    // Tells <paramref name="receiver"/>, when connected, that its friendship with <paramref name="other"/> changed.
    private void Notify(Account receiver, Account other, FriendshipRecord friendship, string update)
    {
        players.Online(receiver.UserId)?.Notifications.Publish(FriendListUpdate(update, receiver.Record.EmbarkUserId, Info(friendship, receiver.UserId, other)));
    }

    // One side's notification of a friendship change, about the other player in <paramref name="info"/>. The client keys
    // friendships by the other player's Embark account id, so that is the friend id.
    private static SocialFriendListUpdateNotification FriendListUpdate(string update, long receiverEmbarkId, FriendshipInfo info)
    {
        EmbarkProfile other = info.Profile;
        return new SocialFriendListUpdateNotification(update, receiverEmbarkId, other.AccountId, new FriendListUpdateInfo(info.FriendshipType),
            new ShortProfile(other.AccountId, other.TenancyUserId, other.DisplayName, other.ThirdPartyUserId, other.ThirdPartyLastSeenAccountName));
    }

    // The friendship as <paramref name="userId"/> sees it, with the other account's profile.
    private FriendshipInfo Info(FriendshipRecord friendship, long userId, Account other)
    {
        string type = friendship.Accepted ? FriendshipTypes.Mutual
            : friendship.Requester == userId ? FriendshipTypes.NonMutualOutgoing
            : FriendshipTypes.NonMutualIncoming;
        return new FriendshipInfo(ProfileOf(other), type, IsoTime(friendship.Since));
    }

    private EmbarkProfile ProfileOf(Account account) => new ProfileFactory(() => account, time).Create();

    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>A player id sent as a JSON number or a decimal string; null when absent or anything else.</summary>
    internal static long? ParseId(JsonElement? value) => value is { } present ? ParseId(present) : null;

    /// <summary>A player id sent as a JSON number or a decimal string; null for anything else.</summary>
    private static long? ParseId(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt64(out long number) => number,
            JsonValueKind.String when long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out long parsed) => parsed,
            _ => null,
        };
    }

    // A connected player's last set presence (attributes already without platform identifiers).
    private sealed record PresenceState(long EmbarkUserId, string RichPresence, string Platform, IReadOnlyDictionary<string, JsonElement> Attributes, long UpdatedAt)
    {
        public SocialUserPresenceUpdateNotification Update(long userId, bool isOnline) =>
            new(Id(EmbarkUserId), Id(userId), isOnline, RichPresence, Platform, Attributes, IsoTime(UpdatedAt));
    }
}
