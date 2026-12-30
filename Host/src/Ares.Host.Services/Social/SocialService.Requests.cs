using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Content;
using Ares.Host.Services.Persistence;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Profiles;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Services.Social;

/// <summary>What <see cref="SocialService.RequestFriends"/> did.</summary>
public enum FriendRequestResult
{
    /// <summary>A request was sent.</summary>
    Requested,

    /// <summary>The other player's request was accepted; they are friends now.</summary>
    Accepted,

    /// <summary>The request was already pending.</summary>
    AlreadyRequested,

    /// <summary>They already were friends.</summary>
    AlreadyFriends,

    /// <summary>One of them blocks the other.</summary>
    Blocked,

    /// <summary>Both are the same account.</summary>
    Self,
}

/// <summary>Friend requests, blocks and name lookups made from the game.</summary>
public sealed partial class SocialService
{
    /// <summary>
    /// <c>POST /v1/shared/social/friends/request-friendship</c>: asks the other player to be friends, or accepts their
    /// pending request.
    /// </summary>
    public ServiceReply RequestFriendship(Account account, RequestFriendshipRequest request)
    {
        ArgumentNullException.ThrowIfNull(account);
        if ((ParseId(request.TargetTenancyUserId) ?? ParseId(request.ToTenancyUserExternalId)) is not { } otherId)
        {
            return ServiceReply.Error(400, "invalid_local_player_id");
        }

        return accounts.Find(otherId) is { } other ? RequestFriendship(account, other) : ServiceReply.Error(404, "unknown_local_player");
    }

