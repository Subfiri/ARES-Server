using System.Net;
using System.Net.Sockets;

namespace Ares.Host.Services.Accounts;

/// <summary>
/// Per-address exponential backoff throttle for self-registration, like a phone PIN lockout. Each counted attempt
/// doubles the wait (<c>1 s</c>, <c>2 s</c>, <c>4 s</c>, ...) up to <c>24 hours</c>. The counter resets after
/// <c>24 hours</c> without a counted attempt, measured from the end of the last wait. Checking and starting the wait
/// happen atomically under a lock before querying the database.
/// </summary>
public sealed class RegistrationRateLimiter(
    TimeProvider time,
    int maxTrackedAddresses = RegistrationRateLimiter.DefaultMaximumTrackedAddresses)
{
    // How many addresses are kept in memory.
    private const int DefaultMaximumTrackedAddresses = 4096;

    // The wait after the first counted attempt.
    private static readonly TimeSpan s_initialWait = TimeSpan.FromSeconds(1);

    // The longest wait, and the quiet time after a wait that resets the counter.
    private static readonly TimeSpan s_maximumWait = TimeSpan.FromHours(24);

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();
    private readonly int _maxTrackedAddresses = maxTrackedAddresses > 0
        ? maxTrackedAddresses
        : throw new ArgumentOutOfRangeException(nameof(maxTrackedAddresses), "Maximum tracked addresses must be positive.");
    private long _nextToken;

    /// <summary>
    /// Atomically checks whether <paramref name="address"/> is currently waiting and, if not, starts the next backoff
    /// wait before the database is queried.
    /// </summary>
    public bool TryAcquire(string? address, out long retryAfterSeconds, out WaitReservation reservation)
    {
        DateTimeOffset now = time.GetUtcNow();
        string key = NormalizeAddress(address);
        lock (_lock)
        {
            if (_entries.TryGetValue(key, out Entry existing))
            {
                if (now < existing.WaitUntil)
                {
                    retryAfterSeconds = Math.Max(1L, (long)Math.Ceiling((existing.WaitUntil - now).TotalSeconds));
                    reservation = default;
                    return false;
                }

                if (now >= existing.WaitUntil + s_maximumWait)
                {
                    existing = default;
                    _entries.Remove(key);
                }
            }
            else if (_entries.Count >= _maxTrackedAddresses)
            {
                EvictOne(now);
            }

            int nextCount = existing.Count == int.MaxValue ? int.MaxValue : existing.Count + 1;
            TimeSpan wait = WaitDuration(nextCount);
            long token = ++_nextToken;
            Entry updated = new(nextCount, now + wait, token);
            _entries[key] = updated;
            retryAfterSeconds = 0;
            reservation = new WaitReservation(key, token, existing.Token != 0, existing);
            return true;
        }
    }

    /// <summary>Rolls back a wait reserved by <see cref="TryAcquire"/> when an invite-mode sign-up succeeds.</summary>
    public void Release(WaitReservation reservation)
    {
        if (reservation.Token == 0)
        {
            return;
        }

        lock (_lock)
        {
            if (!_entries.TryGetValue(reservation.Key, out Entry current) || current.Token != reservation.Token)
            {
                return;
            }

            if (reservation.HadPrevious)
            {
                _entries[reservation.Key] = reservation.Previous;
            }
            else
            {
                _entries.Remove(reservation.Key);
            }
        }
    }

    /// <summary>Computes the wait duration for the given 1-based attempt count.</summary>
    public static TimeSpan WaitDuration(int attemptCount)
    {
        if (attemptCount <= 1)
        {
            return s_initialWait;
        }

        int shift = Math.Min(attemptCount - 1, 30);
        double seconds = s_initialWait.TotalSeconds * (1L << shift);
        return seconds >= s_maximumWait.TotalSeconds ? s_maximumWait : TimeSpan.FromSeconds(seconds);
    }

    /// <summary>
    /// Normalizes a client address for throttling: IPv4-mapped IPv6 addresses become IPv4, and IPv6 addresses are
    /// truncated to their <c>/64</c> prefix.
    /// </summary>
    public static string NormalizeAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return "unknown";
        }

        string trimmed = address.Trim();
        if (!IPAddress.TryParse(trimmed, out IPAddress? ip))
        {
            return trimmed;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            return ip.MapToIPv4().ToString();
        }

        if (ip.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return ip.ToString();
        }

        Span<byte> bytes = stackalloc byte[16];
        ip.TryWriteBytes(bytes, out _);
        bytes[8..].Clear();
        return $"{new IPAddress(bytes)}/64";
    }

    private void EvictOne(DateTimeOffset now)
    {
        List<string> expired = [];
        string? earliestKey = null;
        DateTimeOffset earliestWaitUntil = DateTimeOffset.MaxValue;

        foreach ((string key, Entry entry) in _entries)
        {
            if (now >= entry.WaitUntil + s_maximumWait)
            {
                expired.Add(key);
            }
            else if (entry.WaitUntil < earliestWaitUntil)
            {
                earliestWaitUntil = entry.WaitUntil;
                earliestKey = key;
            }
        }

        if (expired.Count > 0)
        {
            foreach (string key in expired)
            {
                _entries.Remove(key);
            }

            return;
        }

        if (earliestKey is not null)
        {
            _entries.Remove(earliestKey);
        }
    }

    /// <summary>Opaque token returned by <see cref="TryAcquire"/> so a wait can be rolled back if needed.</summary>
    public readonly record struct WaitReservation(string Key, long Token, bool HadPrevious, Entry Previous);

    /// <summary>Internal per-address throttle state.</summary>
    public readonly record struct Entry(int Count, DateTimeOffset WaitUntil, long Token);
}
