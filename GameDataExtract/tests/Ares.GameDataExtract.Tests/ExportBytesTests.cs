using System.Buffers.Binary;
using Ares.GameDataExtract.Animations;

namespace Ares.GameDataExtract.Tests;

public sealed class ExportBytesTests
{
    [Fact]
    public void Typed_reads_return_little_endian_values_at_given_offsets()
    {
        byte[] data = new byte[15];
        data[0] = 0x7F;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(1, 2), 0x1234);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(3, 4), -123456);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(7, 4), 0xCAFEBABEu);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(11, 4), 3.5f);

        Assert.Equal(0x7F, ExportBytes.Byte(data, 0));
        Assert.Equal((ushort)0x1234, ExportBytes.UInt16(data, 1));
        Assert.Equal(-123456, ExportBytes.Int32(data, 3));
        Assert.Equal(0xCAFEBABEu, ExportBytes.UInt32(data, 7));
        Assert.Equal(3.5f, ExportBytes.Single(data, 11));
    }

    [Fact]
    public void Reads_outside_bounds_throw_invalid_data()
    {
        byte[] data = [1, 2, 3];

        Assert.Throws<InvalidDataException>(() => ExportBytes.Byte(data, -1));
        Assert.Throws<InvalidDataException>(() => ExportBytes.Byte(data, 3));
        Assert.Throws<InvalidDataException>(() => ExportBytes.UInt16(data, 2));
        Assert.Throws<InvalidDataException>(() => ExportBytes.Int32(data, 0));
        Assert.Throws<InvalidDataException>(() => ExportBytes.UInt32(data, 0));
        Assert.Throws<InvalidDataException>(() => ExportBytes.Single(data, 0));
    }

    [Fact]
    public void Bytes_round_trip_int_and_float_values()
    {
        byte[] intBytes = ExportBytes.Bytes(-987654);
        byte[] floatBytes = ExportBytes.Bytes(12.25f);

        Assert.Equal(-987654, ExportBytes.Int32(intBytes, 0));
        Assert.Equal(12.25f, ExportBytes.Single(floatBytes, 0));
    }

    [Fact]
    public void Find_respects_start_and_end_window()
    {
        byte[] data = [0, 1, 2, 3, 1, 2, 4];
        byte[] needle = [1, 2];

        Assert.Equal(1, ExportBytes.Find(data, needle));
        Assert.Equal(4, ExportBytes.Find(data, needle, start: 2));
        Assert.Equal(1, ExportBytes.Find(data, needle, start: 0, end: 4));
        Assert.Equal(-1, ExportBytes.Find(data, needle, start: 2, end: 5));
        Assert.Equal(-1, ExportBytes.Find(data, needle, start: -1, end: 7));
        Assert.Equal(-1, ExportBytes.Find(data, needle, start: 8, end: 10));
        Assert.Equal(-1, ExportBytes.Find(data, [200, 201]));
    }
}
