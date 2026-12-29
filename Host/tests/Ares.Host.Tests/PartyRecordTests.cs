using System.Text.Json;
using Ares.Common.Logging;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Profiles;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

/// <summary>Focused unit tests for <see cref="PartyRecord"/>, <see cref="PartyMemberState"/>, and <see cref="PartyOutbox"/>.</summary>
public sealed class PartyRecordTests
{
    private static PartyIdentity MakeIdentity(long userId, string name, NotificationStream? stream = null)
    {
        EmbarkProfile profile = new(
            TenancyUserId: userId,
            AccountId: userId + 1000,
            CreatedAt: 1700000000,
            DisplayName: new DisplayName(name, "0001"),
            DisplayNameCooldownEndsAt: 1700086400,
            Email: $"{name}@example.invalid",
            EmailIsVerified: true,
            EmailVerifiedAt: 1700000000,
            ThirdPartyUserId: $"steam-{userId}",
            ThirdPartyLastSeenAccountName: name,
            TosVersionSeen: "1",
            DateOfBirth: "2000-01-01",
            CountryCode: "US",
            IsSpender: false,
            VoiceChatModerationConsent: false);

        return new PartyIdentity(
            userId,
            profile,
            stream ?? new NotificationStream(new JsonEventLog(TextWriter.Null), TimeProvider.System, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void Snapshot_State_and_Arrange_isolate_platform_session_ids_per_viewer()
    {
        PartyRecord party = new("party-1");
        PartyMemberState leader = new(MakeIdentity(1, "Alpha")) { PlatformSessionId = "sess-alpha" };
        PartyMemberState guest = new(MakeIdentity(2, "Beta")) { PlatformSessionId = "sess-beta" };
        party.Members.AddRange([leader, guest]);

        Assert.Equal(1, party.Leader);
        Assert.Same(guest, party.Member(2));
        Assert.Null(party.Member(999));

        Party viewerOne = party.Snapshot(viewer: 1);
        Assert.Equal("sess-alpha", viewerOne.MembersData.Single(m => m.TenancyUserId == 1).PlatformSessionId);
        Assert.Equal("", viewerOne.MembersData.Single(m => m.TenancyUserId == 2).PlatformSessionId);

        PartyStateResponse viewerTwoState = party.State(viewer: 2, maxPartySize: 3);
        Assert.Equal(3, viewerTwoState.MaxPartySize);
        Assert.Equal("", viewerTwoState.Party.MembersData.Single(m => m.TenancyUserId == 1).PlatformSessionId);
        Assert.Equal("sess-beta", viewerTwoState.Party.MembersData.Single(m => m.TenancyUserId == 2).PlatformSessionId);

        PartyArrangeNotification arrange = party.Arrange(viewer: 1);
        Assert.Equal("party-1", arrange.PartyId);
        Assert.Equal(1, arrange.LeaderTenancyUserId);
        Assert.Equal([1L, 2L], arrange.PartyMembersIds);
        Assert.Equal("sess-alpha", arrange.PartyMembersData.Single(m => m.MemberProfile.TenancyUserId == 1).PlatformSessionId);
        Assert.Equal("", arrange.PartyMembersData.Single(m => m.MemberProfile.TenancyUserId == 2).PlatformSessionId);
    }

    [Fact]
    public void Readiness_is_included_only_after_ReadinessReported_is_set()
    {
        PartyRecord party = new("party-2");
        PartyMemberState unreported = new(MakeIdentity(1, "Alpha")) { Ready = true, ReadinessReported = false };
        PartyMemberState reported = new(MakeIdentity(2, "Beta")) { Ready = true, ReadinessReported = true };
        party.Members.AddRange([unreported, reported]);

        Party snapshot = party.Snapshot(viewer: 1);
        PartyMemberReadiness only = Assert.Single(snapshot.PartyMemberMatchmakingReadiness);
        Assert.Equal(2, only.TenancyUserId);
        Assert.True(only.IsReadyForMatchmaking);

        // Roster always reports every member's readiness flag directly.
        PartyRoster roster = party.Roster();
        Assert.Equal(2, roster.Members.Count);
        Assert.All(roster.Members, member => Assert.True(member.Ready));
    }

    [Fact]
    public void MemberState_Refresh_and_ShortProfile_update_cleanly()
    {
        PartyMemberState state = new(MakeIdentity(10, "OldName"));
        Assert.Equal("OldName", state.ShortProfile.DisplayName.Name);
        Assert.Equal("", state.SessionFor(viewer: 99));

        state.PlatformSessionId = "secret";
        Assert.Equal("secret", state.SessionFor(viewer: 10));
        Assert.Equal("", state.SessionFor(viewer: 11));

        PartyIdentity refreshed = MakeIdentity(10, "NewName");
        state.Refresh(refreshed);
        Assert.Equal("NewName", state.ShortProfile.DisplayName.Name);
        Assert.Same(refreshed.Notifications, state.Notifications);
    }

    [Fact]
    public void Snapshot_copies_attributes_dictionary()
    {
        PartyRecord party = new("party-3");
        party.Members.Add(new PartyMemberState(MakeIdentity(1, "Solo")));
        party.Attributes["mode"] = JsonDocument.Parse("\"trios\"").RootElement.Clone();

        Party snapshot = party.Snapshot(viewer: 1);
        party.Attributes["mode"] = JsonDocument.Parse("\"duos\"").RootElement.Clone();

        Assert.Equal("trios", snapshot.Attributes["mode"].GetString());
    }

    [Fact]
    public void Outbox_publishes_notifications_and_invokes_changed_callback()
    {
        NotificationStream stream1 = new(new JsonEventLog(TextWriter.Null), TimeProvider.System, TimeSpan.FromSeconds(30));
        NotificationStream stream2 = new(new JsonEventLog(TextWriter.Null), TimeProvider.System, TimeSpan.FromSeconds(30));
        PartyRecord party = new("party-4");
        party.Members.Add(new PartyMemberState(MakeIdentity(1, "Alpha", stream1)));
        party.Members.Add(new PartyMemberState(MakeIdentity(2, "Beta", stream2)));

        PartyOutbox outbox = new();
        party.NotifyAll(outbox, new PartyInventoryChangedNotification(2));
        outbox.Changed(2, party);

        List<PartyChange> changes = [];
        outbox.Publish(changes.Add);

        PartyChange change = Assert.Single(changes);
        Assert.Equal(2, change.Player);
        Assert.Equal([1L, 2L], change.Members);

        // Null callback must also succeed cleanly.
        PartyOutbox second = new();
        second.Changed(1, party);
        second.Publish(null);
    }
}
