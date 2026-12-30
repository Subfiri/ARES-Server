using System.Security.Cryptography;
using Ares.Common.Ipfs;

namespace Ares.Common.Tests;

/// <summary>Deterministic unit tests for <see cref="RawCid"/> encoding, decoding, and canonical base32 validation.</summary>
public sealed class RawCidTests
{
    [Fact]
    public void Of_encode_and_decode_round_trip_for_empty_and_non_empty_payloads()
    {
        byte[][] payloads = [[], "hello world"u8.ToArray(), "pak-key = 0x00\n"u8.ToArray()];

        foreach (byte[] payload in payloads)
        {
            byte[] cid = RawCid.Of(payload);
            Assert.Equal(RawCid.DigestOffset + 32, cid.Length);
            Assert.Equal([0x01, 0x55, 0x12, 0x20], cid[..RawCid.DigestOffset]);
            Assert.Equal(SHA256.HashData(payload), cid[RawCid.DigestOffset..]);

            string encoded = RawCid.Encode(cid);
            Assert.StartsWith("bafkrei", encoded, StringComparison.Ordinal);
            Assert.DoesNotContain('=', encoded);
            Assert.Equal(encoded, encoded.ToLowerInvariant());

            byte[]? decoded = RawCid.Decode(encoded);
            Assert.NotNull(decoded);
            Assert.Equal(cid, decoded);
        }
    }

    [Fact]
    public void Decode_rejects_invalid_prefix_alphabet_headers_and_lengths()
    {
        byte[] valid = RawCid.Of("data"u8);
        string encoded = RawCid.Encode(valid);

        Assert.Null(RawCid.Decode(""));
        Assert.Null(RawCid.Decode("b"));
        Assert.Null(RawCid.Decode("z" + encoded[1..]));
        Assert.Null(RawCid.Decode("B" + encoded[1..]));
        Assert.Null(RawCid.Decode(encoded.ToUpperInvariant()));
        Assert.Null(RawCid.Decode(encoded + "="));
        Assert.Null(RawCid.Decode(encoded[..^1]));
        Assert.Null(RawCid.Decode(encoded + "aa"));

        // Invalid base32 characters ('0', '1', '8', '9').
        foreach (char bad in (char[])['0', '1', '8', '9'])
        {
            Assert.Null(RawCid.Decode(string.Concat(encoded.AsSpan(0, 10), [bad], encoded.AsSpan(11))));
        }

        // Wrong CID version, codec, multihash code, and digest length.
        byte[][] badHeaders =
        [
            [0x00, .. valid[1..]],
            [0x01, 0x70, .. valid[2..]],
            [0x01, 0x55, 0x13, .. valid[3..]],
            [0x01, 0x55, 0x12, 0x1f, .. valid[4..]],
        ];
        foreach (byte[] badHeader in badHeaders)
        {
            Assert.Null(RawCid.Decode(RawCid.Encode(badHeader)));
        }
    }

    [Fact]
    public void Decode_rejects_non_canonical_trailing_padding_bits()
    {
        byte[] valid = RawCid.Of("canonical"u8);
        string encoded = RawCid.Encode(valid);

        // 36 bytes = 288 bits -> 58 base32 chars = 290 bits (2 trailing padding bits must be 0).
        const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";
        int lastValue = Alphabet.IndexOf(encoded[^1], StringComparison.Ordinal);
        Assert.Equal(0, lastValue & 0b11);

        char nonCanonicalLast = Alphabet[lastValue | 0b01];
        string nonCanonical = encoded[..^1] + nonCanonicalLast;
        Assert.Null(RawCid.Decode(nonCanonical));
    }
}
