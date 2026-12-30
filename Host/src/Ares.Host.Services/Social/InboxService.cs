namespace Ares.Host.Services.Social;

/// <summary>An item or currency attachment carried by an <see cref="InboxMessage"/>.</summary>
public sealed record InboxAttachment(long GameAssetId, long Amount);

/// <summary>A player mailbox message with optional claimable attachments and expiration.</summary>
public sealed record InboxMessage(
    string MessageId,
    string Sender,
    string Subject,
    string Body,
    long SentAtUnixSeconds,
    long? ExpiresAtUnixSeconds,
    IReadOnlyList<InboxAttachment> Attachments,
    bool IsRead = false,
    bool IsClaimed = false)
{
    /// <summary>Returns whether this message has expired at <paramref name="nowUnixSeconds"/>.</summary>
    public bool IsExpiredAt(long nowUnixSeconds) =>
        ExpiresAtUnixSeconds is { } expiresAt && nowUnixSeconds >= expiresAt;
}

/// <summary>Result of attempting to claim attachments on an inbox message.</summary>
public sealed record InboxClaimResult(
    bool Succeeded,
    string? Error,
    IReadOnlyList<InboxAttachment> ClaimedAttachments,
    InboxMessage? Message)
{
    public static InboxClaimResult Failed(string error) => new(false, error, [], null);
}

/// <summary>
/// Thread-safe server-side player mail/inbox service supporting delivery, expiry pruning,
/// pagination, read tracking, idempotent attachment claims, and deletion.
/// </summary>
public sealed class InboxService
{
    /// <summary>Maximum allowed subject length in characters.</summary>
    public const int MaxSubjectLength = 128;

    /// <summary>Maximum allowed body length in characters.</summary>
    public const int MaxBodyLength = 2000;

    /// <summary>Default page size returned by <see cref="List"/>.</summary>
    public const int DefaultPageSize = 50;

    private readonly Lock _gate = new();
    private readonly Dictionary<long, List<InboxMessage>> _mailboxes = [];

    /// <summary>Delivers a new message to <paramref name="userId"/>'s inbox.</summary>
    public InboxMessage Deliver(
        long userId,
        string sender,
        string subject,
        string body,
        long nowUnixSeconds,
        long? expiresAtUnixSeconds = null,
        IReadOnlyList<InboxAttachment>? attachments = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        if (string.IsNullOrWhiteSpace(sender))
        {
            throw new ArgumentException("Sender cannot be blank.", nameof(sender));
        }

        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new ArgumentException("Subject cannot be blank.", nameof(subject));
        }

        if (subject.Length > MaxSubjectLength)
        {
            throw new ArgumentException($"Subject cannot exceed {MaxSubjectLength} characters.", nameof(subject));
        }

        ArgumentNullException.ThrowIfNull(body);

        if (body.Length > MaxBodyLength)
        {
            throw new ArgumentException($"Body cannot exceed {MaxBodyLength} characters.", nameof(body));
        }

        if (expiresAtUnixSeconds is { } expiresAt && expiresAt <= nowUnixSeconds)
        {
            throw new ArgumentException("Expiration must be in the future.", nameof(expiresAtUnixSeconds));
        }

        IReadOnlyList<InboxAttachment> validatedAttachments = ValidateAttachments(attachments);
        InboxMessage message = new(
            MessageId: Guid.NewGuid().ToString("N"),
            Sender: sender.Trim(),
            Subject: subject.Trim(),
            Body: body,
            SentAtUnixSeconds: nowUnixSeconds,
            ExpiresAtUnixSeconds: expiresAtUnixSeconds,
            Attachments: validatedAttachments);

        lock (_gate)
        {
            if (!_mailboxes.TryGetValue(userId, out List<InboxMessage>? list))
            {
                list = [];
                _mailboxes[userId] = list;
            }

            list.Add(message);
        }

