using System.Security.Cryptography;
using System.Text;
using Ares.Host.Services.Persistence;

namespace Ares.Host.Services.Accounts;

/// <summary>Operator-managed one-time registration invites. Only the SHA-256 hash of each code is stored.</summary>
public sealed class InviteDirectory(HostDatabase database, TimeProvider time)
{
    /// <summary>Creates a fresh one-time invite code and returns its identifier and plaintext code (shown once).</summary>
    public (string Id, string Code) Create()
    {
        string raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        string code = $"{raw[..4]}-{raw[4..8]}-{raw[8..12]}-{raw[12..]}";
        string hash = HashCode(code);
        long now = time.GetUtcNow().ToUnixTimeSeconds();
        for (int attempt = 0; attempt < 5; attempt++)
        {
            string id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
            if (database.InsertInvite(new InviteRecord(id, hash, now)))
            {
                return (id, code);
            }
        }

        throw new InvalidOperationException("Failed to generate a unique invite identifier");
    }

    /// <summary>Lists all unused invites, oldest first.</summary>
    public IReadOnlyList<InviteSummary> List() =>
        [.. database.ListInvites().Select(invite => new InviteSummary(invite.Id, invite.CreatedAt))];

    /// <summary>Revokes an unused invite by its short id or by its plaintext code.</summary>
    public bool Revoke(string idOrCode)
    {
        if (string.IsNullOrWhiteSpace(idOrCode))
        {
            return false;
        }

        string trimmed = idOrCode.Trim();
        if (database.DeleteInvite(trimmed.ToLowerInvariant()))
        {
            return true;
        }

        return database.ConsumeInviteByHash(HashCode(trimmed)) is not null;
    }

    /// <summary>Returns the SHA-256 hash of a normalized invite code, or null when the input is blank or too long.</summary>
    internal static string? TryHashCode(string? code) =>
        Normalize(code) is { } normalized ? Sha256Hex(normalized) : null;

    private static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        string trimmed = code.Trim();
        return trimmed.Length > 128 ? null : trimmed.ToUpperInvariant();
    }

    private static string HashCode(string code) => Sha256Hex(code.Trim().ToUpperInvariant());

    private static string Sha256Hex(string normalized) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
}
