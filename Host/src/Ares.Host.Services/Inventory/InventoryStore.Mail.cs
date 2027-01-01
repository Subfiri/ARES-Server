using System.Globalization;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Backend.Social;
using Ares.Structs.Game.Cosmetics;
using InboxMessage = Ares.Structs.Backend.Social.InboxMessage;

namespace Ares.Host.Services.Inventory;

public sealed partial class InventoryStore
{
    /// <summary>The messages in the player's inbox (<c>POST /v1/shared/inbox/get-messages</c>), the newest first.</summary>
    /// <param name="includeSeen">Also those the player has read.</param>
    public InboxMessagesResponse InboxMessages(bool includeSeen) => new(
    [
        .. Inventory.Messages.Reverse().Where(message => includeSeen || !message.Seen).Select(message => new InboxMessage(message.Id, ParameterizedInboxMessage.Discriminator,
            new ParameterizedInboxMessage(TitleKey(message), message.Text.Length == 0 ? "" : TextKey(message))
            {
                Attachment = message.Items.Count == 0 ? null : new InboxCompensation(CompensationId(message)),
            }, message.Seen, Favorited: false, SocialService.IsoTime(message.SentAt))),
    ]);

    /// <summary>The words of the messages in the player's inbox. The client reads them once, when it signs in, and shows no message whose words it doesn't have.</summary>
    public IReadOnlyList<LocalizationEntry> MessageTexts()
    {
        IReadOnlyList<PlayerMessage> messages = Inventory.Messages;
        return
        [
            .. messages.Select(message => Words(TitleKey(message), message.Title)),
            .. messages.Where(message => message.Text.Length > 0).Select(message => Words(TextKey(message), message.Text)),
        ];

        static LocalizationEntry Words(string key, string words) => new(LocalizationNamespaces.Inbox, key, words, words);
    }

    /// <summary>The items that came with the messages in the player's inbox (<c>GET /v1/pioneer/compensations</c>).</summary>
    public CompensationsResponse Compensations() => new([.. Inventory.Messages.Where(message => message.Items.Count > 0).Select(Compensation)]);

