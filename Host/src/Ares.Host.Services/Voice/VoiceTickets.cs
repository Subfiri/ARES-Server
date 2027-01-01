using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Ares.Host.Services.Voice;

/// <summary>A voice room participant token: which room it opens and for whom.</summary>
/// <param name="RoomId">Room name.</param>
/// <param name="UserId">The player's user id.</param>
/// <param name="Issued">When it was issued.</param>
internal sealed record VoiceTicket(string RoomId, long UserId, DateTimeOffset Issued);

/// <summary>The participant tokens Host issued with voice credentials, valid for six hours.</summary>
public sealed class VoiceTickets(TimeProvider time)
{
    /// <summary>How long a token opens its room.</summary>
    private static readonly TimeSpan s_lifetime = TimeSpan.FromHours(6);

    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));
    private readonly ConcurrentDictionary<string, VoiceTicket> _tickets = new(StringComparer.Ordinal);

    /// <summary>Issues a fresh random token for <paramref name="userId"/> in <paramref name="roomId"/>.</summary>
    public string Issue(string roomId, long userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        DateTimeOffset now = _time.GetUtcNow();
        foreach (KeyValuePair<string, VoiceTicket> old in _tickets.Where(entry => now - entry.Value.Issued > s_lifetime))
        {
            _ = _tickets.TryRemove(old);
        }

        string token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        _tickets[token] = new VoiceTicket(roomId, userId, now);
        return token;
    }

    /// <summary>The ticket of <paramref name="token"/> while it is valid.</summary>
    internal VoiceTicket? Find(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !_tickets.TryGetValue(token, out VoiceTicket? ticket))
        {
            return null;
        }

        TimeSpan age = _time.GetUtcNow() - ticket.Issued;
        if (age > s_lifetime)
        {
            _ = _tickets.TryRemove(new KeyValuePair<string, VoiceTicket>(token, ticket));
            return null;
        }

        return age >= TimeSpan.Zero ? ticket : null;
    }
}
