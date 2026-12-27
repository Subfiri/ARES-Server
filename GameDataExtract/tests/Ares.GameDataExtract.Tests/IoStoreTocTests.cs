using System.Buffers.Binary;
using System.Text;
using Ares.GameDataExtract.Archives;

namespace Ares.GameDataExtract.Tests;

public sealed class IoStoreTocTests
{
    [Fact]
    public void Parse_TooShortOrWrongMagic_ThrowsInvalidData()
    {
        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(new byte[IoStoreToc.HeaderSize - 1], SyntheticArchives.TocKey, SyntheticArchives.PakKey));

        byte[] badMagic = ValidHeader();
        badMagic[0] = (byte)'X';
        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(badMagic, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Fact]
    public void Parse_UnsupportedVersion_ThrowsInvalidData()
    {
        byte[] toc = ValidHeader();
        toc[IoStoreToc.Field.Version] = IoStoreToc.SupportedVersion - 1;

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Theory]
    [InlineData(IoStoreToc.Field.TocHeaderSize, 64)]
    [InlineData(IoStoreToc.Field.CompressionBlockEntrySize, 8)]
    [InlineData(IoStoreToc.Field.PartitionCount, 2)]
    [InlineData(IoStoreToc.Field.CompressionBlockSize, 0)]
    [InlineData(IoStoreToc.Field.PerfectHashSeedCount, 1)]
    [InlineData(IoStoreToc.Field.ChunksWithoutPerfectHashCount, 1)]
    public void Parse_HeaderOutsideSupportedLayout_ThrowsInvalidData(int fieldOffset, int value)
    {
        byte[] toc = ValidHeader();
        BinaryPrimitives.WriteInt32LittleEndian(toc.AsSpan(fieldOffset), value);

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Fact]
    public void Parse_HeaderFieldExceedingIntMax_ThrowsInvalidData()
    {
        byte[] toc = ValidHeader();
        BinaryPrimitives.WriteUInt32LittleEndian(toc.AsSpan(IoStoreToc.Field.EntryCount), (uint)int.MaxValue + 1);

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Fact]
    public void Parse_BodyNotAlignedToAesBlock_ThrowsInvalidData()
    {
        byte[] toc = [.. ValidHeader(), 1, 2, 3];

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Fact]
    public void Parse_UnsignedAndUnindexedContainer_ReturnsEmptyHashesAndFiles()
    {
        byte[] toc = BuildToc(
            entryCount: 1,
            blockCount: 1,
            blockSize: 256,
            chunkOffset: 0,
            chunkLength: 100,
            flags: IoContainerFlags.None,
            directoryIndex: []);

        IoStoreToc parsed = IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey);

