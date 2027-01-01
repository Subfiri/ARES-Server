using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Inventory;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Players;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

/// <summary>The inbox of the menu: messages of the operator, and claiming the items that come with them.</summary>
public sealed class MailTests : IAsyncLifetime
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private InventoryStore Inventory => _host.HostInventory();

    [Fact]
    public async Task A_message_reaches_the_menu_with_its_words_and_its_items()
    {
        Assert.Null(Inventory.SendMessage("Hello", "", [], s_now));
        Assert.Null(Inventory.SendMessage("A gift", "For the long wait", [Coins(50)], s_now));

        JsonElement[] messages = [.. (await Post(SocialPaths.InboxMessages, new { sessionID = "", includeSeenMessages = true })).GetProperty("messages").EnumerateArray()];
        Assert.Equal(2, messages.Length);
        JsonElement gift = messages[0];
        JsonElement payload = gift.GetProperty("payload");
        string compensation = payload.GetProperty("attachment").GetProperty("id").GetString()!;
        Assert.Equal((false, "2026-12-31T12:00:00.000Z"), (gift.GetProperty("seen").GetBoolean(), gift.GetProperty("sentAt").GetString()));
        Assert.Equal(("SharedParameterizedMessage", "Compensation"), (payload.GetProperty("discriminator").GetString(), payload.GetProperty("attachment").GetProperty("discriminator").GetString()));

        // The client shows nothing for an empty key, and no message when it has no words for a key.
        JsonElement plain = messages[1].GetProperty("payload");
        Assert.Equal("", plain.GetProperty("bodyStringId").GetString());
        Assert.False(plain.TryGetProperty("attachment", out _));
        Dictionary<string, string?> texts = (await Post(PlatformPaths.Localizations, new { locale = "de" })).GetProperty("entries").EnumerateArray()
            .Where(entry => entry.GetProperty("namespace").GetString() == LocalizationNamespaces.Inbox).ToDictionary(entry => entry.GetProperty("key").GetString()!, entry => entry.GetProperty("value").GetString());
        Assert.Equal(3, texts.Count);
        Assert.Equal(("A gift", "For the long wait", "Hello"), (texts[Key(payload, "titleStringId")], texts[Key(payload, "bodyStringId")], texts[Key(plain, "titleStringId")]));

        JsonElement item = Assert.Single((await _host.GetJson(ProgressionPaths.Compensations)).GetProperty("compensations").EnumerateArray());
        Assert.Equal((compensation, false), (item.GetProperty("id").GetString(), item.GetProperty("claimed").GetBoolean()));
        JsonElement content = Assert.Single(item.GetProperty("content").GetProperty("items").EnumerateArray());
        Assert.Equal((SyntheticHost.Asset(ItemTechnicalNames.Coins), 50), (content.GetProperty("gameAssetId").GetInt64(), content.GetProperty("amount").GetInt64()));
    }

    [Fact]
    public async Task Claiming_gives_the_items_once_however_often_it_is_asked()
    {
        string id = Send(Coins(50), Wires(3));

        JsonElement[] atOnce = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Claim(id, "a")));
        Assert.Single(atOnce.Select(reply => reply.GetRawText()).Distinct());
        Assert.Equal(2, atOnce[0].GetProperty("changeset").GetProperty("items").GetProperty("created").GetArrayLength());
        Assert.True(Assert.Single(atOnce[0].GetProperty("compensations").EnumerateArray()).GetProperty("claimed").GetBoolean());

        // With other ids, and with none.
        _ = await Task.WhenAll(new[] { "b", "c", null, null }.Select(request => Claim(id, request)));
        await _host.RestartAsync();
        Assert.Equal(atOnce[0].GetRawText(), (await Claim(id, "a")).GetRawText());
        Assert.Equal(0, (await Claim(id, "d")).GetProperty("changeset").GetProperty("items").GetProperty("updated").GetArrayLength());
        Assert.Equal(200, Inventory.ClaimCompensations([id], s_now.AddDays(1)).StatusCode);

        Assert.Equal((50, 3), (Owned(Inventory, ItemTechnicalNames.Coins), Owned(Inventory, ItemTechnicalNames.Wires)));
        Assert.True(Assert.Single(Inventory.Compensations().Compensations).Claimed);
    }

    [Theory]
    [InlineData("claim/v2")]
    [InlineData("claim-compensations")]
    public async Task Claiming_works_whatever_word_the_client_uses(string word)
    {
        string id = Send(Coins(50));

        _ = await Post($"{ProgressionPaths.Compensations}/{word}", new { compensationIds = new[] { id } });

        Assert.Equal(50, Owned(Inventory, ItemTechnicalNames.Coins));
    }

    [Fact]
    public async Task Another_player_claims_only_their_own()
    {
        (Account other, string bearer) = await _host.CreateAccount("other");
        InventoryStore theirs = _host.Players.Find(other.UserId)!.Inventory;
        string id = Send(Coins(50));

        Assert.Equal("unknown_compensation", (await Claim(id, "a", bearer, HttpStatusCode.BadRequest)).GetProperty("error").GetString());
        Assert.Contains("refused_compensation", _host.Log, StringComparison.Ordinal);
        _ = await Claim(id, "a");

        Assert.Equal((50, 0), (Owned(Inventory, ItemTechnicalNames.Coins), Owned(theirs, ItemTechnicalNames.Coins)));
    }

    [Fact]
    public void An_unknown_id_among_others_claims_nothing()
    {
        InventoryStore store = Inventory;
        string id = Send(Coins(50));

        Assert.Equal(400, store.ClaimCompensations([id, "nothing"], s_now).StatusCode);
        Assert.Equal(400, store.ClaimCompensations([], s_now).StatusCode);

        Assert.Equal(0, Owned(store, ItemTechnicalNames.Coins));
        Assert.False(Assert.Single(store.Compensations().Compensations).Claimed);
    }

    [Fact]
    public void A_full_stash_takes_the_items_over_its_slots_and_a_full_wallet_has_the_coins_set_aside()
    {
        InventoryStore store = Inventory;
        long most = store.Catalog.ByAsset[SyntheticHost.Asset(ItemTechnicalNames.Coins)].MaxAmount;
        OwnedItem[] full = [.. Enumerable.Range(0, store.Catalog.StashCapacity(store.Inventory.Stash)).Select(_ => Item(ItemTechnicalNames.RubberDuck, 1))];
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = full }, Wallet = [Item(ItemTechnicalNames.Coins, most)] }, store.Inventory.Revision);
        string id = Send(Coins(50), Wires(3));

        Assert.Equal(200, store.ClaimCompensations([id], s_now).StatusCode);

        Assert.Equal((full.Length + 1, 3, most), (store.Inventory.Stash.Items.Count, Owned(store, ItemTechnicalNames.Wires), Owned(store, ItemTechnicalNames.Coins)));
        Assert.Equal(50, Assert.Single(store.Inventory.SetAside!.Items).Quantity);

        // The stash being too full is no reason to get no more mail.
        Assert.Null(store.SendMessage("Hello", "", [], s_now));
        store.MarkMessagesSeen([.. store.Inventory.Messages.Select(message => message.Id)]);
        Assert.All(store.Inventory.Messages, message => Assert.True(message.Seen));
    }

    [Fact]
    public void Nothing_is_claimed_while_a_raid_is_reserved_but_messages_arrive()
    {
        InventoryStore store = Inventory;
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);

        string id = Send(Coins(50));
        ServiceReply reply = store.ClaimCompensations([id], s_now);

        Assert.Equal((409, "inventory_reserved_for_raid"), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
        Assert.Equal(RaidSettlement.Saved, store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []), s_now));
        Assert.False(Assert.Single(store.Inventory.Messages).Claimed);
        Assert.Equal(200, store.ClaimCompensations([id], s_now).StatusCode);
        Assert.Equal(50, Owned(store, ItemTechnicalNames.Coins));
    }

    [Fact]
    public void A_cosmetic_is_given_and_one_the_player_has_changes_nothing()
    {
        InventoryStore store = Inventory;
        long part = SyntheticHost.Data.Cosmetics.ByName["DA_OI_Synthetic_Part"].AssetId;
        store.Import(store.Inventory with { Cosmetics = null }, store.Inventory.Revision);

        Assert.Equal(200, store.ClaimCompensations([Send(new PlayerMessageItem(part, 1))], s_now).StatusCode);
        Assert.Contains(part, store.Inventory.Cosmetics!.Owned);
        IReadOnlyList<long> owned = [.. store.Inventory.Cosmetics.Owned];
        Assert.Equal(200, store.ClaimCompensations([Send(new PlayerMessageItem(part, 1))], s_now).StatusCode);

        Assert.Equal(owned, store.Inventory.Cosmetics.Owned);
        Assert.All(store.Inventory.Messages, message => Assert.True(message.Claimed));
    }

    [Fact]
    public void Items_stay_claimable_when_their_stacks_got_smaller_but_not_when_the_content_lost_them()
    {
        InventoryStore store = Inventory;
        long most = store.Catalog.ByAsset[SyntheticHost.Asset(ItemTechnicalNames.Wires)].MaxAmount;
        ImportMessages(new PlayerMessage(1, 0, "Title", "", [Wires(most + 1)]), new PlayerMessage(2, 0, "Title", "", [Wires(1), new PlayerMessageItem(999_999_999, 1)]));

        Assert.Equal(400, store.ClaimCompensations(["2"], s_now).StatusCode);
        Assert.Equal(200, store.ClaimCompensations(["1"], s_now).StatusCode);

        Assert.Equal(most + 1, Owned(store, ItemTechnicalNames.Wires));
        Assert.Equal([true, false], store.Inventory.Messages.Select(message => message.Claimed));
    }

    [Fact]
    public void An_import_brings_its_messages_when_they_are_sound()
    {
        InventoryStore store = Inventory;
        PlayerMessage message = new(1_000_000, 0, "Title", "", []);
        ImportMessages(message);

        // An id above every revision so far isn't given again.
        Assert.Null(store.SendMessage("Next", "", [], s_now));
        Assert.Equal([1_000_000, 1_000_001], store.Inventory.Messages.Select(had => had.Id));

        Assert.Throws<InvalidDataException>(() => ImportMessages(message, message));
        Assert.Throws<InvalidDataException>(() => ImportMessages([null!]));
        Assert.Throws<InvalidDataException>(() => ImportMessages(message with { Items = [null!] }));
        Assert.Throws<InvalidDataException>(() => ImportMessages(message with { Items = [Coins(0)] }));
    }

    [Fact]
    public void A_save_from_before_there_was_mail_has_an_empty_inbox()
    {
        JsonObject save = JsonSerializer.SerializeToNode(Inventory.Inventory, InventoryStore.SerializationOptions)!.AsObject();
        Assert.True(save.Remove(save.Single(member => string.Equals(member.Key, nameof(PlayerInventory.Messages), StringComparison.OrdinalIgnoreCase)).Key));
        _host.Database.ReplaceInventory(save.ToJsonString());

        Assert.Empty(new InventoryStore(_host.Database.Store, TestDatabase.UserId, _host.Catalog).InboxMessages(includeSeen: true).Messages);
    }

    [Fact]
    public async Task Messages_are_read_and_deleted_but_not_with_items_to_claim()
    {
        InventoryStore store = Inventory;
        Assert.Null(store.SendMessage("Hello", "", [], s_now));
        string gift = Send(Coins(50));
        long[] ids = [.. store.Inventory.Messages.Select(message => message.Id)];

        _ = await Post(SocialPaths.MarkInboxMessagesSeen, new { sessionID = "", messageIds = new[] { ids[0], 999_999 } });
        Assert.Equal([ids[1]], store.InboxMessages(includeSeen: false).Messages.Select(message => message.MessageId));
        Assert.Equal([ids[1], ids[0]], store.InboxMessages(includeSeen: true).Messages.Select(message => message.MessageId));

        _ = await Post(SocialPaths.DeleteInboxMessages, new { sessionID = "", messageIds = ids });
        Assert.Equal([ids[1]], store.Inventory.Messages.Select(message => message.Id));
        _ = await Claim(gift, null);
        _ = await Post(SocialPaths.DeleteInboxMessages, new { sessionID = "", messageIds = ids });
        Assert.Empty(store.Inventory.Messages);

        // A late request for the one that is gone can't mean a new one.
        string next = Send(Coins(50));
        Assert.NotEqual(gift, next);
        Assert.Equal(400, store.ClaimCompensations([gift], s_now).StatusCode);
    }

    [Fact]
    public void A_full_inbox_drops_the_oldest_message_with_nothing_to_claim()
    {
        InventoryStore store = Inventory;
        string gift = Send(Coins(1));
        for (int message = 0; message < PlayerMessage.MaximumMessages; message++)
        {
            Assert.Null(store.SendMessage($"Message {message}", "", [], s_now));
        }

        Assert.Equal(PlayerMessage.MaximumMessages, store.Inventory.Messages.Count);
        Assert.Equal(["Title", "Message 1"], store.Inventory.Messages.Take(2).Select(message => message.Title));

        store.Import(store.Inventory with { Messages = [.. store.Inventory.Messages.Select(message => message with { Items = [Coins(1)] })] }, store.Inventory.Revision);
        Assert.NotNull(store.SendMessage("One more", "", [], s_now));
        Assert.Contains(store.Compensations().Compensations, compensation => compensation.Id == gift);
    }

    [Fact]
    public async Task The_console_sends_to_one_player_or_to_everybody()
    {
        (Account other, _) = await _host.CreateAccount("other");
        await using StringWriter output = new();
        using HostConsole console = new("plain", output);
        console.Attach(new HostServices(_host.Accounts, _host.Players, null));
        PlayerRegistry players = _host.Players;
        InventoryStore theirs = players.Find(other.UserId)!.Inventory;

        Run($"mail other Welcome back | It has  been long | {ItemTechnicalNames.Coins} 50, {ItemTechnicalNames.RubberDuck}");
        PlayerMessage message = Assert.Single(theirs.Inventory.Messages);
        Assert.Equal(("Welcome back", "It has  been long"), (message.Title, message.Text));
        Assert.Equal([Coins(50), new PlayerMessageItem(SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), 1)], message.Items);
        Assert.Empty(Inventory.Inventory.Messages);

        Run("mail * Only a title");
        Assert.Equal((2, 1), (theirs.Inventory.Messages.Count, Inventory.Inventory.Messages.Count));
        Assert.Contains("Sent to 2 players.", output.ToString(), StringComparison.Ordinal);

        // Nothing of these is sent.
        Run("mail nobody Hello");
        Run($"mail * Hello | | {ItemTechnicalNames.Coins} 99999999999");
        Run($"mail * Hello | | {ItemTechnicalNames.RubberDuck} {_host.Catalog.ByAsset[SyntheticHost.Asset(ItemTechnicalNames.RubberDuck)].MaxAmount + 1}");
        Run($"mail * Hello | | {ItemTechnicalNames.RubberDuck} 0");
        Run("mail * Hello | | NoSuchItem");
        Run("mail * | no title");
        Run("mail * a | b | | d");
        Assert.Equal((2, 1), (theirs.Inventory.Messages.Count, Inventory.Inventory.Messages.Count));
        return;

        void Run(string command) => console.ExecuteCommand(command, () => { });
    }

    private static string Key(JsonElement payload, string name) => payload.GetProperty(name).GetString()!;

    private static PlayerMessageItem Coins(long amount) => new(SyntheticHost.Asset(ItemTechnicalNames.Coins), amount);

    private static PlayerMessageItem Wires(long amount) => new(SyntheticHost.Asset(ItemTechnicalNames.Wires), amount);

    private static OwnedItem Item(string type, long quantity) =>
        new(Guid.NewGuid().ToString("D"), type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    private static long Owned(InventoryStore store, string type) => store.Inventory.Stash.Items.Concat(store.Inventory.Wallet).Where(item => item.Type == type).Sum(item => item.Quantity);

    private void ImportMessages(params IReadOnlyList<PlayerMessage> messages) => Inventory.Import(Inventory.Inventory with { Messages = messages }, Inventory.Inventory.Revision);

    // Sends a message with items, and gives the id they are claimed by.
    private string Send(params IReadOnlyList<PlayerMessageItem> items)
    {
        InventoryStore store = Inventory;
        Assert.Null(store.SendMessage("Title", "Text", items, s_now));
        return store.Compensations().Compensations[^1].Id;
    }

    private Task<JsonElement> Claim(string id, string? request, string? bearer = null, HttpStatusCode expected = HttpStatusCode.OK) =>
        Post(ProgressionPaths.ClaimCompensations, new { compensationIds = new[] { id } }, request, bearer, expected);

    private async Task<JsonElement> Post(string path, object body, string? request = null, string? bearer = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using HttpResponseMessage response = await _host.Post(path, body, bearer, request);
        Assert.Equal(expected, response.StatusCode);
        return await HostHarness.Json(response);
    }
}
