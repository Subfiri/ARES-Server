using Ares.Structs.Backend.Telemetry;

namespace Ares.Structs.Tests.Backend;

public sealed class ProtobufReaderTests
{
    [Fact]
    public void Empty_message_produces_no_fields()
    {
        Assert.Empty(ProtobufReader.ReadFields(ReadOnlyMemory<byte>.Empty));
    }

    [Fact]
    public void Reads_varint_fixed64_length_delimited_and_fixed32_fields()
    {
        byte[] payload =
        [
            0x08, 0x96, 0x01,                                           // field 1, varint 150
            0x11, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08,       // field 2, fixed64
            0x1A, 0x03, 0x61, 0x62, 0x63,                               // field 3, length-delimited "abc"
            0x25, 0x10, 0x20, 0x30, 0x40,                               // field 4, fixed32
        ];

        IReadOnlyList<ProtobufField> fields = ProtobufReader.ReadFields(payload);

        Assert.Equal(4, fields.Count);

        Assert.Equal(1, fields[0].Number);
        Assert.Equal(0, fields[0].WireType);
        Assert.Equal(150UL, fields[0].Varint);
        Assert.True(fields[0].Bytes.IsEmpty);

        Assert.Equal(2, fields[1].Number);
        Assert.Equal(1, fields[1].WireType);
        Assert.Equal([0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08], fields[1].Bytes.ToArray());

        Assert.Equal(3, fields[2].Number);
        Assert.Equal(2, fields[2].WireType);
        Assert.Equal("abc"u8.ToArray(), fields[2].Bytes.ToArray());

        Assert.Equal(4, fields[3].Number);
        Assert.Equal(5, fields[3].WireType);
        Assert.Equal([0x10, 0x20, 0x30, 0x40], fields[3].Bytes.ToArray());
    }

    [Fact]
    public void Reads_zero_length_delimited_field()
    {
        byte[] payload = [0x12, 0x00];

        IReadOnlyList<ProtobufField> fields = ProtobufReader.ReadFields(payload);

        ProtobufField field = Assert.Single(fields);
        Assert.Equal(2, field.Number);
        Assert.Equal(2, field.WireType);
        Assert.Empty(field.Bytes.ToArray());
    }

    [Fact]
    public void Rejects_zero_field_number()
    {
        Assert.Throws<InvalidDataException>(() => ProtobufReader.ReadFields(new byte[] { 0x00, 0x01 }));
    }

    [Theory]
    [InlineData(new byte[] { 0x0B })]                               // wire type 3 (start group)
    [InlineData(new byte[] { 0x0C })]                               // wire type 4 (end group)
    [InlineData(new byte[] { 0x0E })]                               // wire type 6
    [InlineData(new byte[] { 0x0F })]                               // wire type 7
    public void Rejects_unsupported_wire_types(byte[] payload)
    {
        Assert.Throws<InvalidDataException>(() => ProtobufReader.ReadFields(payload));
    }

    [Theory]
    [InlineData(new byte[] { 0x08 })]                               // missing varint value
    [InlineData(new byte[] { 0x08, 0x80 })]                         // truncated varint
    [InlineData(new byte[] { 0x09, 0x01, 0x02, 0x03 })]             // truncated fixed64
    [InlineData(new byte[] { 0x0D, 0x01, 0x02 })]                   // truncated fixed32
    [InlineData(new byte[] { 0x12, 0x05, 0x01, 0x02 })]             // truncated length-delimited
    public void Rejects_truncated_fields(byte[] payload)
    {
        Assert.Throws<InvalidDataException>(() => ProtobufReader.ReadFields(payload));
    }

    [Fact]
    public void Rejects_oversized_varint()
    {
        byte[] payload = [0x08, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x01];

        Assert.Throws<InvalidDataException>(() => ProtobufReader.ReadFields(payload));
    }

    [Fact]
    public void Rejects_more_than_maximum_fields()
    {
        byte[] payload = new byte[(ProtobufReader.MaximumFields + 1) * 2];
        for (int i = 0; i < payload.Length; i += 2)
        {
            payload[i] = 0x08;
            payload[i + 1] = 0x01;
        }

        Assert.Throws<InvalidDataException>(() => ProtobufReader.ReadFields(payload));
    }
}
