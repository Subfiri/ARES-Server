using System.Buffers.Binary;
using Ares.GameDataExtract.Archives;

namespace Ares.GameDataExtract.Tests;

public sealed class TheiaFileTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("ares-theia-").FullName;

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(9)]
    public void Wrong_container_key_length_throws_argument_exception(int length)
    {
        string path = Path.Combine(_directory, "data.pak");
        File.WriteAllBytes(path, []);
        uint[] badKey = new uint[length];

        Assert.Throws<ArgumentException>(() => new TheiaFile(path, badKey));
    }

    [Fact]
    public void Missing_metadata_file_throws_invalid_data_exception()
    {
        string path = Path.Combine(_directory, "missing.pak");
        File.WriteAllBytes(path, new byte[16]);

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => new TheiaFile(path, ContainerKey()));
        Assert.Contains("missing.pak.meta", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Truncated_metadata_file_throws_invalid_data_exception()
    {
        string path = Path.Combine(_directory, "trunc.pak");
        File.WriteAllBytes(path, new byte[16]);
        File.WriteAllBytes(path + TheiaFile.MetadataExtension, new byte[TheiaFile.PagesOffset - 1]);

        Assert.Throws<InvalidDataException>(() => new TheiaFile(path, ContainerKey()));
    }

    [Fact]
    public void Bad_metadata_magic_throws_invalid_data_exception()
    {
        string path = Path.Combine(_directory, "badmagic.pak");
        byte[] data = new byte[16];
        byte[] meta = BuildMetadata(data.Length, Seed(), [PageKey(1)]);
        meta[0] = (byte)'X';
        File.WriteAllBytes(path, data);
        File.WriteAllBytes(path + TheiaFile.MetadataExtension, meta);

        Assert.Throws<InvalidDataException>(() => new TheiaFile(path, ContainerKey()));
    }

    [Fact]
    public void Mismatched_data_length_throws_invalid_data_exception()
    {
        string path = Path.Combine(_directory, "mismatch.pak");
        byte[] data = new byte[32];
        byte[] meta = BuildMetadata(64, Seed(), [PageKey(1)]);
        File.WriteAllBytes(path, data);
        File.WriteAllBytes(path + TheiaFile.MetadataExtension, meta);

        Assert.Throws<InvalidDataException>(() => new TheiaFile(path, ContainerKey()));
    }

    [Fact]
    public void Read_outside_data_file_bounds_throws_invalid_data_exception()
    {
        string path = WriteEncryptedFile("bounds.pak", new byte[64], Seed(), [PageKey(1)]);
        using TheiaFile file = new(path, ContainerKey());

        Assert.Equal(64, file.Length);
        Assert.Throws<InvalidDataException>(() => file.Read(-1, new byte[1]));
        Assert.Throws<InvalidDataException>(() => file.Read(60, new byte[5]));
        Assert.Throws<InvalidDataException>(() => file.Read(65, []));
    }

    [Fact]
    public void Read_missing_page_key_throws_invalid_data_exception()
    {
        string path = Path.Combine(_directory, "nokey.pak");
        byte[] data = new byte[TheiaFile.PageSize + 16];
        byte[] meta = BuildMetadata(data.Length, Seed(), [PageKey(1)]);
        File.WriteAllBytes(path, data);
        File.WriteAllBytes(path + TheiaFile.MetadataExtension, meta);
        using TheiaFile file = new(path, ContainerKey());

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => file.Read(TheiaFile.PageSize, new byte[8]));
        Assert.Contains("Page 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_decrypts_within_single_page_and_at_nonzero_offset()
    {
        byte[] plain = [.. Enumerable.Range(0, 300).Select(i => (byte)((i * 37) + 11))];
        string path = WriteEncryptedFile("single.pak", plain, Seed(), [PageKey(10)]);
        using TheiaFile file = new(path, ContainerKey());

        byte[] full = new byte[plain.Length];
        file.Read(0, full);
        Assert.Equal(plain, full);

        byte[] slice = new byte[120];
        file.Read(73, slice);
        Assert.Equal(plain.AsSpan(73, 120).ToArray(), slice);
    }

    [Fact]
    public void Read_decrypts_across_page_boundary_with_distinct_page_keys()
    {
        byte[] plain = [.. Enumerable.Range(0, TheiaFile.PageSize + 200).Select(i => (byte)((i * 13) + 5))];
        string path = WriteEncryptedFile("cross.pak", plain, Seed(), [PageKey(1), PageKey(2)]);
        using TheiaFile file = new(path, ContainerKey());

        const int Start = TheiaFile.PageSize - 100;
        byte[] across = new byte[200];
        file.Read(Start, across);
        Assert.Equal(plain.AsSpan(Start, 200).ToArray(), across);
    }

    private string WriteEncryptedFile(string name, byte[] plain, byte[] seed, uint[][] pageKeys)
    {
        uint[] containerKey = ContainerKey();
        byte[] paddedSeed = new byte[64];
        seed.CopyTo(paddedSeed, 0);
        uint[] master = TheiaCipher.Hash64(paddedSeed);

        byte[] encrypted = new byte[plain.Length];
        int at = 0;
        int pageIndex = 0;
        while (at < plain.Length)
        {
            int count = Math.Min(TheiaFile.PageSize, plain.Length - at);
            // DecryptPage subtracts keystream bytes mod 256; applying it to zeros gives (-keystream).
            byte[] negatedStream = new byte[count];
            TheiaCipher.DecryptPage(negatedStream, 0, containerKey, master, pageKeys[pageIndex]);
            for (int i = 0; i < count; i++)
            {
                encrypted[at + i] = (byte)(plain[at + i] - negatedStream[i]);
            }

            at += count;
            pageIndex++;
        }

        string path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, encrypted);
        File.WriteAllBytes(path + TheiaFile.MetadataExtension, BuildMetadata(plain.Length, seed, pageKeys));
        return path;
    }

    private static byte[] BuildMetadata(long length, byte[] seed, uint[][] pageKeys)
    {
        byte[] meta = new byte[TheiaFile.PagesOffset + (pageKeys.Length * TheiaFile.PageRecordSize)];
        TheiaFile.Magic.CopyTo(meta);
        BinaryPrimitives.WriteInt64LittleEndian(meta.AsSpan(TheiaFile.SizeOffset), length);
        seed.CopyTo(meta.AsSpan(TheiaFile.SeedOffset));
        for (int p = 0; p < pageKeys.Length; p++)
        {
            int keyOffset = TheiaFile.PagesOffset + (p * TheiaFile.PageRecordSize) + 32;
            for (int i = 0; i < TheiaCipher.KeyWords; i++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(meta.AsSpan(keyOffset + (i * sizeof(uint))), pageKeys[p][i]);
            }
        }

        return meta;
    }

    private static uint[] ContainerKey() => [1, 2, 3, 4, 5, 6, 7, 8];

    private static byte[] Seed() => [.. Enumerable.Range(0, 32).Select(i => (byte)(i + 3))];

    private static uint[] PageKey(uint salt) => [.. Enumerable.Range(0, TheiaCipher.KeyWords).Select(i => (salt * 100) + (uint)i)];
}
