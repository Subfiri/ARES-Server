using Ares.Host.Services.SharedLogs;

namespace Ares.Host.Tests;

public sealed class SharedLogAddressTests
{
    [Fact]
    public void TryParse_handles_urls_with_default_and_explicit_ports()
    {
        SharedLogAddress? defaultPort = SharedLogAddress.TryParse("https://example.com/path");
        Assert.NotNull(defaultPort);
        Assert.Equal("https://", defaultPort.Scheme);
        Assert.Equal("example.com", defaultPort.Host);
        Assert.Null(defaultPort.Port);
        Assert.False(defaultPort.IsNumeric);

        SharedLogAddress? customPort = SharedLogAddress.TryParse("http://198.51.100.7:8080/api");
        Assert.NotNull(customPort);
        Assert.Equal("http://", customPort.Scheme);
        Assert.Equal("198.51.100.7", customPort.Host);
        Assert.Equal(8080, customPort.Port);
        Assert.True(customPort.IsNumeric);
    }

    [Fact]
    public void TryParse_strips_brackets_from_ipv6_urls()
    {
        SharedLogAddress? parsed = SharedLogAddress.TryParse("http://[2001:db8::1]:9000/status");
        Assert.NotNull(parsed);
        Assert.Equal("http://", parsed.Scheme);
        Assert.Equal("2001:db8::1", parsed.Host);
        Assert.Equal(9000, parsed.Port);
        Assert.True(parsed.IsNumeric);
    }

    [Theory]
    [InlineData("not://")]
    [InlineData("://example.com")]
    [InlineData("")]
    [InlineData("[]")]
    public void TryParse_returns_null_for_invalid_or_empty_addresses(string text)
    {
        Assert.Null(SharedLogAddress.TryParse(text));
    }

    [Fact]
    public void TryParse_handles_host_and_ipv4_with_and_without_port()
    {
        SharedLogAddress? hostOnly = SharedLogAddress.TryParse("game.example.com");
        Assert.Equal(new SharedLogAddress("", "game.example.com", null), hostOnly);
        Assert.False(hostOnly!.IsNumeric);

        SharedLogAddress? hostPort = SharedLogAddress.TryParse("game.example.com:7777");
        Assert.Equal(new SharedLogAddress("", "game.example.com", 7777), hostPort);

        SharedLogAddress? ipv4Port = SharedLogAddress.TryParse("203.0.113.5:1234");
        Assert.Equal(new SharedLogAddress("", "203.0.113.5", 1234), ipv4Port);
        Assert.True(ipv4Port!.IsNumeric);
    }

    [Fact]
    public void TryParse_distinguishes_ipv6_colons_from_port_separator()
    {
        SharedLogAddress? bare = SharedLogAddress.TryParse("2001:db8::42");
        Assert.NotNull(bare);
        Assert.Equal("2001:db8::42", bare.Host);
        Assert.Null(bare.Port);
        Assert.True(bare.IsNumeric);

        SharedLogAddress? bracketedPort = SharedLogAddress.TryParse("[2001:db8::42]:443");
        Assert.NotNull(bracketedPort);
        Assert.Equal("2001:db8::42", bracketedPort.Host);
        Assert.Equal(443, bracketedPort.Port);
        Assert.True(bracketedPort.IsNumeric);
    }

    [Fact]
    public void TryParse_ignores_non_numeric_port_suffix()
    {
        SharedLogAddress? parsed = SharedLogAddress.TryParse("example.com:abc");
        Assert.NotNull(parsed);
        Assert.Equal("example.com", parsed.Host);
        Assert.Null(parsed.Port);
    }
}
