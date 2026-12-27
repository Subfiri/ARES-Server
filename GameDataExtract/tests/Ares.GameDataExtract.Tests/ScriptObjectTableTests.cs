using System.Buffers.Binary;
using System.Text;
using Ares.GameDataExtract.Packages;

namespace Ares.GameDataExtract.Tests;

public sealed class ScriptObjectTableTests
{
    [Fact]
    public void Parse_reads_entries_and_PathOf_resolves_outer_chains_and_numbered_names()
    {
        PackageObjectIndex pkgId = new(1);
        PackageObjectIndex classId = new(2);
        PackageObjectIndex defaultId = new(3);
        PackageObjectIndex missingOuterId = new(4);
        PackageObjectIndex unknownId = new(99);

        ulong nullId = PackageObjectIndex.Null.Value;
        byte[] chunk = BuildChunk(
            ["/Script/Engine", "StaticMeshComponent", "Node"],
            [
                (NameIndex: 0u, Number: 0u, Id: pkgId.Value, Outer: nullId, DefaultClass: nullId),
                (NameIndex: 1u, Number: 0u, Id: classId.Value, Outer: pkgId.Value, DefaultClass: defaultId.Value),
                (NameIndex: 2u, Number: 3u, Id: defaultId.Value, Outer: classId.Value, DefaultClass: nullId),
                (NameIndex: 2u, Number: 0u, Id: missingOuterId.Value, Outer: unknownId.Value, DefaultClass: nullId),
            ]);

        ScriptObjectTable table = ScriptObjectTable.Parse(chunk);

        Assert.Equal(4, table.Count);
        Assert.Equal("/Script/Engine", table.PathOf(pkgId));
        Assert.Equal("/Script/Engine.StaticMeshComponent", table.PathOf(classId));
        Assert.Equal("/Script/Engine.StaticMeshComponent:Node_2", table.PathOf(defaultId));
        Assert.Null(table.PathOf(missingOuterId));
        Assert.Null(table.PathOf(unknownId));
    }

    [Fact]
    public void Parse_rejects_out_of_range_name_index_duplicate_id_and_trailing_bytes()
    {
        byte[] badNameIndex = BuildChunk(["OnlyOne"], [(NameIndex: 1u, Number: 0u, Id: 10UL, Outer: 0UL, DefaultClass: 0UL)]);
        Assert.Throws<InvalidDataException>(() => ScriptObjectTable.Parse(badNameIndex));

        byte[] duplicateId = BuildChunk(
            ["A", "B"],
            [
                (NameIndex: 0u, Number: 0u, Id: 10UL, Outer: 0UL, DefaultClass: 0UL),
                (NameIndex: 1u, Number: 0u, Id: 10UL, Outer: 0UL, DefaultClass: 0UL),
            ]);
        Assert.Throws<InvalidDataException>(() => ScriptObjectTable.Parse(duplicateId));

        byte[] withTrailing = [.. BuildChunk(["A"], [(NameIndex: 0u, Number: 0u, Id: 10UL, Outer: 0UL, DefaultClass: 0UL)]), 0xFF];
        Assert.Throws<InvalidDataException>(() => ScriptObjectTable.Parse(withTrailing));
    }

    private static byte[] BuildChunk(
        string[] names,
        (uint NameIndex, uint Number, ulong Id, ulong Outer, ulong DefaultClass)[] entries)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);

        writer.Write(names.Length);
        if (names.Length > 0)
        {
            byte[][] encoded = [.. names.Select(Encoding.UTF8.GetBytes)];
            writer.Write((uint)encoded.Sum(b => b.Length));
            writer.Write(0UL); // hash version
            for (int i = 0; i < names.Length; i++)
            {
                writer.Write(0UL); // name hash
            }

            foreach (byte[] bytes in encoded)
            {
                writer.Write((byte)((bytes.Length >> 8) & 0x7F));
                writer.Write((byte)(bytes.Length & 0xFF));
            }

            foreach (byte[] bytes in encoded)
            {
                writer.Write(bytes);
            }
        }

        writer.Write(entries.Length);
        Span<byte> buffer = stackalloc byte[32];
        foreach ((uint nameIndex, uint number, ulong id, ulong outer, ulong defaultClass) in entries)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[..4], nameIndex);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[4..8], number);
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[8..16], id);
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[16..24], outer);
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[24..32], defaultClass);
            writer.Write(buffer);
        }

        return stream.ToArray();
    }
}
