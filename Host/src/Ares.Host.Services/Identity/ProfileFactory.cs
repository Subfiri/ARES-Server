using Ares.Host.Services.Accounts;
using Ares.Host.Services.Content;
using Ares.Structs.Backend.Profiles;

namespace Ares.Host.Services.Identity;

/// <summary>Builds an account's profile. The display name is the account name; only operators rename accounts.</summary>
public sealed class ProfileFactory
{
    private const long DisplayNameCooldownSeconds = 30 * 86400;
    private readonly Func<Account> _current;
    private readonly TimeProvider _time;

    /// <summary>Creates a profile factory backed by <paramref name="current"/> and <paramref name="time"/>.</summary>
    public ProfileFactory(Func<Account> current, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(time);
        _current = current;
        _time = time;
    }

    /// <summary>The account's tenancy user id.</summary>
    public long UserId => _current().UserId;

    /// <summary>The current profile.</summary>
    public EmbarkProfile Create()
    {
        Account account = _current();
        long now = _time.GetUtcNow().ToUnixTimeSeconds();
        long cooldownEndsAt = now > long.MaxValue - DisplayNameCooldownSeconds ? long.MaxValue : now + DisplayNameCooldownSeconds;
        string displayName = account.Name;
        return new EmbarkProfile(
            TenancyUserId: account.UserId,
            AccountId: account.Record.EmbarkUserId,
            CreatedAt: account.Record.CreatedAt,
            DisplayName: new DisplayName(displayName, PlayerDefaults.Discriminator),
            DisplayNameCooldownEndsAt: cooldownEndsAt,
            Email: PlayerDefaults.Email,
            EmailIsVerified: PlayerDefaults.EmailIsVerified,
            EmailVerifiedAt: account.Record.CreatedAt,
            ThirdPartyUserId: PlayerDefaults.ThirdPartyUserId,
            ThirdPartyLastSeenAccountName: displayName,
            TosVersionSeen: PlayerDefaults.TosVersionSeen,
            DateOfBirth: PlayerDefaults.DateOfBirth,
            CountryCode: PlayerDefaults.CountryCode,
            IsSpender: false,
            VoiceChatModerationConsent: PlayerDefaults.VoiceChatModerationConsent);
    }
}
