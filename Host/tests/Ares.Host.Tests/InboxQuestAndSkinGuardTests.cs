using Ares.Common.GameData;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Social;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="InboxService"/>, <see cref="QuestBook"/>,
/// and <see cref="ItemSkinRules"/> input guards.
/// </summary>
public sealed class InboxQuestAndSkinGuardTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-42)]
    public void InboxService_Deliver_rejects_non_positive_user_id(long invalidUserId)
    {
        InboxService inbox = new();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            inbox.Deliver(invalidUserId, "Speranza", "Hello", "Body", 1_700_000_000));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void InboxService_Deliver_rejects_non_positive_attachment_asset_id(long invalidAssetId)
    {
        InboxService inbox = new();

        Assert.Throws<ArgumentException>(() =>
            inbox.Deliver(1, "Speranza", "Reward", "Body", 1_700_000_000,
                attachments: [new InboxAttachment(invalidAssetId, 5)]));
    }

    [Fact]
    public void InboxService_Deliver_accepts_positive_user_and_attachment_ids()
    {
        InboxService inbox = new();

        InboxMessage message = inbox.Deliver(7, "Speranza", "Reward", "Enjoy", 1_700_000_000,
            attachments: [new InboxAttachment(1001, 2)]);

        Assert.Single(message.Attachments);
        Assert.Equal(1001, message.Attachments[0].GameAssetId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void QuestBook_Find_returns_null_for_blank_instance_id(string? instanceId)
    {
        QuestBook book = new([]);

        Assert.Null(book.Find(1, instanceId));
    }

    [Fact]
    public void ItemSkinRules_CanEquip_rejects_null_owned_set_and_non_positive_ids()
    {
        ItemSkinRules rules = new(LegacyItemSkinCatalog.Empty);
        HashSet<long> owned = [1, 0, -5];

        Assert.Throws<ArgumentNullException>(() => rules.CanEquip(1, 1, null!));
        Assert.False(rules.CanEquip(0, 1, owned));
        Assert.False(rules.CanEquip(-1, 1, owned));
        Assert.False(rules.CanEquip(1, 0, owned));
        Assert.False(rules.CanEquip(1, -5, owned));
    }
}
