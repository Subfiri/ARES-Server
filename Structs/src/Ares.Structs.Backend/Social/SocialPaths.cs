namespace Ares.Structs.Backend.Social;

/// <summary>Request paths of the social API: party, notifications, presence, friends and inbox.</summary>
public static class SocialPaths
{
    /// <summary><c>POST</c> <see cref="CreatePartyRequest"/>; reply <see cref="CreatePartyResponse"/>.</summary>
    public const string CreateParty = "/v1/shared/social/party/v2/create";

    /// <summary><c>PATCH</c> <see cref="UpdatePartyAttributesRequest"/>.</summary>
    public const string UpdatePartyAttributes = "/v1/shared/social/party/v2/update-party-attributes";

    /// <summary><c>POST</c> <see cref="UpdatePartyMemberDataRequest"/>.</summary>
    public const string UpdatePartyMemberData = "/v1/shared/social/party/v2/update-party-member-data";

    /// <summary><c>POST</c> <see cref="SetReadyForMatchmakingRequest"/>.</summary>
    public const string SetReadyForMatchmaking = "/v1/shared/social/party/set-ready-for-matchmaking";

    /// <summary><c>POST</c> with an empty body; reply <see cref="PartyStateResponse"/> (the leaving player's new party).</summary>
    public const string LeaveParty = "/v1/shared/social/party/leave";

    /// <summary><c>GET</c>; reply <see cref="PartyStateResponse"/>.</summary>
    public const string GetParty = "/v1/shared/social/party/get";

    /// <summary><c>POST</c> <see cref="InviteToPartyRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string InviteToParty = "/v1/shared/social/party/invite";

    /// <summary><c>POST</c> <see cref="JoinPartyRequest"/>; reply <see cref="PartyStateResponse"/>.</summary>
    public const string JoinParty = "/v1/shared/social/party/v2/join";

    /// <summary><c>POST</c> <see cref="KickFromPartyRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string KickFromParty = "/v1/shared/social/party/kick";

    /// <summary><c>POST</c> <see cref="UpdatePartyDataRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string UpdatePartyData = "/v1/shared/social/party/update-party-data";

    /// <summary><c>POST</c> <see cref="NotificationsRequest"/>; reply <see cref="NotificationsResponse"/>.</summary>
    public const string Notifications = "/v1/shared/notifications";

    /// <summary><c>POST</c> <see cref="SetRichPresenceRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string SetRichPresence = "/v1/shared/social/presence/set-rich-presence";

    /// <summary><c>POST</c> <see cref="GetRichPresenceRequest"/>; reply <see cref="GetRichPresenceResponse"/>.</summary>
    public const string GetRichPresence = "/v1/shared/social/presence/get-rich-presence";

    /// <summary><c>POST</c> <see cref="PresenceAllowlistRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string PresenceAllowlist = "/v1/shared/social/presence/allowlist";

    /// <summary><c>GET</c>; reply <see cref="BlockedPlayersResponse"/>.</summary>
    public const string BlockedPlayers = "/v1/shared/social/block-players/blocked-players";

    /// <summary><c>POST</c> <see cref="BlockPlayerRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string BlockPlayer = "/v1/shared/social/block-players/block-player";

    /// <summary><c>POST</c> <see cref="BlockPlayerRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string UnblockPlayer = "/v1/shared/social/block-players/unblock-player";

    /// <summary><c>POST</c> <see cref="RequestFriendshipRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string RequestFriendship = "/v1/shared/social/friends/request-friendship";

    /// <summary><c>POST</c> <see cref="RequestFriendshipByDisplayNameRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string RequestFriendshipByDisplayName = "/v1/shared/social/friends/request-friendship-by-display-name";

    /// <summary><c>POST</c> <see cref="DeleteFriendshipRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string DeleteFriendship = "/v1/shared/social/friends/delete-friendship";

    /// <summary><c>GET</c>; reply <see cref="GetFriendsResponse"/>.</summary>
    public const string Friends = "/v1/shared/social/friends/get-friends";

    /// <summary><c>GET</c>; reply <see cref="GetRecentlyPlayedWithResponse"/>.</summary>
    public const string RecentlyPlayedWith = "/v1/shared/social/recently-played-with";

    /// <summary><c>POST</c> <see cref="InboxMessagesRequest"/>; reply <see cref="InboxMessagesResponse"/>.</summary>
    public const string InboxMessages = "/v1/shared/inbox/get-messages";

    /// <summary><c>POST</c> <see cref="InboxMessageIdsRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string MarkInboxMessagesSeen = "/v1/shared/inbox/mark-seen";

    /// <summary><c>POST</c> <see cref="InboxMessageIdsRequest"/>; reply <see cref="EmptyResponse"/>.</summary>
    public const string DeleteInboxMessages = "/v1/shared/inbox/delete";
}
