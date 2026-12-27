using Ares.Host.Services.SharedLogs;

namespace Ares.Host.Tests;

public sealed class SharedLogPseudonymsTests
{
    [Fact]
    public void Player_numbers_sequentially_and_is_case_insensitive()
    {
        SharedLogPseudonyms pseudonyms = new();

        Assert.Equal("player-1", pseudonyms.Player("Alice"));
        Assert.Equal("player-1", pseudonyms.Player("alice"));
        Assert.Equal("player-2", pseudonyms.Player("Bob"));
        Assert.Equal(2, pseudonyms.Players);
    }

    [Fact]
    public void SamePlayer_aliases_names_transitively_and_ignores_self_alias()
    {
        SharedLogPseudonyms pseudonyms = new();
        pseudonyms.SamePlayer("acct-1", "Alice");
        pseudonyms.SamePlayer("Alice", "alice-alt");
        pseudonyms.SamePlayer("alice", "ALICE"); // self-alias must not create a cycle

        Assert.Equal("player-1", pseudonyms.Player("acct-1"));
        Assert.Equal("player-1", pseudonyms.Player("Alice"));
        Assert.Equal("player-1", pseudonyms.Player("alice-alt"));
        Assert.Equal(1, pseudonyms.Players);
    }

    [Fact]
    public void Id_ignores_hyphens_and_case()
    {
        SharedLogPseudonyms pseudonyms = new();

        Assert.Equal("id-1", pseudonyms.Id("550E8400-E29B-41D4-A716-446655440000"));
        Assert.Equal("id-1", pseudonyms.Id("550e8400e29b41d4a716446655440000"));
        Assert.Equal("id-2", pseudonyms.Id("00000000-0000-0000-0000-000000000001"));
    }

    [Fact]
    public void Port_assigns_stable_sequential_pseudonyms()
    {
        SharedLogPseudonyms pseudonyms = new();

        Assert.Equal("port-1", pseudonyms.Port(7777));
        Assert.Equal("port-2", pseudonyms.Port(8080));
        Assert.Equal("port-1", pseudonyms.Port(7777));
    }

    [Theory]
    [InlineData("127.0.0.1", "127.0.0.1")]
    [InlineData("::1", "::1")]
    [InlineData("0.0.0.0", "0.0.0.0")]
    [InlineData("::", "::")]
    [InlineData("localhost", "localhost")]
    [InlineData("LOCALHOST", "LOCALHOST")]
    public void Address_preserves_loopback_any_and_localhost(string host, string expected)
    {
        SharedLogPseudonyms pseudonyms = new();

        Assert.Equal(expected, pseudonyms.Address(host, null));
        Assert.Equal(0, pseudonyms.Addresses);
    }

    [Fact]
    public void Address_pseudonymizes_public_hosts_and_normalizes_ipv4_mapped_ipv6()
    {
        SharedLogPseudonyms pseudonyms = new();

        Assert.Equal("address-1", pseudonyms.Address("198.51.100.10", null));
        Assert.Equal("address-1", pseudonyms.Address("::ffff:198.51.100.10", null));
        Assert.Equal("address-2:port-1", pseudonyms.Address("example.com", 443));
        Assert.Equal("address-2:port-1", pseudonyms.Address("EXAMPLE.COM", 443));
        Assert.Equal("127.0.0.1:port-2", pseudonyms.Address("127.0.0.1", 8080));
        Assert.Equal(2, pseudonyms.Addresses);
    }
}
