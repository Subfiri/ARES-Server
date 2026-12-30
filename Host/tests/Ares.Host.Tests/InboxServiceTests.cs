using Ares.Host.Services.Social;

namespace Ares.Host.Tests;

public sealed class InboxServiceTests
{
    private const long UserId = 42;
    private const long T0 = 1_700_000_000;

    [Fact]
    public void Deliver_list_mark_read_and_unread_count_follow_order_and_pagination()
    {
        InboxService inbox = new();
        InboxMessage first = inbox.Deliver(UserId, "System", "First", "Body 1", T0);
        InboxMessage second = inbox.Deliver(UserId, "System", "Second", "Body 2", T0 + 10);
        InboxMessage third = inbox.Deliver(UserId, "Trader", "Third", "Body 3", T0 + 20);

        Assert.Equal(3, inbox.UnreadCount(UserId, T0 + 20));
        IReadOnlyList<InboxMessage> page = inbox.List(UserId, T0 + 20, includeRead: true, offset: 0, limit: 2);
        Assert.Equal([third.MessageId, second.MessageId], page.Select(m => m.MessageId));

        InboxMessage? read = inbox.MarkRead(UserId, second.MessageId, T0 + 25);
        Assert.NotNull(read);
        Assert.True(read.IsRead);
        Assert.Equal(2, inbox.UnreadCount(UserId, T0 + 25));

        IReadOnlyList<InboxMessage> unreadOnly = inbox.List(UserId, T0 + 25, includeRead: false);
        Assert.Equal([third.MessageId, first.MessageId], unreadOnly.Select(m => m.MessageId));
    }

    [Fact]
    public void Claim_attachments_is_idempotent_and_rejects_expired_or_empty_messages()
    {
        InboxService inbox = new();
        InboxMessage gift = inbox.Deliver(UserId, "System", "Gift", "Reward", T0, T0 + 100, [new InboxAttachment(941631263, 250)]);
        InboxMessage plain = inbox.Deliver(UserId, "System", "Note", "No items", T0);
        InboxMessage expiring = inbox.Deliver(UserId, "System", "Timed", "Soon gone", T0, T0 + 50, [new InboxAttachment(1, 5)]);

        InboxClaimResult claimed = inbox.ClaimAttachments(UserId, gift.MessageId, T0 + 10);
        Assert.True(claimed.Succeeded);
        Assert.NotNull(claimed.Message);
        Assert.True(claimed.Message.IsClaimed);
        Assert.True(claimed.Message.IsRead);
        Assert.Single(claimed.ClaimedAttachments, new InboxAttachment(941631263, 250));

        InboxClaimResult doubleClaim = inbox.ClaimAttachments(UserId, gift.MessageId, T0 + 11);
        Assert.False(doubleClaim.Succeeded);
        Assert.Equal("already_claimed", doubleClaim.Error);

        InboxClaimResult noAttachments = inbox.ClaimAttachments(UserId, plain.MessageId, T0 + 11);
        Assert.False(noAttachments.Succeeded);
        Assert.Equal("no_attachments", noAttachments.Error);

        InboxClaimResult expired = inbox.ClaimAttachments(UserId, expiring.MessageId, T0 + 50);
        Assert.False(expired.Succeeded);
        Assert.Equal("message_expired", expired.Error);

        Assert.Equal(1, inbox.PruneExpired(UserId, T0 + 50));
        Assert.True(inbox.Delete(UserId, plain.MessageId));
        Assert.False(inbox.Delete(UserId, plain.MessageId));
    }

    [Fact]
    public void Deliver_validates_fields_and_attachment_amounts()
    {
        InboxService inbox = new();
        Assert.Throws<ArgumentException>(() => inbox.Deliver(UserId, " ", "Sub", "Body", T0));
        Assert.Throws<ArgumentException>(() => inbox.Deliver(UserId, "Sys", "", "Body", T0));
        Assert.Throws<ArgumentException>(() => inbox.Deliver(UserId, "Sys", new string('a', InboxService.MaxSubjectLength + 1), "Body", T0));
        Assert.Throws<ArgumentException>(() => inbox.Deliver(UserId, "Sys", "Sub", new string('b', InboxService.MaxBodyLength + 1), T0));
        Assert.Throws<ArgumentException>(() => inbox.Deliver(UserId, "Sys", "Sub", "Body", T0, T0));
        Assert.Throws<ArgumentException>(() => inbox.Deliver(UserId, "Sys", "Sub", "Body", T0, attachments: [new InboxAttachment(10, 0)]));
    }
}
