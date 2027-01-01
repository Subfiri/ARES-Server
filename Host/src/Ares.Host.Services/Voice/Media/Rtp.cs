using System.Buffers.Binary;

namespace Ares.Host.Services.Voice.Media;

/// <summary>RTP header reading and the rewrite that forwards one participant's audio on another's reserved stream.</summary>
internal static class Rtp
{
    private const int FixedHeaderLength = 12;

    /// <summary>Whether <paramref name="packet"/> is RTP or RTCP (version 2; first byte 128-191).</summary>
    internal static bool IsRtpOrRtcp(ReadOnlySpan<byte> packet) => packet.Length >= FixedHeaderLength && packet[0] is >= 128 and <= 191;

    /// <summary>Whether the RTP/RTCP packet is RTCP (multiplexed on the same port: packet types 192-223).</summary>
    internal static bool IsRtcp(ReadOnlySpan<byte> packet) => packet.Length >= FixedHeaderLength && packet[1] is >= 192 and <= 223;

    /// <summary>Length of the RTP header with its CSRC list and header extension; -1 when the packet is too short.</summary>
    internal static int HeaderLength(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < FixedHeaderLength)
        {
            return -1;
        }

        int length = FixedHeaderLength + (4 * (packet[0] & 0x0F));
        if ((packet[0] & 0x10) == 0)
        {
            return length <= packet.Length ? length : -1;
        }

        if (packet.Length < length + 4)
        {
            return -1;
        }

        length += 4 + (4 * BinaryPrimitives.ReadUInt16BigEndian(packet[(length + 2)..]));
        return length <= packet.Length ? length : -1;
    }

    /// <summary>
    /// The audio level (RFC 6464) of an RTP packet: the first one-byte header extension element carrying one byte, whose
    /// low 7 bits are the level in -dBov (0 loudest, 127 silence). Null without such an element.
    /// </summary>
    internal static int? AudioLevel(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < FixedHeaderLength)
        {
            return null;
        }

        int start = FixedHeaderLength + (4 * (packet[0] & 0x0F));
        if ((packet[0] & 0x10) == 0 || packet.Length < start + 4 || BinaryPrimitives.ReadUInt16BigEndian(packet[start..]) != 0xBEDE)
        {
            return null;
        }

        int end = Math.Min(packet.Length, start + 4 + (4 * BinaryPrimitives.ReadUInt16BigEndian(packet[(start + 2)..])));
        for (int offset = start + 4; offset < end;)
        {
            int id = packet[offset] >> 4;
            switch (id)
            {
                case 0:
                    offset++;
                    continue;
                case 15:
                    return null;
            }

            int length = (packet[offset] & 0x0F) + 1;
            if (length == 1 && offset + 1 < end)
            {
                return packet[offset + 1] & 0x7F;
            }

            offset += 1 + length;
        }

        return null;
    }

    /// <summary>The SSRC of an RTP packet.</summary>
    internal static uint Ssrc(ReadOnlySpan<byte> packet) => BinaryPrimitives.ReadUInt32BigEndian(packet[8..]);

    /// <summary>The sequence number of an RTP packet.</summary>
    internal static ushort Sequence(ReadOnlySpan<byte> packet) => BinaryPrimitives.ReadUInt16BigEndian(packet[2..]);

    /// <summary>The timestamp of an RTP packet.</summary>
    internal static uint Timestamp(ReadOnlySpan<byte> packet) => BinaryPrimitives.ReadUInt32BigEndian(packet[4..]);

    /// <summary>Payload length of an RTP packet without padding.</summary>
    internal static int PayloadLength(ReadOnlySpan<byte> packet)
    {
        int header = HeaderLength(packet);
        if (header < 0)
        {
            return 0;
        }

        int padding = (packet[0] & 0x20) != 0 && packet.Length > header ? packet[^1] : 0;
        return Math.Max(0, packet.Length - header - padding);
    }

    /// <summary>
    /// Copies the decrypted RTP packet <paramref name="packet"/> onto stream <paramref name="ssrc"/> with
    /// <paramref name="sequence"/> and <paramref name="timestamp"/>, naming <paramref name="contributor"/> as its only CSRC.
    /// Marker, payload type, header extension and payload are kept.
    /// </summary>
    internal static byte[] Rewrite(ReadOnlySpan<byte> packet, uint ssrc, ushort sequence, uint timestamp, uint contributor)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(packet.Length, FixedHeaderLength);
        int csrcLength = 4 * (packet[0] & 0x0F);
        ArgumentOutOfRangeException.ThrowIfLessThan(packet.Length, FixedHeaderLength + csrcLength);
        ReadOnlySpan<byte> rest = packet[(FixedHeaderLength + csrcLength)..];
        byte[] output = new byte[FixedHeaderLength + 4 + rest.Length];
        output[0] = (byte)((packet[0] & 0xF0) | 1);
        output[1] = packet[1];
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(2), sequence);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(4), timestamp);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(8), ssrc);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(12), contributor);
        rest.CopyTo(output.AsSpan(FixedHeaderLength + 4));
        return output;
    }
}
