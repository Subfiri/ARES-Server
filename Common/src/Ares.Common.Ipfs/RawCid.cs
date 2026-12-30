namespace Ares.Common.Ipfs;

/// <summary>
/// Raw CIDv1 addresses (<c>bafkrei…</c>): multibase base32, CID version 1, codec raw, multihash sha2-256. Such a CID is
/// the SHA-256 of a single file's bytes, so a download is checked by hashing it.
/// </summary>
public static class RawCid
{
    /// <summary>Where the 32-byte SHA-256 digest starts in the binary CID.</summary>
    public const int DigestOffset = 4;

    private const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";

    /// <summary>The binary CID (version, codec, multihash), or null when <paramref name="text"/> is not a raw CIDv1.</summary>
    public static byte[]? Decode(string text)
    {
        if (text.Length < 2 || text[0] != 'b')
        {
            return null;
        }

        List<byte> bytes = [];
        int buffer = 0;
        int bits = 0;
        foreach (char c in text.AsSpan(1))
        {
            int value = Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (value < 0)
            {
                return null;
            }

            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits < 8)
            {
                continue;
            }

            bits -= 8;
            bytes.Add((byte)(buffer >> bits));
            buffer &= (1 << bits) - 1;
        }

        // Version 1, codec raw (0x55), multihash sha2-256 (0x12) of 32 bytes, and canonical zero trailing padding bits.
        return bits < 5 && buffer == 0 && bytes is [0x01, 0x55, 0x12, 0x20, ..] && bytes.Count == DigestOffset + 32 ? [.. bytes] : null;
    }

    /// <summary>The text form of a binary CID (multibase base32, lower case, no padding).</summary>
    public static string Encode(byte[] cid)
    {
        System.Text.StringBuilder text = new("b");
        int buffer = 0;
        int bits = 0;
        foreach (byte value in cid)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                text.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }

        if (bits > 0)
        {
            text.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return text.ToString();
    }

    /// <summary>The binary raw CIDv1 of <paramref name="content"/>.</summary>
    public static byte[] Of(ReadOnlySpan<byte> content)
    {
        return [0x01, 0x55, 0x12, 0x20, .. System.Security.Cryptography.SHA256.HashData(content)];
    }
}