    /// <summary>
    /// Puts a message in the player's inbox from the local operator console, also while a raid is reserved. Once the inbox is full, the oldest message with
    /// nothing left to claim makes room.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="text">The text; empty for none.</param>
    /// <param name="items">Items, currencies and cosmetics the player can claim from it, one stack of each at most.</param>
    /// <param name="now">The time.</param>
    /// <returns>Why it was refused, or null.</returns>
    public string? SendMessage(string title, string text, IReadOnlyList<PlayerMessageItem> items, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(items);
        if (title.Length > PlayerMessage.MaximumTitle || text.Length > PlayerMessage.MaximumText || items.Count > PlayerMessage.MaximumItems)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"a message has at most {PlayerMessage.MaximumTitle} characters of title, {PlayerMessage.MaximumText} of text and {PlayerMessage.MaximumItems} items");
        }

        if (items.Select(item => MessageItemRefusal(Catalog, item)).FirstOrDefault(refusal => refusal is not null) is { } refused)
        {
            return refused;
        }

        lock (_lock)
        {
            Refresh();
            List<PlayerMessage> messages = [.. _state.Messages];
            if (messages.Count >= PlayerMessage.MaximumMessages)
            {
                int oldest = messages.FindIndex(message => !message.HasUnclaimedItems);
                if (oldest < 0)
                {
                    return "their inbox is full of messages with items to claim";
                }

                messages.RemoveAt(oldest);
            }

            // Every change has a higher revision than all before it, so no message gets the id of one that was deleted. Only an imported inventory can have messages with higher ids.
            long revision = checked(_state.Revision + 1);
            long id = Math.Max(revision, _state.Messages.Select(message => message.Id).DefaultIfEmpty().Max() + 1);
            Save(_state with { Revision = revision, Messages = [.. messages, new PlayerMessage(id, now.ToUnixTimeSeconds(), title, text, items)] });
            return null;
        }
    }

    /// <summary>An item for a message, by its technical name; null for a name that is neither an item nor a cosmetic.</summary>
    public static PlayerMessageItem? MessageItem(InventoryCatalog catalog, string technicalName, long amount)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.CosmeticRules.Catalog.ByName.TryGetValue(technicalName, out CosmeticItem? cosmetic) ? new PlayerMessageItem(cosmetic.AssetId, amount)
            : catalog.Items.AssetIds.TryGetValue(technicalName, out long asset) ? new PlayerMessageItem(asset, amount) : null;
    }

    // Why an item can't come with a message, or null. Items, currencies and cosmetics can, one stack of each at most.
    private static string? MessageItemRefusal(InventoryCatalog catalog, PlayerMessageItem item)
    {
        if (!CanBeSent(catalog, item.GameAssetId))
        {
            return "only items, currencies and cosmetics can come with a message";
        }

        long most = catalog.CosmeticReward(item.GameAssetId) is not null || !catalog.ByAsset[item.GameAssetId].Stackable ? 1 : catalog.ByAsset[item.GameAssetId].MaxAmount;
        return item.Amount >= 1 && item.Amount <= most ? null : string.Create(CultureInfo.InvariantCulture, $"the amount has to be from 1 to {most}");
    }

    // The skin of a weapon is no item of its own.
    private static bool CanBeSent(InventoryCatalog catalog, long asset) => catalog.CosmeticReward(asset) is not null || catalog.Holds(asset) && !catalog.IsSkin(asset);

    /// <summary>Marks messages as read (<c>POST /v1/shared/inbox/mark-seen</c>). Ids the inbox doesn't have change nothing.</summary>
    public void MarkMessagesSeen(IReadOnlyList<long> ids) =>
        ChangeMessages(messages => messages.Any(message => !message.Seen && ids.Contains(message.Id))
            ? [.. messages.Select(message => ids.Contains(message.Id) ? message with { Seen = true } : message)] : messages);

    /// <summary>Deletes messages (<c>POST /v1/shared/inbox/delete</c>). One with items to claim stays, which the menu doesn't ask to delete.</summary>
    public void DeleteMessages(IReadOnlyList<long> ids) =>
        ChangeMessages(messages => messages.Any(message => Deletes(message, ids)) ? [.. messages.Where(message => !Deletes(message, ids))] : messages);

    /// <summary>
    /// Gives the player the items of messages, all at once (<c>POST /v1/pioneer/compensations/claim</c>). Items that were claimed before are not given again. A full
    /// stash takes them over its slots, and a currency that is too much for the wallet is set aside. Refused while a raid is reserved.
    /// </summary>
    /// <param name="ids">The ids of the <see cref="Structs.Backend.Progression.Compensation"/>s.</param>
    /// <param name="now">The time.</param>
    public ServiceReply ClaimCompensations(IReadOnlyList<string> ids, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(ids);
        lock (_lock)
        {
            Refresh();
            PlayerMessage[] named = [.. _state.Messages.Where(message => message.Items.Count > 0 && ids.Contains(CompensationId(message)))];
            if (named.Length == 0 || ids.Any(id => named.All(message => CompensationId(message) != id)))
            {
                return ServiceReply.Error(400, "unknown_compensation");
            }

            PlayerMessage[] open = [.. named.Where(message => !message.Claimed)];
            if (open.Length == 0)
            {
                return Claimed(Changeset.Empty);
            }

            if (_state.RaidTicketId is not null)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            // What the content lost since the message was sent can be claimed once it is back.
            if (open.SelectMany(message => message.Items).Any(item => !CanBeSent(Catalog, item.GameAssetId)))
            {
                return ServiceReply.Error(400, "unknown_item");
            }

            QuestRewardPackage package = new([.. open.SelectMany(message => message.Items).Select(item => new OfferRewardedItem(item.GameAssetId, item.Amount, OwnedItem.FullDurability, [], "", 0, false))]);
            PlayerInventory given = _rules.GiveOrSetAside(_state, package, NextETag(), now.ToUnixTimeMilliseconds());
            return Claimed(SaveItems(WithCodexOfItems(given) with { Messages = [.. _state.Messages.Select(message => open.Contains(message) ? message with { Claimed = true } : message)] },
                overflow: true));

            ServiceReply Claimed(Changeset changes) => ServiceReply.Ok(new ClaimCompensationsResponse(changes, [.. named.Select(message => Compensation(message with { Claimed = true }))]));
        }
    }

    private void ChangeMessages(Func<IReadOnlyList<PlayerMessage>, IReadOnlyList<PlayerMessage>> change)
    {
        lock (_lock)
        {
            Refresh();
            IReadOnlyList<PlayerMessage> messages = change(_state.Messages);
            if (!ReferenceEquals(messages, _state.Messages))
            {
                Save(_state with { Revision = checked(_state.Revision + 1), Messages = messages });
            }
        }
    }

    private static bool Deletes(PlayerMessage message, IReadOnlyList<long> ids) => !message.HasUnclaimedItems && ids.Contains(message.Id);

    private static Compensation Compensation(PlayerMessage message) => new(CompensationId(message), message.Claimed, CompensationSources.Unspecified, "",
        new CompensationContent([.. message.Items.Select(item => new CompensationItem(item.GameAssetId, item.Amount, []))]), message.SentAt, message.SentAt);

    private static string CompensationId(PlayerMessage message) => message.Id.ToString(CultureInfo.InvariantCulture);

    private static string TitleKey(PlayerMessage message) => string.Create(CultureInfo.InvariantCulture, $"message_{message.Id}_title");

    private static string TextKey(PlayerMessage message) => string.Create(CultureInfo.InvariantCulture, $"message_{message.Id}_text");
}
