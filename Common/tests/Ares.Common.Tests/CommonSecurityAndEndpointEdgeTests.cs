using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Ares.Common.Endpoints;
using Ares.Common.Security;

namespace Ares.Common.Tests;

/// <summary>
/// Fast deterministic unit tests for ConnectionHost DNS label validation, OperatorToken,
/// Hs256Jwt strict verification, and Loopback edge cases. Runs without MongoDB or ARES_GAMEDATA_DIR.
/// </summary>
public sealed class CommonSecurityAndEndpointEdgeTests
{
    private static readonly byte[] s_key = Encoding.ASCII.GetBytes("0123456789abcdef0123456789abcdef");

    [Theory]
    [InlineData("play.example.com", true)]
    [InlineData("my-game-1.example.com", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("a..b", false)]
    [InlineData("a-.b", false)]
    [InlineData("a.-b", false)]
    [InlineData(".example.com", false)]
    [InlineData("example.com.", false)]
    [InlineData("play.example.com?x=1", false)]
    [InlineData("play_game.example.com", false)]
    [InlineData("::1", false)]
    [InlineData("play example.com", false)]
    [InlineData(null, false)]
    public void Connection_host_enforces_rfc_1123_labels_and_rejects_url_parts(string? host, bool expected)
    {
        Assert.Equal(expected, ConnectionHost.IsValid(host));
        if (!expected)
        {
            Assert.Throws<ArgumentException>(() => ConnectionHost.Validate(host));
        }
    }

    [Fact]
    public void Connection_host_enforces_label_and_total_length_boundaries()
    {
        string label63 = new('a', 63);
        string label64 = new('a', 64);
        Assert.True(ConnectionHost.IsValid($"{label63}.com"));
        Assert.False(ConnectionHost.IsValid($"{label64}.com"));

        // 63 + 1 + 63 + 1 + 63 + 1 + 61 = 253
        string maxHost = $"{label63}.{label63}.{label63}.{new string('b', 61)}";
        Assert.Equal(253, maxHost.Length);
        Assert.True(ConnectionHost.IsValid(maxHost));
        Assert.False(ConnectionHost.IsValid(maxHost + "b"));
    }

    [Fact]
    public void Operator_token_validates_length_ascii_and_exact_bearer_header()
    {
        string valid = new('k', OperatorToken.MinimumLength);
        Assert.Equal(valid, OperatorToken.Validate(valid));
        Assert.Throws<ArgumentException>(() => OperatorToken.Validate(null));
        Assert.Throws<ArgumentException>(() => OperatorToken.Validate(new string('k', OperatorToken.MinimumLength - 1)));
        Assert.Throws<ArgumentException>(() => OperatorToken.Validate(new string('é', OperatorToken.MinimumLength)));

        Assert.True(OperatorToken.Authorizes($"Bearer {valid}", valid));
        Assert.False(OperatorToken.Authorizes(null, valid));
        Assert.False(OperatorToken.Authorizes("", valid));
        Assert.False(OperatorToken.Authorizes(valid, valid));
        Assert.False(OperatorToken.Authorizes($"bearer {valid}", valid));
        Assert.False(OperatorToken.Authorizes($"Bearer {valid} ", valid));
        Assert.False(OperatorToken.Authorizes($"Bearer {new string('x', OperatorToken.MinimumLength)}", valid));
    }

    [Fact]
    public void Hs256_jwt_round_trips_and_rejects_malformed_tampered_or_duplicate_claims()
    {
        byte[] header = """{"alg":"HS256","typ":"JWT"}"""u8.ToArray();
        byte[] claims = """{"sub":"42","nested":{"a":1}}"""u8.ToArray();
        string token = Hs256Jwt.Sign(header, claims, s_key);

        VerifiedToken verified = Hs256Jwt.Verify(token, s_key);
        Assert.Equal("HS256", verified.Header.GetProperty("alg").GetString());
        Assert.Equal("42", verified.Claims.GetProperty("sub").GetString());

        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify(null, s_key));
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify("", s_key));
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify(new string('a', Hs256Jwt.MaximumTokenLength + 1), s_key));
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify("a.b", s_key));
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify("a.b.c.d", s_key));
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify(token, Encoding.ASCII.GetBytes("wrong-key-wrong-key-wrong-key-32")));
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify(token + "!", s_key));

        // Wrong alg / typ.
        string noneAlg = Hs256Jwt.Sign("""{"alg":"none","typ":"JWT"}"""u8, claims, s_key);
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify(noneAlg, s_key));

        // Non-object claims payload.
        string arrayClaims = Hs256Jwt.Sign(header, "[1,2,3]"u8, s_key);
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify(arrayClaims, s_key));

        // Duplicate top-level and nested claim names.
        string dupTop = Hs256Jwt.Sign(header, """{"sub":"1","sub":"2"}"""u8, s_key);
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify(dupTop, s_key));
        string dupNested = Hs256Jwt.Sign(header, """{"arr":[{"x":1,"x":2}]}"""u8, s_key);
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify(dupNested, s_key));

        // Corrupted base64url segment.
        string badSig = $"{Base64Url.EncodeToString(header)}.{Base64Url.EncodeToString(claims)}.{Convert.ToHexString(HMACSHA256.HashData(s_key, "x"u8))}";
        Assert.Throws<TokenRejectedException>(() => Hs256Jwt.Verify(badSig, s_key));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("127.0.0.2", true)]
    [InlineData("LOCALHOST", true)]
    [InlineData("[::1", false)]
    [InlineData("192.0.2.1", false)]
    [InlineData("example.com", false)]
    public void Loopback_handles_null_case_and_malformed_brackets(string? host, bool expected)
    {
        Assert.Equal(expected, Loopback.IsLoopbackHost(host));
    }
}
