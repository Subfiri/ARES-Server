using System.Globalization;
using System.Text.Json.Nodes;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Characters;

namespace Ares.Host.Tests;

/// <summary>The emote wheel of the inventory: the default one, choosing emotes, what stays when the content changes, and the emotes a raid receives.</summary>
public sealed class EmoteInventoryTests : IDisposable
{
    private const string Howdy = "DA_Emote_Howdy";
    private const string Salute = "DA_Emote_Salute";
    private const long Unknown = 123456789;

    private static readonly string[] s_defaults =
        ["DA_Emote_DontShoot", "DA_Emote_Sorry", "DA_Emote_No", "DA_Emote_Dance_01", "DA_Emote_TeamUp", "DA_Emote_Greet", "DA_Emote_Yes", "DA_Emote_Thank"];

    private readonly TestDatabase _database = new();

    private static EmoteCatalog Emotes => TestCatalog.Data.Emotes;

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_new_inventory_shows_both_wheels_with_the_default_emotes_in_the_first()
    {
        InventoryStore store = Create();
        Dictionary<string, InventoryItem> byId = store.Snapshot.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);

        InventoryItem root = Assert.Single(byId.Values, item => item.GameAssetId == Emotes.ExpressionRoot.AssetId);
        Assert.DoesNotContain(byId.Values, item => item.Slots.Contains(root.InstanceId));
        InventoryItem[] slots = [.. root.Slots.Select(id => byId[id])];
        Assert.Equal(Emotes.ExpressionRoot.Children, slots.Select(slot => slot.GameAssetId));
        InventoryItem[] wheels = [.. slots.Select(slot => byId[Assert.Single(slot.Slots)])];
        Assert.Equal(slots.Select(slot => Emotes.Expression(slot.GameAssetId).DefaultChild!.Value), wheels.Select(wheel => wheel.GameAssetId));
        Assert.All(wheels, wheel => Assert.Equal(Emotes.Expression(wheel.GameAssetId).Children, wheel.Slots.Select(id => byId[id].GameAssetId)));
        Assert.Equal(s_defaults, Wheel(store));
        Assert.All(wheels[1].Slots, id => Assert.Empty(byId[id].Slots));
        Assert.Equal(s_defaults.Length, byId.Values.Count(item => Emotes.Find(item.GameAssetId) is not null));
        Assert.DoesNotContain(InventorySnapshots.Loadout(store.Snapshot).Items, item => Emotes.Find(item.GameAssetId) is not null);
        Assert.Equal(Ids(s_defaults), store.Appearance().Emotes!);
        Assert.Null(store.Inventory.EmoteWheel);
    }

    [Fact]
    public void An_account_saved_before_there_were_wheels_gets_the_default_emotes()
    {
        long[] defaults = [.. Ids(s_defaults)];
        Change(saved => saved["unlocks"] = new JsonArray([.. saved["unlocks"]!.AsArray().Select(id => (long)id!).Except(defaults).Select(id => (JsonNode)id)]));
        Assert.DoesNotContain(defaults[0].ToString(CultureInfo.InvariantCulture), _database.InventoryJson, StringComparison.Ordinal);

        InventoryStore store = Create();

        Assert.Equal(s_defaults, Wheel(store));
        Assert.Superset(defaults.ToHashSet(), store.Inventory.Unlocks.ToHashSet());
        long revision = store.Inventory.Revision;
        Assert.Equal(revision, Create().Inventory.Revision);
    }

    [Fact]
    public void A_picked_emote_replaces_the_one_in_its_slot_and_survives_a_reload()
    {
        InventoryStore store = Create();
        Assert.Equal((1, 0), store.GrantEmotes([Emotes.ByName[Howdy]]));
        Assert.Equal((0, 1), store.GrantEmotes([Emotes.ByName[Howdy]]));

        ServiceReply reply = store.Commit(Pick(store, Howdy, 2), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        IReadOnlyList<InventoryItem> updated = Assert.IsType<InventoryOperationsResponse>(reply.Body).Changeset.Items.Updated;
        Assert.Equal(new[] { Emotes.Wheel[2].AssetId, Emotes.ByName["DA_Emote_No"].AssetId, Emotes.ByName[Howdy].AssetId }.Order(), updated.Select(item => item.GameAssetId).Order());
        InventoryStore restarted = Create();
        Assert.Equal(With(s_defaults, (2, Howdy)), Wheel(restarted));
        Assert.Equal(Ids(With(s_defaults, (2, Howdy))), restarted.Appearance().Emotes!);
        // The emote that was there stays owned, in no slot.
        InventoryItem replaced = Emote(restarted, "DA_Emote_No");
        Assert.DoesNotContain(restarted.Snapshot.Items, item => item.Slots.Contains(replaced.InstanceId));
    }

    [Fact]
    public void An_emote_is_in_one_slot_only()
    {
        InventoryStore store = Create();

        // The first emote moves to the third slot and leaves its own; then one goes there, in the same batch.
        Assert.Equal(200, store.Commit(Pick(store, "DA_Emote_DontShoot", 2), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(With(s_defaults, (0, null), (2, "DA_Emote_DontShoot")), Wheel(store));
        Assert.Equal(Ids(["DA_Emote_Sorry", "DA_Emote_DontShoot", .. s_defaults[3..]]), store.Appearance().Emotes!);
        InventoryOperationsRequest swap = new([.. Pick(store, "DA_Emote_DontShoot", 0).Operations!, .. Pick(store, "DA_Emote_No", 2).Operations!], "");
        Assert.Equal(200, store.Commit(swap, DateTimeOffset.UnixEpoch).StatusCode);

        Assert.Equal(s_defaults, Wheel(store));
        Assert.Equal(s_defaults, Wheel(Create()));
    }

    [Fact]
    public void Picking_needs_an_owned_emote_and_a_slot_of_the_first_wheel()
    {
        InventoryStore store = Create();
        long revision = store.Inventory.Revision;
        InventorySnapshot snapshot = store.Snapshot;
        string second = snapshot.Items.First(item => item.GameAssetId == Emotes.Expression(Emotes.ExpressionRoot.Children[1]).DefaultChild).Slots[0];
        string greet = Emote(store, "DA_Emote_Greet").InstanceId;
        string duck = Assert.Single(store.Inventory.Stash.Items).InstanceId;
        string stashSlot = snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[0];
        string slot = Slots(store)[0].InstanceId;
        InventoryStore other = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        other.InitializeLayout(DateTimeOffset.UnixEpoch);

        (string Item, string Parent)[] moves = [(greet, second), (greet, stashSlot), (duck, slot), (slot, greet), (Slots(store)[1].InstanceId, slot), ("not-owned", slot)];
        Assert.All(moves, move => Assert.Equal(400, store.Commit(Move(move.Item, move.Parent), DateTimeOffset.UnixEpoch).StatusCode));
        Assert.Equal(400, store.Commit(new InventoryOperationsRequest([new SetItemParents(greet, [])], ""), DateTimeOffset.UnixEpoch).StatusCode);

        Assert.Equal(revision, store.Inventory.Revision);
        Assert.Equal(s_defaults, Wheel(store));
    }

    [Fact]
    public void An_emote_the_content_lost_keeps_its_slot_and_does_not_lock_the_account()
    {
        Change(saved =>
        {
            saved["unlocks"]!.AsArray().Add(Unknown);
            saved["emoteWheel"] = new JsonArray([Unknown, .. Ids(s_defaults[1..]).Select(id => (JsonNode)id)]);
        });

        InventoryStore store = Create();

        Assert.Equal([Unknown], store.Inventory.SetAside!.Unlocks);
        Assert.Equal(With(s_defaults, (0, null)), Wheel(store));
        Assert.Equal(Ids(s_defaults[1..]), store.Appearance().Emotes!);
        Assert.Equal(200, store.Commit(Pick(store, "DA_Emote_Sorry", 2), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal([Unknown, null, .. Ids(["DA_Emote_Sorry", .. s_defaults[3..]])], store.Inventory.EmoteWheel!);
    }

    [Fact]
    public void An_emote_the_content_has_again_is_back_in_its_slot()
    {
        long howdy = Emotes.ByName[Howdy].AssetId;
        Change(saved =>
        {
            saved["emoteWheel"] = new JsonArray([howdy, .. Ids(s_defaults[1..]).Select(id => (JsonNode)id)]);
            saved["setAside"] = new JsonObject
            {
                ["items"] = new JsonArray(),
                ["unlocks"] = new JsonArray(howdy),
                ["stations"] = new JsonArray(),
                ["offerTransactions"] = new JsonArray(),
            };
        });

        Assert.Equal(With(s_defaults, (0, Howdy)), Wheel(Create()));
    }

    [Fact]
    public void A_reserved_inventory_still_takes_picks_alone_and_reports_each_new_wheel()
    {
        InventoryStore store = Create();
        List<ReservedLook> looks = [];
        store.ReservedLookChanged += looks.Add;
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        Assert.Equal((1, 0), store.GrantEmotes([Emotes.ByName[Salute]]));
        Assert.Empty(looks);
        string duck = Assert.Single(store.Inventory.Stash.Items).InstanceId;
        string backpack = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[0];
        InventoryOperationsRequest mixed = new([.. Pick(store, Salute, 7).Operations!, new SetItemParents(duck, [backpack])], "");

        Assert.Equal(409, store.Commit(mixed, DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(200, store.Commit(Pick(store, Salute, 7), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(200, store.Commit(Pick(store, Salute, 7), DateTimeOffset.UnixEpoch).StatusCode);

        ReservedLook look = Assert.Single(looks);
        Assert.Equal((ticket, store.Appearance()), (look.TicketId, look.Appearance));
        Assert.Equal(Emotes.ByName[Salute].AssetId, look.Appearance.Emotes![7]);
        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, []);
        Assert.Equal(RaidSettlement.Saved, store.Settle(result, DateTimeOffset.UnixEpoch.AddDays(1)));
        Assert.Equal(With(s_defaults, (7, Salute)), Wheel(Create()));
    }

    [Fact]
    public void The_console_gives_one_or_all_emotes_and_leaves_the_wheel()
    {
        InventoryStore store = Create();
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        using PlayerRegistry players = new(_database.Store, accounts, TestCatalog.Real, new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));

        Run("inventory tester emotes da_emote_howdy");
        Assert.Contains(Emotes.ByName[Howdy].AssetId, store.Inventory.Unlocks);
        Assert.DoesNotContain(Emotes.ByName[Salute].AssetId, store.Inventory.Unlocks);
        Run("inventory tester emotes ALL");
        // Every client has the emotes for the camera from its own files.
        EmoteDefinition[] owned = [.. Emotes.All.Where(emote => store.Inventory.Unlocks.Contains(emote.AssetId))];
        Assert.Equal(Emotes.All.Where(emote => emote.EmoteType != EmoteProtocol.SelfieType), owned);
        Assert.Contains($"Gave {owned.Length - s_defaults.Length - 1} emotes ({s_defaults.Length + 1} already owned).", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(s_defaults, Wheel(store));

        string saved = _database.InventoryJson;
        Run("inventory tester emotes");
        Run("inventory tester emotes nothing");
        Run("inventory tester emotes DA_Emote_Howdy extra");
        Assert.Equal(3, output.ToString().Split("Use inventory <account> emotes").Length - 1);
        Assert.Equal(saved, _database.InventoryJson);
        return;

        void Run(string command) => console.ExecuteCommand(command, () => { });
    }

    private void Change(Action<JsonObject> change)
    {
        _ = Create();
        JsonObject saved = JsonNode.Parse(_database.InventoryJson)!.AsObject();
        change(saved);
        _database.ReplaceInventory(saved.ToJsonString());
    }

    private InventoryStore Create()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private static InventoryOperationsRequest Pick(InventoryStore store, string emote, int slot) => Move(Emote(store, emote).InstanceId, Slots(store)[slot].InstanceId);

    private static InventoryOperationsRequest Move(string item, string parent) => new([new SetItemParents(item, [parent])], "");

    private static InventoryItem Emote(InventoryStore store, string name) => store.Snapshot.Items.Single(item => item.GameAssetId == Emotes.ByName[name].AssetId);

    // The slots of the first wheel, in order.
    private static InventoryItem[] Slots(InventoryStore store) =>
        [.. Emotes.Wheel.Select(slot => store.Snapshot.Items.Single(item => item.GameAssetId == slot.AssetId))];

    // The names of the emotes in the first wheel; null for an empty slot.
    private static string?[] Wheel(InventoryStore store) =>
    [
        .. Slots(store).Select(slot => slot.Slots is [var id] ? Emotes.Find(store.Snapshot.Items.Single(item => item.InstanceId == id).GameAssetId)!.TechnicalName : null),
    ];

    private static string?[] With(string?[] wheel, params (int Slot, string? Emote)[] changes) =>
        [.. wheel.Select((emote, slot) => changes.Any(change => change.Slot == slot) ? changes.Single(change => change.Slot == slot).Emote : emote)];

    private static IEnumerable<long> Ids(IEnumerable<string?> names) => names.Select(name => Emotes.ByName[name!].AssetId);
}