        return message;
    }

    /// <summary>Lists non-expired messages for <paramref name="userId"/> ordered newest first.</summary>
    public IReadOnlyList<InboxMessage> List(
        long userId,
        long nowUnixSeconds,
        bool includeRead = true,
        int offset = 0,
        int limit = DefaultPageSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);

        if (limit == 0)
        {
            return [];
        }

        lock (_gate)
        {
            if (!_mailboxes.TryGetValue(userId, out List<InboxMessage>? list))
            {
                return [];
            }

            return [.. list
                .Where(m => !m.IsExpiredAt(nowUnixSeconds) && (includeRead || !m.IsRead))
                .OrderByDescending(m => m.SentAtUnixSeconds)
                .ThenBy(m => m.MessageId, StringComparer.Ordinal)
                .Skip(offset)
                .Take(limit)];
        }
    }

    /// <summary>Counts non-expired unread messages for <paramref name="userId"/>.</summary>
    public int UnreadCount(long userId, long nowUnixSeconds)
    {
        lock (_gate)
        {
            return _mailboxes.TryGetValue(userId, out List<InboxMessage>? list)
                ? list.Count(m => !m.IsExpiredAt(nowUnixSeconds) && !m.IsRead)
                : 0;
        }
    }

    /// <summary>Marks a non-expired message as read; returns null if not found or expired.</summary>
    public InboxMessage? MarkRead(long userId, string messageId, long nowUnixSeconds)
    {
        lock (_gate)
        {
            if (!_mailboxes.TryGetValue(userId, out List<InboxMessage>? list))
            {
                return null;
            }

            int index = list.FindIndex(m => string.Equals(m.MessageId, messageId, StringComparison.Ordinal));
            if (index < 0 || list[index].IsExpiredAt(nowUnixSeconds))
            {
                return null;
            }

            InboxMessage updated = list[index] with { IsRead = true };
            list[index] = updated;
            return updated;
        }
    }

    /// <summary>Claims attachments on a non-expired message exactly once and marks it read.</summary>
    public InboxClaimResult ClaimAttachments(long userId, string messageId, long nowUnixSeconds)
    {
        lock (_gate)
        {
            if (!_mailboxes.TryGetValue(userId, out List<InboxMessage>? list))
            {
                return InboxClaimResult.Failed("message_not_found");
            }

            int index = list.FindIndex(m => string.Equals(m.MessageId, messageId, StringComparison.Ordinal));
            if (index < 0)
            {
                return InboxClaimResult.Failed("message_not_found");
            }

            InboxMessage message = list[index];
            if (message.IsExpiredAt(nowUnixSeconds))
            {
                return InboxClaimResult.Failed("message_expired");
            }

            if (message.Attachments.Count == 0)
            {
                return InboxClaimResult.Failed("no_attachments");
            }

            if (message.IsClaimed)
            {
                return InboxClaimResult.Failed("already_claimed");
            }

            InboxMessage updated = message with { IsClaimed = true, IsRead = true };
            list[index] = updated;
            return new InboxClaimResult(true, null, updated.Attachments, updated);
        }
    }

    /// <summary>Deletes a message by id; returns true if removed.</summary>
    public bool Delete(long userId, string messageId)
    {
        lock (_gate)
        {
            if (!_mailboxes.TryGetValue(userId, out List<InboxMessage>? list))
            {
                return false;
            }

            int index = list.FindIndex(m => string.Equals(m.MessageId, messageId, StringComparison.Ordinal));
            if (index < 0)
            {
                return false;
            }

            list.RemoveAt(index);
            return true;
        }
    }

    /// <summary>Removes all messages expired at <paramref name="nowUnixSeconds"/>; returns removed count.</summary>
    public int PruneExpired(long userId, long nowUnixSeconds)
    {
        lock (_gate)
        {
            return _mailboxes.TryGetValue(userId, out List<InboxMessage>? list)
                ? list.RemoveAll(m => m.IsExpiredAt(nowUnixSeconds))
                : 0;
        }
    }

    private static List<InboxAttachment> ValidateAttachments(IReadOnlyList<InboxAttachment>? attachments)
    {
        if (attachments is null || attachments.Count == 0)
        {
            return [];
        }

        List<InboxAttachment> copy = new(attachments.Count);
        foreach (InboxAttachment attachment in attachments)
        {
            if (attachment.GameAssetId <= 0)
            {
                throw new ArgumentException("Attachment game asset id must be positive.", nameof(attachments));
            }

            if (attachment.Amount <= 0)
            {
                throw new ArgumentException("Attachment amount must be positive.", nameof(attachments));
            }

            copy.Add(attachment);
        }

        return copy;
    }
}