        Assert.Equal(IoContainerFlags.None, parsed.Flags);
        Assert.Single(parsed.ChunkIds);
        Assert.Single(parsed.Blocks);
        Assert.Empty(parsed.BlockHashes);
        Assert.Empty(parsed.Files);
    }

    [Fact]
    public void Parse_ChunkOutsideAddressSpace_ThrowsInvalidData()
    {
        byte[] toc = BuildToc(
            entryCount: 1,
            blockCount: 1,
            blockSize: 256,
            chunkOffset: 200,
            chunkLength: 100,
            flags: IoContainerFlags.None,
            directoryIndex: []);

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Fact]
    public void Parse_UnexpectedTrailingDataAfterChunkMeta_ThrowsInvalidData()
    {
        byte[] toc = BuildToc(
            entryCount: 0,
            blockCount: 0,
            blockSize: 256,
            chunkOffset: 0,
            chunkLength: 0,
            flags: IoContainerFlags.None,
            directoryIndex: [],
            extraTrailingBytes: 16);

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Fact]
    public void Parse_EncryptedIndexedContainer_DecryptsDirectoryIndexWithPakKey()
    {
        byte[] plainDir = BuildDirectoryIndex(
            mountPoint: "../../../",
            directories: [(IoStoreToc.NoEntry, IoStoreToc.NoEntry, IoStoreToc.NoEntry, 0)],
            files: [(0, IoStoreToc.NoEntry, 0)],
            strings: ["Asset.uasset"]);
        byte[] encryptedDir = AesEcb.Encrypt(Pad16(plainDir), SyntheticArchives.PakKey);

        byte[] toc = BuildToc(
            entryCount: 1,
            blockCount: 1,
            blockSize: 256,
            chunkOffset: 0,
            chunkLength: 16,
            flags: IoContainerFlags.Encrypted | IoContainerFlags.Indexed,
            directoryIndex: encryptedDir);

        IoStoreToc parsed = IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey);

        Assert.Equal(0, parsed.Files["../../../Asset.uasset"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sub/file.uasset")]
    [InlineData("sub\\file.uasset")]
    public void Parse_DirectoryIndexWithInvalidFileName_ThrowsInvalidData(string badName)
    {
        byte[] dir = BuildDirectoryIndex(
            mountPoint: "../../../",
            directories: [(IoStoreToc.NoEntry, IoStoreToc.NoEntry, IoStoreToc.NoEntry, 0)],
            files: [(0, IoStoreToc.NoEntry, 0)],
            strings: [badName]);

        byte[] toc = BuildToc(1, 1, 256, 0, 16, IoContainerFlags.Indexed, dir);

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Fact]
    public void Parse_DirectoryIndexWithOutOfRangeTocIndex_ThrowsInvalidData()
    {
        byte[] dir = BuildDirectoryIndex(
            mountPoint: "../../../",
            directories: [(IoStoreToc.NoEntry, IoStoreToc.NoEntry, IoStoreToc.NoEntry, 0)],
            files: [(0, IoStoreToc.NoEntry, 1)],
            strings: ["Asset.uasset"]);

        byte[] toc = BuildToc(1, 1, 256, 0, 16, IoContainerFlags.Indexed, dir);

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Fact]
    public void Parse_DirectoryIndexWithDuplicateFilePath_ThrowsInvalidData()
    {
        byte[] dir = BuildDirectoryIndex(
            mountPoint: "../../../",
            directories: [(IoStoreToc.NoEntry, IoStoreToc.NoEntry, IoStoreToc.NoEntry, 0)],
            files: [(0, 1, 0), (0, IoStoreToc.NoEntry, 0)],
            strings: ["Asset.uasset"]);

        byte[] toc = BuildToc(1, 1, 256, 0, 16, IoContainerFlags.Indexed, dir);

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    [Fact]
    public void Parse_DirectoryIndexWithUnreachableFile_ThrowsInvalidData()
    {
        byte[] dir = BuildDirectoryIndex(
            mountPoint: "../../../",
            directories: [(IoStoreToc.NoEntry, IoStoreToc.NoEntry, IoStoreToc.NoEntry, 0)],
            files: [(0, IoStoreToc.NoEntry, 0), (1, IoStoreToc.NoEntry, 0)],
            strings: ["Reachable.uasset", "Orphan.uasset"]);

        byte[] toc = BuildToc(1, 1, 256, 0, 16, IoContainerFlags.Indexed, dir);

        Assert.Throws<InvalidDataException>(() => IoStoreToc.Parse(toc, SyntheticArchives.TocKey, SyntheticArchives.PakKey));
    }

    private static byte[] ValidHeader()
    {
        byte[] header = new byte[IoStoreToc.HeaderSize];
        IoStoreToc.Magic.CopyTo(header);
        header[IoStoreToc.Field.Version] = IoStoreToc.SupportedVersion;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(IoStoreToc.Field.TocHeaderSize), IoStoreToc.HeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(IoStoreToc.Field.CompressionBlockEntrySize), IoStoreToc.BlockEntrySize);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(IoStoreToc.Field.CompressionBlockSize), 256);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(IoStoreToc.Field.PartitionCount), 1);
        return header;
    }

    private static byte[] BuildToc(int entryCount, int blockCount, int blockSize, long chunkOffset, long chunkLength,
        IoContainerFlags flags, byte[] directoryIndex, int extraTrailingBytes = 0)
    {
        MemoryStream body = new();
        for (int i = 0; i < entryCount; i++)
        {
            byte[] id = new byte[IoChunkId.Size];
            new IoChunkId((ulong)(i + 1), 0, IoChunkType.BulkData).Write(id);
            body.Write(id);
        }

        for (int i = 0; i < entryCount; i++)
        {
            body.Write([(byte)(chunkOffset >> 32), (byte)(chunkOffset >> 24), (byte)(chunkOffset >> 16), (byte)(chunkOffset >> 8), (byte)chunkOffset]);
            body.Write([(byte)(chunkLength >> 32), (byte)(chunkLength >> 24), (byte)(chunkLength >> 16), (byte)(chunkLength >> 8), (byte)chunkLength]);
        }

        for (int i = 0; i < blockCount; i++)
        {
            byte[] entry = new byte[IoStoreToc.BlockEntrySize];
            BinaryPrimitives.WriteInt64LittleEndian(entry, (long)i * blockSize);
            entry[5] = (byte)blockSize;
            entry[6] = (byte)(blockSize >> 8);
            entry[7] = (byte)(blockSize >> 16);
            entry[8] = (byte)blockSize;
            entry[9] = (byte)(blockSize >> 8);
            entry[10] = (byte)(blockSize >> 16);
            body.Write(entry);
        }

        body.Write(directoryIndex);
        body.Write(new byte[entryCount * IoStoreToc.ChunkMetaSize]);
        body.Write(new byte[extraTrailingBytes]);

        byte[] header = ValidHeader();
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(IoStoreToc.Field.EntryCount), entryCount);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(IoStoreToc.Field.CompressionBlockCount), blockCount);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(IoStoreToc.Field.CompressionBlockSize), blockSize);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(IoStoreToc.Field.DirectoryIndexSize), directoryIndex.Length);
        header[IoStoreToc.Field.ContainerFlags] = (byte)flags;
        return [.. header, .. AesEcb.Encrypt(Pad16(body.ToArray()), SyntheticArchives.TocKey)];
    }

    private static byte[] BuildDirectoryIndex(
        string mountPoint,
        IReadOnlyList<(uint Name, uint FirstChild, uint NextSibling, uint FirstFile)> directories,
        IReadOnlyList<(uint Name, uint NextFile, uint TocIndex)> files,
        IReadOnlyList<string> strings)
    {
        MemoryStream stream = new();
        WriteString(stream, mountPoint);
        stream.Write(BitConverter.GetBytes(directories.Count));
        foreach ((uint name, uint firstChild, uint nextSibling, uint firstFile) in directories)
        {
            stream.Write(BitConverter.GetBytes(name));
            stream.Write(BitConverter.GetBytes(firstChild));
            stream.Write(BitConverter.GetBytes(nextSibling));
            stream.Write(BitConverter.GetBytes(firstFile));
        }

        stream.Write(BitConverter.GetBytes(files.Count));
        foreach ((uint name, uint nextFile, uint tocIndex) in files)
        {
            stream.Write(BitConverter.GetBytes(name));
            stream.Write(BitConverter.GetBytes(nextFile));
            stream.Write(BitConverter.GetBytes(tocIndex));
        }

        stream.Write(BitConverter.GetBytes(strings.Count));
        foreach (string value in strings)
        {
            WriteString(stream, value);
        }

        return stream.ToArray();
    }

    private static void WriteString(MemoryStream stream, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value + "\0");
        stream.Write(BitConverter.GetBytes(bytes.Length));
        stream.Write(bytes);
    }

    private static byte[] Pad16(byte[] data)
    {
        byte[] padded = new byte[(data.Length + 15) & ~15];
        data.CopyTo(padded, 0);
        return padded;
    }
}
