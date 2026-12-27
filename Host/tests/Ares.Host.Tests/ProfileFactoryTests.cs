using Ares.Host.Services.Accounts;
using Ares.Host.Services.Content;
using Ares.Host.Services.Identity;
using Ares.Structs.Backend.Profiles;

namespace Ares.Host.Tests;

/// <summary>Focused unit tests for <see cref="ProfileFactory"/>.</summary>
public sealed class ProfileFactoryTests
{
    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;

        public void Advance(TimeSpan delta) => Now += delta;
    }

    private static Account MakeAccount(long userId, string name, long embarkUserId, long createdAt) =>
        new(
            userId,
            new AccountRecord(
                Name: name,
                NameKey: name.ToUpperInvariant(),
                EmbarkUserId: embarkUserId,
                CreatedAt: createdAt,
                Banned: false,
                Srp: new SrpVerifierRecord("salt", "verifier", 1000)));

    [Fact]
    public void Create_builds_profile_from_account_and_defaults()
    {
        DateTimeOffset now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
        ManualTime time = new(now);
        Account account = MakeAccount(userId: 42, name: "RaiderOne", embarkUserId: 9001, createdAt: 1700000000);
        ProfileFactory factory = new(() => account, time);

        Assert.Equal(42, factory.UserId);

        EmbarkProfile profile = factory.Create();
        Assert.Equal(42, profile.TenancyUserId);
        Assert.Equal(9001, profile.AccountId);
        Assert.Equal(1700000000, profile.CreatedAt);
        Assert.Equal("RaiderOne", profile.DisplayName.Name);
        Assert.Equal(PlayerDefaults.Discriminator, profile.DisplayName.Discriminator);
        Assert.Equal(now.ToUnixTimeSeconds() + (30 * 86400), profile.DisplayNameCooldownEndsAt);
        Assert.Equal(PlayerDefaults.Email, profile.Email);
        Assert.Equal(PlayerDefaults.EmailIsVerified, profile.EmailIsVerified);
        Assert.Equal(1700000000, profile.EmailVerifiedAt);
        Assert.Equal(PlayerDefaults.ThirdPartyUserId, profile.ThirdPartyUserId);
        Assert.Equal("RaiderOne", profile.ThirdPartyLastSeenAccountName);
        Assert.Equal(PlayerDefaults.TosVersionSeen, profile.TosVersionSeen);
        Assert.Equal(PlayerDefaults.DateOfBirth, profile.DateOfBirth);
        Assert.Equal(PlayerDefaults.CountryCode, profile.CountryCode);
        Assert.False(profile.IsSpender);
        Assert.Equal(PlayerDefaults.VoiceChatModerationConsent, profile.VoiceChatModerationConsent);
    }

    [Fact]
    public void Create_reflects_updated_account_name_and_advancing_time()
    {
        DateTimeOffset start = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
        ManualTime time = new(start);
        Account[] current = [MakeAccount(userId: 7, name: "Before", embarkUserId: 100, createdAt: 1700000100)];
        ProfileFactory factory = new(() => current[0], time);

        EmbarkProfile first = factory.Create();
        Assert.Equal("Before", first.DisplayName.Name);

        time.Advance(TimeSpan.FromDays(5));
        current[0] = MakeAccount(userId: 7, name: "After", embarkUserId: 100, createdAt: 1700000100);

        EmbarkProfile second = factory.Create();
        Assert.Equal("After", second.DisplayName.Name);
        Assert.Equal("After", second.ThirdPartyLastSeenAccountName);
        Assert.Equal(first.DisplayNameCooldownEndsAt + (5 * 86400), second.DisplayNameCooldownEndsAt);
    }
}
