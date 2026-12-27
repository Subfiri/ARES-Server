using System.Security.Cryptography;
using Ares.Common.Security;
using Ares.Host.Services.Identity;
using Ares.Structs.Backend.Identity;

namespace Ares.Host.Tests;

public sealed class IdentityTokensTests
{
    private const string Issuer = "https://ares.example/";
    private static readonly byte[] s_key = RandomNumberGenerator.GetBytes(32);
    private static readonly DateTimeOffset s_now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Sign_and_Validate_round_trip_valid_token()
    {
        string token = IdentityTokens.Sign(Claims(subject: "12345", tokenId: "jti-1"), s_key);

        IdentityPrincipal principal = IdentityTokens.Validate(token, s_key, Issuer, s_now);

        Assert.Equal(12345L, principal.UserId);
        Assert.Equal("jti-1", principal.TokenId);
    }

    [Fact]
    public void Validate_rejects_wrong_key_issuer_or_audience()
    {
        string token = IdentityTokens.Sign(Claims(), s_key);

        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(token, RandomNumberGenerator.GetBytes(32), Issuer, s_now));
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(token, s_key, "https://other.example/", s_now));
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(token, s_key, Issuer, s_now, "other-audience"));
    }

    [Fact]
    public void Validate_rejects_expired_not_yet_valid_and_future_issued_tokens()
    {
        long nowSec = s_now.ToUnixTimeSeconds();

        string expired = IdentityTokens.Sign(Claims(iat: nowSec - 100, nbf: nowSec - 100, exp: nowSec), s_key);
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(expired, s_key, Issuer, s_now));

        string notYetValid = IdentityTokens.Sign(Claims(iat: nowSec, nbf: nowSec + 10, exp: nowSec + 100), s_key);
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(notYetValid, s_key, Issuer, s_now));

        string futureIat = IdentityTokens.Sign(Claims(iat: nowSec + 60, nbf: nowSec, exp: nowSec + 120), s_key);
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(futureIat, s_key, Issuer, s_now));
    }

    [Fact]
    public void Validate_rejects_invalid_subject_or_token_id()
    {
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(IdentityTokens.Sign(Claims(subject: "0123"), s_key), s_key, Issuer, s_now));
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(IdentityTokens.Sign(Claims(subject: "not-a-number"), s_key), s_key, Issuer, s_now));
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(IdentityTokens.Sign(Claims(tokenId: ""), s_key), s_key, Issuer, s_now));
        Assert.Throws<TokenRejectedException>(() => IdentityTokens.Validate(IdentityTokens.Sign(Claims(tokenId: new string('a', 129)), s_key), s_key, Issuer, s_now));
    }

    [Theory]
    [InlineData("1", true, 1L)]
    [InlineData("9223372036854775807", true, long.MaxValue)]
    [InlineData("0", false, 0L)]
    [InlineData("01", false, 0L)]
    [InlineData("-5", false, 0L)]
    [InlineData("9223372036854775808", false, 0L)]
    [InlineData("", false, 0L)]
    [InlineData(null, false, 0L)]
    public void IsUserId_accepts_only_canonical_positive_int64_strings(string? text, bool expected, long expectedId)
    {
        Assert.Equal(expected, IdentityTokens.IsUserId(text, out long actual));
        Assert.Equal(expectedId, actual);
    }

    private static IdentityTokenClaims Claims(
        string subject = "42",
        string tokenId = "tok-abc",
        long? iat = null,
        long? nbf = null,
        long? exp = null)
    {
        long nowSec = s_now.ToUnixTimeSeconds();
        return new IdentityTokenClaims(
            Subject: subject,
            Issuer: Issuer,
            Audience: [EmbarkIdentity.Audience],
            ExpiresAt: exp ?? nowSec + IdentityTokens.LifetimeSeconds,
            IssuedAt: iat ?? nowSec,
            NotBefore: nbf ?? nowSec,
            TokenId: tokenId,
            Scopes: [],
            TenancyId: "t1",
            TenancyName: "tenancy",
            Extension: new IdentityTokenExtension("client", "company", subject, "t1", "tenancy", 0, "", false, false, ""));
    }
}
