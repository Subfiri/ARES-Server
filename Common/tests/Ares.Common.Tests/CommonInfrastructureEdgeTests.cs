using Ares.Common.Archives;
using Ares.Common.Logging;
using Ares.Common.Security;

namespace Ares.Common.Tests;

public sealed class CommonInfrastructureEdgeTests
{
    private const string ValidPakHex = "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f";

    [Fact]
    public void ArchiveKeys_Parse_null_throws_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ArchiveKeys.Parse(null!));
    }

    [Fact]
    public void ArchiveKeys_Fingerprint_rejects_invalid_pak_key_or_container_key_lengths()
    {
        byte[] validPak = new byte[32];
        uint[] validContainer = new uint[8];

        Assert.Throws<InvalidOperationException>(() => new ArchiveKeys(null!, validContainer).Fingerprint());
        Assert.Throws<InvalidOperationException>(() => new ArchiveKeys(new byte[31], validContainer).Fingerprint());
        Assert.Throws<InvalidOperationException>(() => new ArchiveKeys(new byte[33], validContainer).Fingerprint());
        Assert.Throws<InvalidOperationException>(() => new ArchiveKeys(validPak, null!).Fingerprint());
        Assert.Throws<InvalidOperationException>(() => new ArchiveKeys(validPak, new uint[7]).Fingerprint());
        Assert.Throws<InvalidOperationException>(() => new ArchiveKeys(validPak, new uint[9]).Fingerprint());
    }

    [Fact]
    public void ArchiveKeys_Parse_rejects_missing_separator_duplicate_and_malformed_lines()
    {
        Assert.Throws<FormatException>(() => ArchiveKeys.Parse("pak-key " + ValidPakHex));
        Assert.Throws<FormatException>(() => ArchiveKeys.Parse($"pak-key = {ValidPakHex}\npak-key = {ValidPakHex}"));
        Assert.Throws<FormatException>(() => ArchiveKeys.Parse("container-key = 1, 2, 3, 4, 5, 6, 7, 8"));
        Assert.Throws<FormatException>(() => ArchiveKeys.Parse($"pak-key = {ValidPakHex}"));
        Assert.Throws<FormatException>(() => ArchiveKeys.Parse($"pak-key = {ValidPakHex}\ncontainer-key = 1, 2, 3, 4, 5, 6, 7, ZZZZ"));
    }

    [Fact]
    public void ArchiveKeys_Parse_accepts_prefixes_comments_and_toc_key_without_changing_fingerprint()
    {
        string withoutToc = $"""
            # comment
            pak-key = 0x{ValidPakHex}
            container-key = [0x1, 0x2, 0x3, 0x4, 0x5, 0x6, 0x7, 0x8]
            """;
        string withToc = withoutToc + $"\ntoc-key = {ValidPakHex}";

        ArchiveKeys first = ArchiveKeys.Parse(withoutToc);
        ArchiveKeys second = ArchiveKeys.Parse(withToc);

        Assert.Null(first.TocKey);
        Assert.NotNull(second.TocKey);
        Assert.Equal(32, second.TocKey.Length);
        Assert.Equal(first.Fingerprint(), second.Fingerprint());
    }

    [Fact]
    public void SecretFiles_ReadKey_rejects_negative_minimum_and_inverted_bounds()
    {
        string path = Path.Combine(Path.GetTempPath(), $"ares-key-bounds-{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, new byte[4]);
        try
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SecretFiles.ReadKey(path, minimumBytes: -1, maximumBytes: 8));
            Assert.Throws<ArgumentOutOfRangeException>(() => SecretFiles.ReadKey(path, minimumBytes: 8, maximumBytes: 4));

            byte[] exact = SecretFiles.ReadKey(path, minimumBytes: 4, maximumBytes: 4);
            Assert.Equal(4, exact.Length);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void JsonEventLog_Write_null_throws_ArgumentNullException()
    {
        using StringWriter output = new();
        JsonEventLog log = new(output);

        Assert.Throws<ArgumentNullException>(() => log.Write(null!));
        Assert.Equal(string.Empty, output.ToString());
    }
}
