using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Structs.Tests.Net;

public sealed class SerializationEdgeTests
{
    [Fact]
    public void Unique_net_id_padded_encoded_round_trips_and_validates_flags()
    {
        UniqueNetId oddHex = new(1, "abc", "", Encoded: true, Padded: true);
        BitWriter writer = new();
        oddHex.Write(writer);
        BitReader reader = new(writer.ToArray(), writer.Length);
        Assert.Equal(oddHex, UniqueNetId.Read(reader));
        Assert.Equal(0, reader.Remaining);

        // Single zero nibble stays "0" after stripping padding.
        UniqueNetId zeroNibble = new(1, "0", "", Encoded: true, Padded: true);
        writer = new BitWriter();
        zeroNibble.Write(writer);
        Assert.Equal(zeroNibble, UniqueNetId.Read(new BitReader(writer.ToArray(), writer.Length)));

        // Padded without encoded is rejected on write and read.
        Assert.Throws<InvalidPacketException>(() => new UniqueNetId(1, "abc", "", Encoded: false, Padded: true).Write(new BitWriter()));
        Assert.Throws<InvalidPacketException>(() => UniqueNetId.Read(new BitReader([0x04])));

        // Empty flag with unexpected extra bits is rejected.
        Assert.Throws<InvalidPacketException>(() => UniqueNetId.Read(new BitReader([0x02])));

        // Encoded with size 0 is rejected.
        // ReSharper disable once UseUtf8StringLiteral
        Assert.Throws<InvalidPacketException>(() => UniqueNetId.Read(new BitReader([0x09, 0x00])));

        // Padded encoded whose leading nibble is non-zero is rejected.
        Assert.Throws<InvalidPacketException>(() => UniqueNetId.Read(new BitReader([0x0D, 0x01, 0x1A])));

        // Unencoded empty string body is rejected.
        BitWriter emptyStr = new();
        emptyStr.WriteByte(0x08);
        emptyStr.WriteString("");
        Assert.Throws<InvalidPacketException>(() => UniqueNetId.Read(new BitReader(emptyStr.ToArray(), emptyStr.Length)));
    }

    [Fact]
    public void Quantized_vector_handles_large_double_and_unscaled_integer_fallbacks()
    {
        // |x * scale| >= 2^62 triggers full-double path (header: ScaledFlag | 0).
        Vector3D huge = new(1e61, -2.5, 3.0);
        BitWriter writer = new();
        QuantizedVector.Write(writer, huge, QuantizedVector.Hundredths);
        Assert.Equal(7 + (3 * 64), writer.Length);
        BitReader reader = new(writer.ToArray(), writer.Length);
        Assert.Equal(huge, QuantizedVector.Read(reader, QuantizedVector.Hundredths));
        Assert.Equal(0, reader.Remaining);

        // Min(|component|) >= 2^52 with |component * scale| < 2^62 uses unscaled integer path.
        const double Big = 1L << 53;
        Vector3D unscaled = new(Big, -Big, Big + 2);
        writer = new BitWriter();
        QuantizedVector.Write(writer, unscaled, QuantizedVector.Hundredths);
        reader = new BitReader(writer.ToArray(), writer.Length);
        Assert.Equal(unscaled, QuantizedVector.Read(reader, QuantizedVector.Hundredths));
        Assert.Equal(0, reader.Remaining);

        // Non-finite decoded double in full-double path is rejected.
        writer = new BitWriter();
        writer.WriteBounded(1U << 6, 128);
        writer.WriteBits(BitConverter.DoubleToUInt64Bits(double.PositiveInfinity), 64);
        writer.WriteBits(0, 64);
        writer.WriteBits(0, 64);
        Assert.Throws<InvalidPacketException>(() => QuantizedVector.Read(new BitReader(writer.ToArray(), writer.Length), QuantizedVector.Whole));

        // Scale out of range.
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantizedVector.Write(new BitWriter(), default, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantizedVector.Write(new BitWriter(), default, short.MaxValue + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuantizedVector.Read(new BitReader([0]), 0));
    }

    [Fact]
    public void Packet_termination_computes_exact_bit_lengths_and_rejects_empty_or_zero_tail()
    {
        Assert.Equal(0, PacketTermination.DataBits([0x01]));
        Assert.Equal(7, PacketTermination.DataBits([0x80]));
        Assert.Equal(8 + 3, PacketTermination.DataBits([0x00, 0x08]));
        Assert.Throws<InvalidPacketException>(() => PacketTermination.DataBits([]));
        Assert.Throws<InvalidPacketException>(() => PacketTermination.DataBits([0x01, 0x00]));
    }

    [Fact]
    public void Prediction_key_round_trips_and_rejects_non_positive_valid_numbers()
    {
        foreach (PredictionKey key in (PredictionKey[])[PredictionKey.None, new PredictionKey(0, true), new PredictionKey(1), new PredictionKey(short.MaxValue, true)])
        {
            BitWriter writer = new();
            key.Write(writer);
            BitReader reader = new(writer.ToArray(), writer.Length);
            Assert.Equal(key, PredictionKey.Read(reader));
            Assert.Equal(0, reader.Remaining);
        }

        // Valid bit set with 0 or negative 16-bit number must fail on read.
        foreach (ushort invalid in (ushort[])[0, 0x8000, 0xFFFF])
        {
            BitWriter writer = new();
            writer.WriteBit(true);
            writer.WriteBit(false);
            writer.WriteBits(invalid, 16);
            Assert.Throws<InvalidPacketException>(() => PredictionKey.Read(new BitReader(writer.ToArray(), writer.Length)));
        }
    }
}
