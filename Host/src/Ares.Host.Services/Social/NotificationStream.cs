using System.Globalization;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Services.Social;

/// <summary>
/// One player's ordered notification stream, long-polled by the client. It has its own lock, so any service can
/// publish to any player without that player's <see cref="BackendGate"/>. A player counts as online while a poll
/// waits and for <paramref name="offlineAfter"/> after the last sign of their game: the end of a poll or a heartbeat.
/// <paramref name="wentOffline"/> runs once that time has passed without a new sign.
/// </summary>
public sealed class NotificationStream(JsonEventLog log, TimeProvider time, TimeSpan offlineAfter, Action? wentOffline = null)
{
    /// <summary>Notifications kept for clients that poll late.</summary>
    private const int RetainedNotifications = 128;

    /// <summary>Longest wait of one notifications poll.</summary>
    private static readonly TimeSpan s_pollTimeout = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private readonly List<Notification> _notifications = [];

    // The time in milliseconds the stream began at, then one more per notification. A game that keeps running while Host restarts goes
    // on polling from the id it saw last, so the ids of the new stream must be higher than all of the one before.
    private long _sequence = time.GetUtcNow().ToUnixTimeMilliseconds();
    private long _gameStart;
    private TaskCompletionSource _published = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _polls;
    private DateTimeOffset? _lastSign;
    private bool _offlineReported;

    /// <summary>True while the player's game is running and reaches Host.</summary>
    public bool IsOnline
    {
        get
        {
            lock (_lock)
            {
                if (_polls > 0)
                {
                    return true;
                }

                if (_lastSign is not { } last)
                {
                    return false;
                }

                TimeSpan age = time.GetUtcNow() - last;
                return age >= TimeSpan.Zero && age < offlineAfter;
            }
        }
    }

    /// <summary>Appends <paramref name="payload"/> and wakes the waiting poll.</summary>
    public void Publish(NotificationPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        long sequence;
        TaskCompletionSource published;
        lock (_lock)
        {
            _sequence++;
            sequence = _sequence;
            _notifications.Add(new Notification(sequence.ToString(CultureInfo.InvariantCulture), payload.Name, payload));
            if (_notifications.Count > RetainedNotifications)
            {
                _notifications.RemoveRange(0, _notifications.Count - RetainedNotifications);
            }

            published = _published;
            _published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        log.Write(new JsonObject { ["local_notification_created"] = sequence, ["type"] = payload.Name });
        published.SetResult();
    }

    /// <summary>
    /// Marks where a game that starts now begins: it polls from the start (cursor 0) and must not receive what earlier
    /// games of the account were sent. A running game also signs in again every hour; it goes on from its own cursor and
    /// misses nothing.
    /// </summary>
    public void StartGame()
    {
        lock (_lock)
        {
            _gameStart = _sequence;
        }
    }

    /// <summary>
    /// <c>POST /v1/shared/heartbeat</c>: the player's game is running. It sends one every 10 seconds, also while it does not
    /// poll its notifications for a long time because it loads a map.
    /// </summary>
    public void Heartbeat()
    {
        lock (_lock)
        {
            SeenLocked();
        }

        ExpectNextSign();
    }

    /// <summary><c>POST /v1/shared/notifications</c>: waits up to <see cref="s_pollTimeout"/> for notifications after the cursor.</summary>
    public async Task<ServiceReply> PollAsync(NotificationsRequest request, CancellationToken cancellationToken)
    {
        string text = string.IsNullOrEmpty(request.FromNotificationId) ? "0" : request.FromNotificationId.Trim();
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long cursor))
        {
            return ServiceReply.Error(400, "invalid_notification_cursor");
        }

        lock (_lock)
        {
            _polls++;
            _offlineReported = false;
        }

        try
        {
            return await WaitAsync(cursor, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_lock)
            {
                _polls--;
                SeenLocked();
            }

            ExpectNextSign();
        }
    }

    private void SeenLocked()
    {
        _lastSign = time.GetUtcNow();
        _offlineReported = false;
    }

    private void ExpectNextSign()
    {
        if (wentOffline is not null)
        {
            _ = ReportOfflineAsync(wentOffline);
        }
    }

    // Runs the callback when no sign of the game followed this one in time.
    private async Task ReportOfflineAsync(Action callback)
    {
        await Task.Delay(offlineAfter + TimeSpan.FromSeconds(1), time).ConfigureAwait(false);
        lock (_lock)
        {
            if (_offlineReported || _polls > 0 || _lastSign is not { } last || time.GetUtcNow() - last < offlineAfter)
            {
                return;
            }

            _offlineReported = true;
        }

        callback();
    }

    private async Task<ServiceReply> WaitAsync(long cursor, CancellationToken cancellationToken)
    {
        DateTimeOffset deadline = time.GetUtcNow() + s_pollTimeout;
        while (true)
        {
            Task published;
            lock (_lock)
            {
                TimeSpan remaining = deadline - time.GetUtcNow();
                if ((_notifications.Count > 0 && _sequence > cursor) || remaining <= TimeSpan.Zero)
                {
                    long after = cursor > 0 ? cursor : _gameStart;
                    Notification[] pending = [.. _notifications.Where(item => long.Parse(item.Id, CultureInfo.InvariantCulture) > after)];
                    long next = Math.Max(cursor, _sequence);
                    log.Write("local_notification_delivery", new JsonObject { ["cursor"] = cursor, ["next"] = next, ["count"] = pending.Length });
                    return ServiceReply.Ok(new NotificationsResponse(pending, next.ToString(CultureInfo.InvariantCulture)));
                }

                published = _published.Task;
            }

            TimeSpan wait = deadline - time.GetUtcNow();
            if (wait <= TimeSpan.Zero)
            {
                continue;
            }

            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task timer = Task.Delay(wait, time, timeout.Token);
            await Task.WhenAny(published, timer).ConfigureAwait(false);
            await timeout.CancelAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
