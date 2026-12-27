using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Session;

namespace Ares.Structs.Tests.Net;

public sealed class PacketNotifyTests
{
    [Theory]
    [InlineData(10, 5, 5)]
    [InlineData(5, 10, -5)]
    [InlineData(0, PacketSequence.Mask, 1)]
    [InlineData(PacketSequence.Mask, 0, -1)]
    [InlineData(8191, 0, 8191)]
    [InlineData(8192, 0, -8192)]
    public void Delta_wraps_across_fourteen_bit_boundary(int newer, int older, int expected)
    {
        Assert.Equal(expected, PacketSequence.Delta(newer, older));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(PacketSequence.Count)]
    public void Check_rejects_out_of_range_sequence(int sequence)
    {
        Assert.Throws<InvalidPacketException>(() => PacketSequence.Check(sequence));
    }

    [Fact]
    public void SequenceSeeds_masks_first_two_little_endian_words()
    {
        byte[] cookie = new byte[HandshakePacket.CookieLength];
        cookie[0] = 0xFF;
        cookie[1] = 0xFF; // 0xFFFF & 0x3FFF = 0x3FFF (16383)
        cookie[2] = 0x34;
        cookie[3] = 0x12; // 0x1234

        SequenceSeeds seeds = SequenceSeeds.FromCookie(cookie);

        Assert.Equal(PacketSequence.Mask, seeds.ServerPacket);
        Assert.Equal(0x1234, seeds.ClientPacket);
    }

    [Fact]
    public void SequenceSeeds_rejects_wrong_cookie_length()
    {
        Assert.Throws<InvalidPacketException>(() => SequenceSeeds.FromCookie(new byte[19]));
    }

    [Fact]
    public void NotificationHeader_round_trips_sequences_and_history()
    {
        NotificationHeader original = new(1234, 4321, [0x01020304u, 0xAABBCCDDu, 0xFFFFFFFFu]);

        BitWriter writer = new();
        original.Write(writer);
        BitReader reader = new(writer.ToArray(), writer.Length);
        NotificationHeader read = NotificationHeader.Read(reader);

        Assert.Equal(0, reader.Remaining);
        Assert.Equal(original.Sequence, read.Sequence);
        Assert.Equal(original.Acknowledged, read.Acknowledged);
        Assert.Equal(original.History, read.History);
    }

    [Fact]
    public void NotificationHeader_write_rejects_invalid_history_count()
    {
        NotificationHeader empty = new(1, 1, []);
        NotificationHeader tooLong = new(1, 1, new uint[NotificationHeader.MaxHistoryWords + 1]);

        Assert.Throws<InvalidPacketException>(() => empty.Write(new BitWriter()));
        Assert.Throws<InvalidPacketException>(() => tooLong.Write(new BitWriter()));
    }

    [Fact]
    public void NotificationHeader_read_rejects_count_above_max()
    {
        BitWriter writer = new();
        // Low 4 bits = 8 => count = 9 (> MaxHistoryWords = 8).
        writer.WriteBits(8u, 32);
        BitReader reader = new(writer.ToArray(), writer.Length);

        Assert.Throws<InvalidPacketException>(() => NotificationHeader.Read(reader));
    }
}
