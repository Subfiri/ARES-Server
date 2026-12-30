using Ares.Common.Logging;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Profiles;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="EnvoyRotation"/>, <see cref="StashUpgradePrices"/>,
/// and <see cref="PartyDirectory"/> boundary and input guards.
/// </summary>
public sealed class RotationStashAndPartyGuardTests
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
    public void EnvoyRotation_WindowStart_rejects_subsecond_period_and_overflow()
    {
        DateTimeOffset start = EnvoyRotation.DefaultStart;
        EnvoyRotation subSecond = new(start, TimeSpan.FromMilliseconds(500));
        Assert.Throws<ArgumentOutOfRangeException>(() => subSecond.WindowStart(0));

        EnvoyRotation weekly = EnvoyRotation.Default;
        Assert.Equal(start.ToUnixTimeSeconds(), weekly.WindowStart(0));
        Assert.Throws<OverflowException>(() => weekly.WindowStart(long.MaxValue));
    }

    [Fact]
    public void EnvoyRotation_Window_and_Week_handle_negative_offsets_and_invalid_periods()
    {
        EnvoyRotation rotation = EnvoyRotation.Default;
        Assert.Equal(-1, rotation.Window(rotation.Start - TimeSpan.FromSeconds(1)));
        Assert.Equal(3, EnvoyRotation.Week(-1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => EnvoyRotation.Week(0, 0));

        EnvoyRotation invalid = new(rotation.Start, TimeSpan.Zero);
        Assert.Throws<ArgumentOutOfRangeException>(() => invalid.Window(rotation.Start));
    }

    [Fact]
    public void StashUpgradePrices_rejects_null_inputs()
    {
        Assert.Throws<ArgumentNullException>(() => StashUpgradePrices.Of(null!));
        Assert.Throws<ArgumentNullException>(() => new StashUpgradePrices(null!, []));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void PartyDirectory_rejects_non_positive_max_party_size(int invalidSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PartyDirectory(invalidSize, new JsonEventLog(TextWriter.Null)));
    }

    [Fact]
    public void PartyDirectory_rejects_null_log()
    {
        Assert.Throws<ArgumentNullException>(() => new PartyDirectory(3, null!));
    }

    [Fact]
    public void PartyDirectory_UpdatePartyData_ignores_whitespace_permission_and_trims_valid_value()
    {
        PartyDirectory directory = new(maxPartySize: 3, new JsonEventLog(TextWriter.Null));
        NotificationStream stream = MakeStream();
        PartyIdentity leader = MakeIdentity(100, stream);

        PartyStateResponse created = directory.Get(leader);
        string partyId = created.Party.PartyId;
        string initialPermission = created.Party.InvitePermission;

        ServiceReply ignored = directory.UpdatePartyData(leader, new UpdatePartyDataRequest(
            partyId,
            PlatformSessions: null,
            new PartyPrivacySettings(PartyPrivacies.Open, "   ")));
        Assert.Equal(200, ignored.StatusCode);
        Assert.Equal(initialPermission, directory.Get(leader).Party.InvitePermission);

        ServiceReply updated = directory.UpdatePartyData(leader, new UpdatePartyDataRequest(
            partyId,
            PlatformSessions: null,
            new PartyPrivacySettings(PartyPrivacies.InviteOnly, "  leader_only  ")));
        Assert.Equal(200, updated.StatusCode);
        Assert.Equal("leader_only", directory.Get(leader).Party.InvitePermission);
    }
}