    /// <summary>Asks the player shown as <c>name#discriminator</c> to be friends, or accepts their request.</summary>
    /// <param name="account">The requesting account.</param>
    /// <param name="request">The other player's display name.</param>
    /// <returns>The reply.</returns>
    public ServiceReply RequestFriendshipByDisplayName(Account account, RequestFriendshipByDisplayNameRequest request)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(request);
        return FindByDisplayName(request.Name, request.Discriminator) is { } other
            ? RequestFriendship(account, other)
            : ServiceReply.Error(404, "unknown_local_player");
    }

    // The reply tells the client whether the two are friends now and who the other player is.
    private ServiceReply RequestFriendship(Account account, Account other)
    {
        return RequestFriends(account, other) switch
        {
            FriendRequestResult.Blocked => ServiceReply.Error(403, "local_player_blocked"),
            FriendRequestResult.Self => ServiceReply.Error(400, "invalid_local_player_id"),
            FriendRequestResult.Accepted or FriendRequestResult.AlreadyFriends => ServiceReply.Ok(new RequestFriendshipResponse(true, ProfileOf(other))),
            _ => ServiceReply.Ok(new RequestFriendshipResponse(false, ProfileOf(other))),
        };
    }

    /// <summary>
    /// Asks <paramref name="to"/> to be friends with <paramref name="from"/>, or accepts the request <paramref name="to"/>
    /// sent, and notifies whichever is connected.
    /// </summary>
    public FriendRequestResult RequestFriends(Account from, Account to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (from.UserId == to.UserId)
        {
            return FriendRequestResult.Self;
        }

        if (database.AreBlocked(from.UserId, to.UserId))
        {
            return FriendRequestResult.Blocked;
        }

        (FriendshipRecord friendship, bool changed) = database.RequestFriendship(from.UserId, to.UserId, time.GetUtcNow().ToUnixTimeSeconds());
        if (!changed)
        {
            return friendship.Accepted ? FriendRequestResult.AlreadyFriends : FriendRequestResult.AlreadyRequested;
        }

        log.Write(new JsonObject { ["social_friendship"] = friendship.Accepted ? "added" : "requested", ["players"] = new JsonArray(from.UserId, to.UserId) });
        NotifyFriendList(from, to, friendship, FriendListUpdates.Added);
        return friendship.Accepted ? FriendRequestResult.Accepted : FriendRequestResult.Requested;
    }

    /// <summary>
    /// <c>POST /v1/shared/social/friends/delete-friendship</c>: ends the friendship or request with the player named by
    /// <c>otherTenancyUserId</c>, else by the body's first id.
    /// </summary>
    public ServiceReply DeleteFriendship(Account account, DeleteFriendshipRequest request)
    {
        ArgumentNullException.ThrowIfNull(account);
        long? otherId = ParseId(request.OtherTenancyUserId)
            ?? (request.Other ?? []).Select(member => ParseId(member.Value)).FirstOrDefault(parsed => parsed is not null);
        if (otherId is not { } id)
        {
            return ServiceReply.Error(400, "invalid_local_player_id");
        }

        if (accounts.Find(id) is { } other)
        {
            _ = RemoveFriends(account, other);
        }

        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary>
    /// <c>POST /v1/shared/social/block-players/block-player</c>: blocks the player and ends any friendship or request
    /// between them.
    /// </summary>
    public ServiceReply Block(Account account, BlockPlayerRequest request)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (Target(account, request) is not { } other)
        {
            return ServiceReply.Error(404, "unknown_local_player");
        }

        IReadOnlyList<long> blocked = database.BlockedBy(account.UserId);
        if (!blocked.Contains(other.UserId) && blocked.Count >= maxBlockedPlayers)
        {
            return ServiceReply.Error(409, "local_block_limit_reached");
        }

        if (database.Block(account.UserId, other.UserId, time.GetUtcNow().ToUnixTimeSeconds()))
        {
            log.Write(new JsonObject { ["social_block"] = "added", ["players"] = new JsonArray(account.UserId, other.UserId) });
        }

        _ = RemoveFriends(account, other);
        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary><c>POST /v1/shared/social/block-players/unblock-player</c>.</summary>
    public ServiceReply Unblock(Account account, BlockPlayerRequest request)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (Target(account, request) is not { } other)
        {
            return ServiceReply.Error(404, "unknown_local_player");
        }

        if (database.Unblock(account.UserId, other.UserId))
        {
            log.Write(new JsonObject { ["social_block"] = "removed", ["players"] = new JsonArray(account.UserId, other.UserId) });
        }

        return ServiceReply.Ok(EmptyResponse.Instance);
    }

    /// <summary><c>GET /v1/shared/social/block-players/blocked-players</c>.</summary>
    public BlockedPlayersResponse BlockedPlayers(long userId)
    {
        Account[] blocked = [.. database.BlockedBy(userId).Select(accounts.Find).OfType<Account>()];
        return new BlockedPlayersResponse(maxBlockedPlayers, [.. blocked.Select(other => other.UserId)], [.. blocked.Select(ProfileOf)]);
    }

    /// <summary>Why <paramref name="inviter"/> cannot invite <paramref name="invitee"/> to a party: an unknown player or a block; null when they can.</summary>
    public ServiceReply? InviteRefusal(long inviter, long invitee)
    {
        if (accounts.Find(invitee) is null)
        {
            return ServiceReply.Error(404, "unknown_local_player");
        }

        return database.AreBlocked(inviter, invitee) ? ServiceReply.Error(403, "local_player_blocked") : null;
    }

    /// <summary>The notification stream of <paramref name="userId"/> while their client is connected.</summary>
    public NotificationStream? ConnectedNotifications(long userId) => players.Online(userId)?.Notifications;

    /// <summary>
    /// <c>POST /v1/shared/profile/by-displayname</c>: the profile of the account with that name. Every account has the
    /// discriminator <see cref="PlayerDefaults.Discriminator"/>.
    /// </summary>
    public ServiceReply ProfileByDisplayName(ProfileByDisplayNameRequest request)
    {
        (string? name, string? discriminator) = RequestedName(request);
        return FindByDisplayName(name, discriminator) is { } account
            ? ServiceReply.Ok(new ProfileByDisplayNameResponse(ProfileOf(account)))
            : ServiceReply.Error(404, "unknown_local_player");
    }

    // The account shown as name#discriminator; every account has the default discriminator, so any other one finds none.
    private Account? FindByDisplayName(string? name, string? discriminator)
    {
        bool discriminatorMatches = discriminator is null
            || (int.TryParse(discriminator, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                && number == int.Parse(PlayerDefaults.Discriminator, CultureInfo.InvariantCulture));
        return name is not null && discriminatorMatches ? accounts.Find(name) : null;
    }

    // The other player named by a block request, by tenancy user id or account id; never the requesting account.
    private Account? Target(Account account, BlockPlayerRequest request)
    {
        long[] ids = [.. new[] { ParseId(request.PlayerId), ParseId(request.EmbarkUserId) }.OfType<long>().Distinct()];
        foreach (long id in ids)
        {
            if (id != account.UserId && accounts.Find(id) is { } byUserId)
            {
                return byUserId;
            }
        }

        return ids.Length == 0 ? null
            : accounts.List().FirstOrDefault(other => other.UserId != account.UserId && ids.Contains(other.Record.EmbarkUserId));
    }

    // The name and discriminator a lookup asks for: "name#digits" in a name member, or a name and a discriminator.
    private static (string? Name, string? Discriminator) RequestedName(ProfileByDisplayNameRequest request)
    {
        string? name = null;
        string? discriminator = null;
        foreach (JsonElement? member in new[] { request.DisplayName, request.DisplayNameSnake, request.Name, request.DisplayNameDiscriminator })
        {
            switch (member)
            {
                case { ValueKind: JsonValueKind.String } text when text.GetString() is { Length: > 0 } value:
                    if (value.Contains('#', StringComparison.Ordinal) || !value.All(char.IsAsciiDigit))
                    {
                        name ??= value;
                    }
                    else
                    {
                        discriminator ??= value;
                    }

                    break;
                case { ValueKind: JsonValueKind.Object } parts:
                    name ??= Text(parts, "name");
                    discriminator ??= Text(parts, "discriminator");
                    break;
            }
        }

        discriminator ??= request.Discriminator is { } given ? Text(given) : null;
        if (name?.LastIndexOf('#') is not { } split || split < 0)
        {
            return (name, discriminator);
        }

        discriminator = name[(split + 1)..];
        name = name[..split];
        return (name, discriminator);
    }

    private static string? Text(JsonElement parent, string member) => parent.TryGetProperty(member, out JsonElement value) ? Text(value) : null;

    private static string? Text(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }
}
