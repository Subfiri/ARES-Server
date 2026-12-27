using System.Buffers.Binary;
using System.Text;
using Ares.GameDataExtract.Archives;

namespace Ares.GameDataExtract.Tests;

public sealed class ByteReaderTests
{
    [Fact]
    public void Primitive_reads_follow_little_endian_order_and_advance_position()
    {
        byte[] data = new byte[1 + 4 + 4 + 8 + 2];
        data[0] = 0xAB;
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(1, 4), -42);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(5, 4), 0xDEADBEEFu);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(9, 8), 0x0102030405060708UL);
        data[17] = 0x11;
        data[18] = 0x22;

        ByteReader reader = new(data);

        Assert.Equal(0, reader.Position);
        Assert.Equal(data.Length, reader.Remaining);
        Assert.Equal(0xAB, reader.ReadByte());
        Assert.Equal(-42, reader.ReadInt32());
        Assert.Equal(0xDEADBEEFu, reader.ReadUInt32());
        Assert.Equal(0x0102030405060708UL, reader.ReadUInt64());
        Assert.Equal(new byte[] { 0x11, 0x22 }, reader.ReadBytes(2).ToArray());
        Assert.Equal(data.Length, reader.Position);
        Assert.Equal(0, reader.Remaining);
    }

    [Fact]
    public void Skip_advances_position_and_rejects_negative_or_out_of_bounds_counts()
    {
        byte[] data = [1, 2, 3, 4];
        ByteReader reader = new(data, position: 1);

        Assert.Equal(3, reader.Remaining);
        reader.Skip(2);
        Assert.Equal(3, reader.Position);
        Assert.Equal(4, reader.ReadByte());

        Assert.Throws<InvalidDataException>(() =>
        {
            ByteReader r = new(data);
            r.ReadBytes(-1);
        });
        Assert.Throws<InvalidDataException>(() =>
        {
            ByteReader r = new(data);
            r.Skip(5);
        });
    }

    [Fact]
    public void ReadCount_accepts_bounds_and_rejects_outside_range()
    {
        byte[] data = new byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0, 4), 0);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4, 4), 5);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8, 4), -1);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(12, 4), 6);

        ByteReader reader = new(data);

        Assert.Equal(0, reader.ReadCount(5));
        Assert.Equal(5, reader.ReadCount(5));
        Assert.Throws<InvalidDataException>(() =>
        {
            ByteReader r = new(data, position: 8);
            r.ReadCount(5);
        });
        Assert.Throws<InvalidDataException>(() =>
        {
            ByteReader r = new(data, position: 12);
            r.ReadCount(5);
        });
    }

    [Fact]
    public void ReadString_handles_utf8_utf16_and_empty_strings()
    {
        byte[] utf8 = [.. "hello\0"u8];
        byte[] utf16 = Encoding.Unicode.GetBytes("hi!\0");
        byte[] data = new byte[4 + utf8.Length + 4 + utf16.Length + 4];
        int offset = 0;

        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset, 4), utf8.Length);
        offset += 4;
        utf8.CopyTo(data.AsSpan(offset));
        offset += utf8.Length;

        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset, 4), -(utf16.Length / 2));
        offset += 4;
        utf16.CopyTo(data.AsSpan(offset));
        offset += utf16.Length;

        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset, 4), 0);

        ByteReader reader = new(data);

        Assert.Equal("hello", reader.ReadString());
        Assert.Equal("hi!", reader.ReadString());
        Assert.Equal("", reader.ReadString());
        Assert.Equal(0, reader.Remaining);
    }

    [Theory]
    [InlineData(65537)]
    [InlineData(-65537)]
    public void ReadString_rejects_excessive_lengths(int length)
    {
        byte[] data = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(data, length);

        Assert.Throws<InvalidDataException>(() =>
        {
            ByteReader reader = new(data);
            reader.ReadString();
        });
    }
}
