using System.Security.Cryptography;
using Ares.Common.Logging;
using Ares.Common.Security;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Identity;
using Ares.Host.Services.Social;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Identity;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="NotificationStream"/>, <see cref="IdentityTokens"/>,
/// and <see cref="InviteDirectory.TryHashCode"/> guards.
/// </summary>
public sealed class NotificationAndTokenGuardTests
{
    private const string Issuer = "https://ares.local/";

    [Fact]
    public void NotificationStream_IsOnline_rejects_backward_clock_skew_and_expiry()
    {
        DateTimeOffset start = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        MutableTimeProvider clock = new(start);
        NotificationStream stream = new(new JsonEventLog(TextWriter.Null), clock, TimeSpan.FromSeconds(30));

        Assert.False(stream.IsOnline);
        stream.Heartbeat();
        Assert.True(stream.IsOnline);

        clock.Now = start.AddSeconds(-1);
        Assert.False(stream.IsOnline);

        clock.Now = start.AddSeconds(29);
        Assert.True(stream.IsOnline);

        clock.Now = start.AddSeconds(30);
        Assert.False(stream.IsOnline);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("-999")]
    [InlineData("+5")]
    public async Task NotificationStream_PollAsync_rejects_signed_cursors(string cursor)
    {
        NotificationStream stream = new(new JsonEventLog(TextWriter.Null), new MutableTimeProvider(DateTimeOffset.UnixEpoch), TimeSpan.FromSeconds(30));

        ServiceReply reply = await stream.PollAsync(new NotificationsRequest(cursor), CancellationToken.None);

        Assert.Equal(400, reply.StatusCode);
        ErrorResponse error = Assert.IsType<ErrorResponse>(reply.Body);
        Assert.Equal("invalid_notification_cursor", error.Error);
    }

    [Fact]
    public void NotificationStream_Publish_rejects_null_payload()
    {
        NotificationStream stream = new(new JsonEventLog(TextWriter.Null), new MutableTimeProvider(DateTimeOffset.UnixEpoch), TimeSpan.FromSeconds(30));

        Assert.Throws<ArgumentNullException>(() => stream.Publish(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void IdentityTokens_Validate_rejects_blank_issuer(string blankIssuer)
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);
        DateTimeOffset now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        string token = SignClaims(key, blankIssuer, now.ToUnixTimeSeconds(), now.ToUnixTimeSeconds(), now.AddMinutes(5).ToUnixTimeSeconds());

        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(token, key, blankIssuer, now));
    }

    [Fact]
    public void IdentityTokens_Validate_rejects_negative_or_inverted_lifetimes_and_accepts_valid()
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);
        DateTimeOffset now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        long nowSec = now.ToUnixTimeSeconds();

        string valid = SignClaims(key, Issuer, nowSec, nowSec, nowSec + 300);
        IdentityPrincipal principal = IdentityTokens.Validate(valid, key, Issuer, now);
        Assert.Equal(12345, principal.UserId);

        string negIat = SignClaims(key, Issuer, -1, nowSec, nowSec + 300);
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(negIat, key, Issuer, now));

        string negNbf = SignClaims(key, Issuer, nowSec, -1, nowSec + 300);
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(negNbf, key, Issuer, now));

        string zeroExp = SignClaims(key, Issuer, 0, 0, 0);
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(zeroExp, key, Issuer, now));

        string inverted = SignClaims(key, Issuer, nowSec, nowSec + 10, nowSec + 5);
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(inverted, key, Issuer, now));
    }

    [Fact]
    public void InviteDirectory_TryHashCode_trims_before_checking_max_length()
    {
        Assert.Null(InviteDirectory.TryHashCode(null));
        Assert.Null(InviteDirectory.TryHashCode("   "));
        Assert.Null(InviteDirectory.TryHashCode(new string('A', 129)));

        string maxValid = new('a', 128);
        string? unpadded = InviteDirectory.TryHashCode(maxValid);
        string? padded = InviteDirectory.TryHashCode($"  {maxValid}  ");
        Assert.NotNull(unpadded);
        Assert.Equal(unpadded, padded);
    }

    private static string SignClaims(byte[] key, string issuer, long iat, long nbf, long exp) =>
        IdentityTokens.Sign(new IdentityTokenClaims(
            Subject: "12345",
            Issuer: issuer,
            Audience: [EmbarkIdentity.Audience],
            ExpiresAt: exp,
            IssuedAt: iat,
            NotBefore: nbf,
            TokenId: "jti-1",
            Scopes: [],
            TenancyId: "t-1",
            TenancyName: "ares",
            Extension: new IdentityTokenExtension("c-1", "ares", "12345", "t-1", "ares", 0, "", false, false, "")), key);

    private sealed class MutableTimeProvider(DateTimeOffset initial) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = initial;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
