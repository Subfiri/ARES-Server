using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Session;

namespace Ares.Structs.Tests.Net;

public sealed class HandshakeTests
{
    private static StatelessPrefix ValidPrefix(bool restart = false, byte packetType = (byte)HandshakeType.Challenge) =>
        new(SessionId: 2, ClientId: 5, Restart: restart, MinimumVersion: 3, CurrentVersion: 4, PacketType: packetType, SentCount: 7, NetworkVersion: 0x12345678u);

    [Fact]
    public void StatelessPrefix_round_trips_all_fields()
    {
        StatelessPrefix original = ValidPrefix();

        BitWriter writer = new();
        original.Write(writer);
        Assert.Equal(StatelessPrefix.BitLength, writer.Length);

        BitReader reader = new(writer.ToArray(), writer.Length);
        StatelessPrefix read = StatelessPrefix.Read(reader);

        Assert.Equal(0, reader.Remaining);
        Assert.Equal(original, read);
    }

    [Theory]
    [InlineData(2, 4)]
    [InlineData(5, 4)]
    [InlineData(3, 3)]
    public void StatelessPrefix_rejects_unsupported_versions(byte minimum, byte current)
    {
        StatelessPrefix prefix = new(0, 0, false, minimum, current, 0, 0, 0);

        Assert.Throws<InvalidPacketException>(() => prefix.Write(new BitWriter()));
    }

    [Fact]
    public void StatelessPrefix_read_rejects_clear_stateless_bit()
    {
        BitWriter writer = new();
        writer.WriteBits(0u, 2);
        writer.WriteBits(0u, 3);
        writer.WriteBit(false); // not stateless
        BitReader reader = new(writer.ToArray(), writer.Length);

        Assert.Throws<InvalidPacketException>(() => StatelessPrefix.Read(reader));
    }

    [Fact]
    public void HandshakePacket_round_trips_valid_packet()
    {
        byte[] cookie = [.. Enumerable.Range(0, HandshakePacket.CookieLength).Select(i => (byte)(i + 1))];
        byte[] padding = [0xAA, 0xBB, 0xCC, 0xDD, 0x11, 0x22, 0x33, 0x44];
        HandshakePacket original = new(ValidPrefix(), NetworkFeatures: 0x00A5, SecretId: 1, Timestamp: 12345.5, Cookie: cookie, Padding: padding);

        byte[] encoded = original.Encode();
        HandshakePacket decoded = HandshakePacket.Decode(encoded);

        Assert.Equal(original.Prefix, decoded.Prefix);
        Assert.Equal(original.NetworkFeatures, decoded.NetworkFeatures);
        Assert.Equal(original.SecretId, decoded.SecretId);
        Assert.Equal(original.Timestamp, decoded.Timestamp);
        Assert.Equal(original.Cookie, decoded.Cookie);
        Assert.Equal(original.Padding, decoded.Padding);
    }

    [Fact]
    public void HandshakePacket_encode_rejects_invalid_variants_and_fields()
    {
        byte[] cookie = new byte[HandshakePacket.CookieLength];
        byte[] padding = new byte[8];

        Assert.Throws<InvalidPacketException>(() => new HandshakePacket(ValidPrefix(restart: true), 0, 0, 1.0, cookie, padding).Encode());
        Assert.Throws<InvalidPacketException>(() => new HandshakePacket(ValidPrefix(packetType: 4), 0, 0, 1.0, cookie, padding).Encode());
        Assert.Throws<InvalidPacketException>(() => new HandshakePacket(ValidPrefix(), 0, 0, 1.0, new byte[19], padding).Encode());
        Assert.Throws<InvalidPacketException>(() => new HandshakePacket(ValidPrefix(), 0, 0, 1.0, cookie, new byte[7]).Encode());
        Assert.Throws<InvalidPacketException>(() => new HandshakePacket(ValidPrefix(), 0, 0, 1.0, cookie, new byte[17]).Encode());
        Assert.Throws<InvalidPacketException>(() => new HandshakePacket(ValidPrefix(), 0, 2, 1.0, cookie, padding).Encode());
        Assert.Throws<InvalidPacketException>(() => new HandshakePacket(ValidPrefix(), 0, 0, double.NaN, cookie, padding).Encode());
    }

    [Theory]
    [InlineData(47)]
    [InlineData(57)]
    public void HandshakePacket_decode_rejects_invalid_length(int length)
    {
        Assert.Throws<InvalidPacketException>(() => HandshakePacket.Decode(new byte[length]));
    }
}
