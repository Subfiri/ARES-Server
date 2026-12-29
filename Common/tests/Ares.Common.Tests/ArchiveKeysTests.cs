using Ares.Common.Archives;

namespace Ares.Common.Tests;

public sealed class ArchiveKeysTests
{
    /// <summary>Dummy keys: pak key bytes 00..1F, container key words 1..8.</summary>
    internal const string DummyFile = """
        # dummy keys
        pak-key = 0x000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F
        container-key = 0x00000001, 0x00000002, 0x3, 4, 0x00000005, 0x00000006, 0x00000007, 0x00000008
        """;

    /// <summary>Fingerprint of <see cref="DummyFile"/>.</summary>
    internal const string DummySha256 = "5c0d2cb321c672c26c4cbdfedb34f517600ce56f34d1b4244039146f63f8b309";

    [Fact]
    public void A_keys_file_parses_and_has_a_stable_fingerprint()
    {
        ArchiveKeys keys = ArchiveKeys.Parse(DummyFile);

        Assert.Equal([.. Enumerable.Range(0, 32).Select(i => (byte)i)], keys.PakKey);
        Assert.Equal([1u, 2u, 3u, 4u, 5u, 6u, 7u, 8u], keys.ContainerKey);
        Assert.Equal(DummySha256, keys.Fingerprint());
    }

    [Fact]
    public void Brace_lists_and_windows_line_ends_are_accepted()
    {
        ArchiveKeys keys = ArchiveKeys.Parse(
            "pak-key=000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f\r\ncontainer-key=[1,2,3,4,5,6,7,8]\r\n");

        Assert.Equal(ArchiveKeys.Parse(DummyFile).Fingerprint(), keys.Fingerprint());
    }

    [Fact]
    public void A_toc_key_line_is_optional_and_not_part_of_the_fingerprint()
    {
        ArchiveKeys keys = ArchiveKeys.Parse(DummyFile + "\ntoc-key = 0xA0A1A2A3A4A5A6A7A8A9AAABACADAEAFB0B1B2B3B4B5B6B7B8B9BABBBCBDBEBF");

        Assert.NotNull(keys.TocKey);
        Assert.Equal([.. Enumerable.Range(0xA0, 32).Select(i => (byte)i)], keys.TocKey);
        Assert.Equal(DummySha256, keys.Fingerprint());
        Assert.Null(ArchiveKeys.Parse(DummyFile).TocKey);
    }

    [Theory]
    [InlineData("pak-key = 00")]
    [InlineData("container-key = 1, 2, 3, 4, 5, 6, 7, 8")]
    [InlineData("pak-key = 000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F\ncontainer-key = 1, 2, 3")]
    [InlineData("pak-key = 000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1G\ncontainer-key = 1, 2, 3, 4, 5, 6, 7, 8")]
    [InlineData("pak-key = 000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F\ncontainer-key = 1, 2, 3, 4, 5, 6, 7, 100000000")]
    [InlineData("pak-key = 000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F\npak-key = 00\ncontainer-key = 1, 2, 3, 4, 5, 6, 7, 8")]
    [InlineData("pak-key = 000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F\ncontainer-key = 1, 2, 3, 4, 5, 6, 7, 8\ntoc-key = 00")]
    [InlineData("pak-key = 000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F\ncontainer-key = 1, 2, 3, 4, 5, 6, 7, 8\ntoc-key = 0x000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F\ntoc-key = 0x000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F")]
    [InlineData("aes = 00")]
    [InlineData("just text")]
    public void Malformed_keys_files_are_rejected(string text)
    {
        Assert.Throws<FormatException>(() => ArchiveKeys.Parse(text));
    }

    [Theory]
    [InlineData("# another file\nSECRET", "line 2 ")]
    [InlineData("SECRET=", "line 1 ")]
    [InlineData("pak-key = SECRET\ncontainer-key = 1, 2, 3, 4, 5, 6, 7, 8", "'pak-key' ")]
    [InlineData("pak-key = 000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F\ncontainer-key = 1, 2, 3, 4, 5, 6, SECRET, 8", "word 7 ")]
    public void Errors_name_the_place_and_never_the_text_which_may_be_a_key(string text, string place)
    {
        FormatException error = Assert.Throws<FormatException>(() => ArchiveKeys.Parse(text));

        Assert.StartsWith(place, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET", error.Message, StringComparison.Ordinal);
    }
}
