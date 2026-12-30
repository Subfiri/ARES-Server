using Ares.Common.Logging;
using Ares.Host.Services;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Profiles;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

/// <summary>Synthetic unit tests for self-invite rejection and duplicate invite idempotency in <see cref="PartyDirectory"/>.</summary>
public sealed class PartyInviteIdempotencyTests
{
    private static PartyIdentity MakeIdentity(long userId, NotificationStream stream)
    {
        EmbarkProfile profile = new(
            TenancyUserId: userId,
            AccountId: userId + 1000,
            CreatedAt: 0,
            DisplayName: new DisplayName($"player-{userId}", "1234"),
            DisplayNameCooldownEndsAt: 0,
            Email: "",
            EmailIsVerified: true,
            EmailVerifiedAt: 0,
            ThirdPartyUserId: $"tp-{userId}",
            ThirdPartyLastSeenAccountName: $"player-{userId}",
            TosVersionSeen: "1",
            DateOfBirth: "2000-01-01",
            CountryCode: "US",
            IsSpender: false,
            VoiceChatModerationConsent: false);
        return new PartyIdentity(userId, profile, stream);
    }

    private static NotificationStream MakeStream() =>
        new(new JsonEventLog(TextWriter.Null), TimeProvider.System, TimeSpan.FromMinutes(1));

    [Fact]
    public void Invite_rejects_self_invite()
    {
        PartyDirectory directory = new(maxPartySize: 3, new JsonEventLog(TextWriter.Null));
        NotificationStream leaderStream = MakeStream();
        PartyIdentity leader = MakeIdentity(100, leaderStream);

        ServiceReply reply = directory.Invite(leader, leader.UserId, leaderStream);

        Assert.Equal(400, reply.StatusCode);
    }

    [Fact]
    public async Task Invite_is_idempotent_for_duplicate_pending_invite()
    {
        using StringWriter logWriter = new();
        PartyDirectory directory = new(maxPartySize: 3, new JsonEventLog(logWriter));
        NotificationStream leaderStream = MakeStream();
        NotificationStream inviteeStream = MakeStream();
        PartyIdentity leader = MakeIdentity(100, leaderStream);
        PartyIdentity invitee = MakeIdentity(200, inviteeStream);

        ServiceReply first = directory.Invite(leader, invitee.UserId, inviteeStream);
        ServiceReply second = directory.Invite(leader, invitee.UserId, inviteeStream);

        Assert.Equal(200, first.StatusCode);
        Assert.Equal(200, second.StatusCode);

        ServiceReply polled = await inviteeStream.PollAsync(new NotificationsRequest("0"), TestContext.Current.CancellationToken);
        NotificationsResponse received = Assert.IsType<NotificationsResponse>(polled.Body);
        Assert.Single(received.Notifications, n => n.Name == "socialPartyInvitationNotification");
        Assert.Single(logWriter.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries), line => line.Contains("\"invited\":200", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Invite_is_idempotent_for_existing_member()
    {
        PartyDirectory directory = new(maxPartySize: 3, new JsonEventLog(TextWriter.Null));
        NotificationStream leaderStream = MakeStream();
        NotificationStream memberStream = MakeStream();
        PartyIdentity leader = MakeIdentity(100, leaderStream);
        PartyIdentity member = MakeIdentity(200, memberStream);

        ServiceReply created = directory.Create(leader, new CreatePartyRequest(true, null, null, null, "en"));
        string partyId = Assert.IsType<CreatePartyResponse>(created.Body).Party.PartyId;
        Assert.Equal(200, directory.Invite(leader, member.UserId, memberStream).StatusCode);
        Assert.Equal(200, directory.Join(member, new JoinPartyRequest(partyId, null, null, null, null, null, null)).StatusCode);

        ServiceReply polled = await memberStream.PollAsync(new NotificationsRequest("0"), TestContext.Current.CancellationToken);
        NotificationsResponse before = Assert.IsType<NotificationsResponse>(polled.Body);
        ServiceReply duplicate = directory.Invite(leader, member.UserId, memberStream);

        Assert.Equal(200, duplicate.StatusCode);
        Assert.Equal(1, before.Notifications.Count(n => n.Name == "socialPartyInvitationNotification"));
    }
}
