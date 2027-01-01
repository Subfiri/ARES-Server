using System.Globalization;
using System.Text.Json;
using Ares.Common.Control;
using Ares.Common.Game.Content;
using Ares.Common.Game.Cosmetics;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Accounts;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Host.Tests;

/// <summary>The customization branches of the inventory: the seed, equipping, and the appearance a raid receives.</summary>
public sealed class CosmeticInventoryTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-cosmetics-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _database.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_new_inventory_shows_the_seed_as_the_character_and_companion_branches()
    {
        InventoryStore store = Create();
        CosmeticCatalog cosmetics = TestCatalog.Data.Cosmetics;
        InventorySnapshot snapshot = store.Snapshot;
        InventoryItem[] branch = [.. snapshot.Items.Where(item => cosmetics.Find(item.GameAssetId) is not null)];
        Dictionary<string, InventoryItem> byId = branch.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        HashSet<string> listed = [.. snapshot.Items.SelectMany(item => item.Slots)];
        CosmeticSeed seed = TestCatalog.Content.CosmeticSeed(TestCatalog.Data);

        Assert.Equal(branch.Length, branch.Select(item => item.GameAssetId).Distinct().Count());
        InventoryItem character = Single("DA_OI_Character_01");
        Assert.DoesNotContain(character.InstanceId, listed);
        Assert.Equal(11, character.Slots.Count);
        Assert.Equal(CosmeticCatalog.ListedChildren(cosmetics.ByName["DA_OI_Character_01"]), character.Slots.Select(id => byId[id].GameAssetId));
        Assert.Equal(2, Single("DA_OI_Scrappy_Rooster").Slots.Count);
        Assert.All(branch.Where(item => cosmetics.Get(item.GameAssetId).Kind == CosmeticKind.Slot), slot => Assert.Single(slot.Slots));
        Assert.Equal("DA_OI_Hair_AfroFade", Name(Single("DA_OI_Hair").Slots[0]));
        Assert.Equal("DA_OI_Hair_AfroFade_Color_Black", Name(Single("DA_OI_Hair_AfroFade_Color").Slots[0]));
        Assert.Equal("DA_OI_Outfit_Recruit_Color_Yellow", Name(Single("DA_OI_Outfit_Recruit_Color").Slots[0]));
        // Every owned skin lists all its slots, each holding one option, equipped or not.
        Assert.All(seed.Owned.Select(cosmetics.Get).Where(item => item.Kind == CosmeticKind.Skin), skin =>
            Assert.Equal(CosmeticCatalog.ListedChildren(skin), Single(skin.TechnicalName).Slots.Select(id => byId[id].GameAssetId)));
        Assert.Equal(["DA_OI_Hair_Buzzcut_Color_Black"], Single("DA_OI_Hair_Buzzcut_Color").Slots.Select(Name));
        Assert.DoesNotContain(Single("DA_OI_Hair_Buzzcut").InstanceId, listed);
        Assert.DoesNotContain(Single("DA_OI_Face_Face_02_Pio").InstanceId, listed);
        Assert.DoesNotContain(Single("DA_OI_Hair_AfroFade_Color_Red").InstanceId, listed);
        // Both roots, their 13 slots, the 98 owned items and the 14 slots of the owned skins.
        Assert.Equal(127, branch.Length);
        Assert.InRange(snapshot.Items.Count, 0, InventorySnapshots.MaximumSnapshotItems);
        Assert.DoesNotContain(InventorySnapshots.Loadout(snapshot).Items, item => cosmetics.Find(item.GameAssetId) is not null);
        Assert.Equal(1, store.Inventory.ItemCount);
        return;

        InventoryItem Single(string name) => Assert.Single(branch, item => item.GameAssetId == cosmetics.ByName[name].AssetId);

        string Name(string instanceId) => cosmetics.Get(byId[instanceId].GameAssetId).TechnicalName;
    }

    [Fact]
    public void Equipping_moves_items_between_slots_and_the_top_level_and_survives_a_reload()
    {
        InventoryStore store = Create();
        CosmeticCatalog cosmetics = TestCatalog.Data.Cosmetics;
        PlayerInventory state = store.Inventory;
        store.Import(state with { Cosmetics = state.Cosmetics! with { Owned = [.. state.Cosmetics.Owned, cosmetics.ByName["DA_OI_Outfit_Enforcer"].AssetId] } },
            state.Revision);

        ServiceReply colour = store.Commit(Equip(store, "DA_OI_Hair_AfroFade_Color_Red", "DA_OI_Hair_AfroFade_Color"), DateTimeOffset.UnixEpoch);
        ServiceReply outfit = store.Commit(Equip(store, "DA_OI_Outfit_Enforcer", "DA_OI_Outfit"), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, colour.StatusCode);
        Assert.Equal(200, outfit.StatusCode);
        IReadOnlyList<InventoryItem> updated = Assert.IsType<InventoryOperationsResponse>(colour.Body).Changeset.Items.Updated;
        Assert.Equal(["DA_OI_Hair_AfroFade_Color", "DA_OI_Hair_AfroFade_Color_Black", "DA_OI_Hair_AfroFade_Color_Red"],
            updated.Select(item => cosmetics.Get(item.GameAssetId).TechnicalName).Order(StringComparer.Ordinal));
        InventorySnapshot reloaded = new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Snapshot;
        HashSet<string> listed = [.. reloaded.Items.SelectMany(item => item.Slots)];
        Assert.Equal(Id(reloaded, "DA_OI_Hair_AfroFade_Color_Red"), Assert.Single(Item(reloaded, "DA_OI_Hair_AfroFade_Color").Slots));
        Assert.DoesNotContain(Id(reloaded, "DA_OI_Hair_AfroFade_Color_Black"), listed);
        Assert.Equal(Id(reloaded, "DA_OI_Outfit_Enforcer"), Assert.Single(Item(reloaded, "DA_OI_Outfit").Slots));
        Assert.NotEmpty(Item(reloaded, "DA_OI_Outfit_Enforcer").Slots);
        // The displaced outfit goes to the top level with its own slots and choices.
        Assert.DoesNotContain(Id(reloaded, "DA_OI_Outfit_Recruit"), listed);
        Assert.Equal([Id(reloaded, "DA_OI_Outfit_Recruit_Color"), Id(reloaded, "DA_OI_Outfit_Recruit_Headgear")], Item(reloaded, "DA_OI_Outfit_Recruit").Slots);
        Assert.Equal(Id(reloaded, "DA_OI_Outfit_Recruit_Color_Yellow"), Assert.Single(Item(reloaded, "DA_OI_Outfit_Recruit_Color").Slots));
        Assert.Equal(reloaded.Items.Count, reloaded.Items.Select(item => item.InstanceId).Distinct().Count());
    }

    [Fact]
    public void Equipping_needs_an_owned_item_of_the_target_slot()
    {
        InventoryStore store = Create();
        long revision = store.Inventory.Revision;
        string stashSlot = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[0];

        Assert.Equal(400, store.Commit(Equip(store, "DA_OI_Face_Face_02_Pio", "DA_OI_Hair"), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(400, store.Commit(Equip(store, "DA_OI_Hair_AfroFade_Color", "DA_OI_Hair"), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(400, store.Commit(Equip(store, "DA_OI_Hair_Buzzcut_Color_Red", "DA_OI_Hair_AfroFade_Color"), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(400, store.Commit(new InventoryOperationsRequest([new SetItemParents(Id(store.Snapshot, "DA_OI_Face_Face_02_Pio"), [stashSlot])], ""),
            DateTimeOffset.UnixEpoch).StatusCode);
        string duck = Assert.Single(store.Inventory.Stash.Items).InstanceId;
        Assert.Equal(400, store.Commit(new InventoryOperationsRequest([new SetItemParents(duck, [Id(store.Snapshot, "DA_OI_Face")])], ""),
            DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(revision, store.Inventory.Revision);
    }

    [Fact]
    public void A_long_browsing_batch_equips_in_order_and_keeps_the_last_choice()
    {
        InventoryStore store = Create();
        string[] colours = ["Red", "Blonde", "Grey", "Brown", "Black"];
        string colourSlot = Id(store.Snapshot, "DA_OI_Hair_AfroFade_Color");
        SetItemParents[] browsing = [.. Enumerable.Range(0, 300).Select(index =>
            new SetItemParents(Id(store.Snapshot, $"DA_OI_Hair_AfroFade_Color_{colours[index % colours.Length]}"), [colourSlot]))];

        Assert.Equal(200, store.Commit(new InventoryOperationsRequest(browsing, ""), DateTimeOffset.UnixEpoch).StatusCode);

        Assert.Equal([Id(store.Snapshot, "DA_OI_Hair_AfroFade_Color_Black")], Item(store.Snapshot, "DA_OI_Hair_AfroFade_Color").Slots);
        SetItemParents[] oversized = [.. Enumerable.Repeat(browsing[0], InventoryRules.MaximumOperations + 1)];
        Assert.Equal(400, store.Commit(new InventoryOperationsRequest(oversized, ""), DateTimeOffset.UnixEpoch).StatusCode);
    }

    [Fact]
    public void A_raid_reservation_still_takes_equips_alone_and_settles_with_the_new_look()
    {
        InventoryStore store = Create();
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        string duck = Assert.Single(store.Inventory.Stash.Items).InstanceId;
        string backpack = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[0];
        InventoryOperationsRequest mixed = new([.. Equip(store, "DA_OI_Hair_AfroFade_Color_Grey", "DA_OI_Hair_AfroFade_Color").Operations!,
            new SetItemParents(duck, [backpack])], "");

        Assert.Equal(409, store.Commit(mixed, DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(200, store.Commit(Equip(store, "DA_OI_Hair_AfroFade_Color_Red", "DA_OI_Hair_AfroFade_Color"), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(ticket, store.ReservedTicketId);
        Assert.True(InventorySnapshots.Same(reserved, store.Reserve(ticket)));

        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, []);
        Assert.Equal(RaidSettlement.Saved, store.Settle(result, DateTimeOffset.UnixEpoch.AddDays(1)));
        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        Assert.Equal([Id(restarted.Snapshot, "DA_OI_Hair_AfroFade_Color_Red")], Item(restarted.Snapshot, "DA_OI_Hair_AfroFade_Color").Slots);
    }

    [Fact]
    public void A_reserved_inventory_reports_each_equip_or_grant_that_changes_the_look_and_nothing_else()
    {
        // A seed whose look differs from the defaults: granting it to an inventory without cosmetics changes the look.
        ShippedContent.CopyTo(_directory);
        string seed = Path.Combine(_directory, AresContent.CosmeticSeedFile);
        File.WriteAllText(seed, File.ReadAllText(seed).Replace("\"DA_OI_Hair_AfroFade_Color\": \"DA_OI_Hair_AfroFade_Color_Black\"",
            "\"DA_OI_Hair_AfroFade_Color\": \"DA_OI_Hair_AfroFade_Color_Red\"", StringComparison.Ordinal));
        AresContent content = AresContent.Load(_directory);
        InventoryStore store = new(_database.Store, TestDatabase.UserId, new InventoryCatalog(TestCatalog.Data, content, StashUpgradePrices.Of(content.Stash)));
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        List<ReservedLook> looks = [];
        store.ReservedLookChanged += looks.Add;
        Assert.Equal(200, store.Commit(Equip(store, "DA_OI_Hair_AfroFade_Color_Grey", "DA_OI_Hair_AfroFade_Color"), DateTimeOffset.UnixEpoch).StatusCode);
        store.Import(store.Inventory with { Cosmetics = null }, store.Inventory.Revision);
        PlayerAppearance plain = store.Appearance();
        string ticket = Guid.NewGuid().ToString("D");
        store.Reserve(ticket);

        store.GrantCosmetics(CosmeticSet.Starter);
        Assert.Equal(new ReservedLook(ticket, store.Appearance()), Assert.Single(looks));
        Assert.NotEqual(plain, looks[0].Appearance);
        Assert.True(store.GrantCosmetics(CosmeticSet.All).Granted > 0);
        Assert.Single(looks);
        Assert.Equal(200, store.Commit(Equip(store, "DA_OI_Hair_AfroFade_Color_Grey", "DA_OI_Hair_AfroFade_Color"), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(new ReservedLook(ticket, store.Appearance()), looks[^1]);
        Assert.Equal(200, store.Commit(Equip(store, "DA_OI_Hair_AfroFade_Color_Grey", "DA_OI_Hair_AfroFade_Color"), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(2, looks.Count);

        // One that is part of a request is reported once the request is saved.
        _ = store.Once(new RequestKey("a", new string('0', 64)), () =>
        {
            ServiceReply reply = store.Commit(Equip(store, "DA_OI_Hair_AfroFade_Color_Red", "DA_OI_Hair_AfroFade_Color"), DateTimeOffset.UnixEpoch);
            Assert.Equal((200, 2), (reply.StatusCode, looks.Count));
            return reply;
        });
        Assert.Equal((3, new ReservedLook(ticket, store.Appearance())), (looks.Count, looks[^1]));
        Assert.Equal(ticket, store.ReservedTicketId);
    }

    [Fact]
    public void The_appearance_is_the_skin_selection_of_the_equipped_look()
    {
        InventoryStore store = Create();
        CosmeticCatalog cosmetics = TestCatalog.Data.Cosmetics;
        CosmeticItem character = TestCatalog.Data.Names.CharacterCosmetics;
        SkinSelection defaults = SkinSelections.Build(cosmetics, character, SkinSelections.DefaultChoices(cosmetics, character));

        PlayerAppearance initial = store.Appearance();
        Assert.Equal(200, store.Commit(Equip(store, "DA_OI_Hair_AfroFade_Color_Red", "DA_OI_Hair_AfroFade_Color"), DateTimeOffset.UnixEpoch).StatusCode);
        PlayerAppearance equipped = store.Appearance();

        Assert.Equal((TestDatabase.UserId, cosmetics.RegistryHash), (initial.UserId, initial.RegistryHash));
        Assert.Equal(16, initial.SkinIndices.Count);
        Assert.Equal(defaults.NetIndices, initial.SkinIndices);
        Assert.Equal(16, equipped.SkinIndices.Count);
        ushort black = cosmetics.NetIndex(cosmetics.ByName["DA_OI_Hair_AfroFade_Color_Black"].AssetId)!.Value;
        ushort red = cosmetics.NetIndex(cosmetics.ByName["DA_OI_Hair_AfroFade_Color_Red"].AssetId)!.Value;
        Assert.Equal(initial.SkinIndices.Select(index => index == black ? red : index), equipped.SkinIndices);
    }

    [Fact]
    public void A_fully_granted_account_fits_the_inventory_snapshot_allocation_and_key_limits()
    {
        InventoryStore store = Create();
        CosmeticCatalog cosmetics = TestCatalog.Data.Cosmetics;
        PlayerInventory state = store.Inventory;
        long tier = state.Stash.ContainerAssetId;
        while (TestCatalog.Content.Stash.Definitions.Single(definition => definition.GameAssetId == tier).Upgrade is not null)
        {
            tier = TestStash.Next(tier);
        }

        store.Import(TestStash.Full(state with { Stash = state.Stash with { ContainerAssetId = tier } }), state.Revision);
        (int granted, int alreadyOwned) = store.GrantCosmetics(CosmeticSet.All);
        InventorySnapshot snapshot = store.Snapshot;
        InventoryItem[] branch = [.. snapshot.Items.Where(item => cosmetics.Find(item.GameAssetId) is not null)];

        Assert.Equal(TestCatalog.Real.CosmeticNames.Count, granted + alreadyOwned);
        // Every cosmetic of the game data appears once (owned items, their slots and the roots), next to a full largest stash.
        // Everything but the Outpost mannequin's own slots, which sit under no root the Host serves.
        Assert.Equal(cosmetics.All.Count(item => !(item.Kind == CosmeticKind.Slot && item.Tags.Contains("Character.Archetype.Mannequin"))), branch.Length);
        Assert.Equal(branch.Length, branch.Select(item => item.GameAssetId).Distinct().Count());
        Assert.InRange(snapshot.Items.Count, 0, InventorySnapshots.MaximumSnapshotItems);

        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);
        Assert.DoesNotContain(loadout.Items, item => cosmetics.Find(item.GameAssetId) is not null);
        AllocationRequest request = new(ticket, "TheDam", [TestDatabase.UserId], [loadout], null, [store.Appearance()]);
        Assert.InRange(JsonSerializer.SerializeToUtf8Bytes(request, AllocationApi.JsonOptions).Length, 1, AllocationApi.MaximumBodyBytes);
        Assert.Equal(InventorySnapshots.Receipt(loadout), InventorySnapshots.Receipt(InventorySnapshots.ForPlayers([TestDatabase.UserId], [loadout])[0]));

        // The client lists every owned customization item id, each followed by a comma.
        string seen = string.Concat(cosmetics.All.Select(item => item.AssetId.ToString(CultureInfo.InvariantCulture) + ","));
        AccountStore account = new(_database.Store, TestDatabase.UserId);
        (IReadOnlyList<PersistentPlayerKey>? updated, string? error) = account.SetKeys([new PersistentPlayerKeyWrite(SeenItemsKey, seen)]);
        Assert.Null(error);
        Assert.NotNull(updated);
        Assert.Contains(new AccountStore(_database.Store, TestDatabase.UserId).GetKeys(), key => key.Key == SeenItemsKey && key.Value == seen);
        Assert.Equal("local_key_too_large", account.SetKeys([new PersistentPlayerKeyWrite(SeenItemsKey, new string('1', AccountStore.MaximumKeyValueLength + 1))]).Error);
    }

    [Theory]
    [InlineData("{\"owned\": [\"DA_OI_Synthetic_Part\", \"DA_OI_Unknown\", \"DA_OI_Synthetic_CompanionPart\"], \"look\": {}}",
        "owned: the game data has no cosmetic item DA_OI_Unknown")]
    [InlineData("{\"owned\": [\"DA_OI_Synthetic_Part\", \"DA_OI_Synthetic_Part\", \"DA_OI_Synthetic_CompanionPart\"], \"look\": {}}",
        "owned lists DA_OI_Synthetic_Part twice")]
    [InlineData("{\"owned\": [\"DA_OI_Synthetic_Slot\"], \"look\": {}}",
        "owned: DA_OI_Synthetic_Slot is not a part or skin")]
    [InlineData("{\"owned\": [\"DA_OI_Synthetic_CompanionPart\"], \"look\": {}}",
        "slot DA_OI_Synthetic_Slot starts with its default DA_OI_Synthetic_Part, which owned does not list")]
    [InlineData("{\"owned\": [\"DA_OI_Synthetic_CompanionPart\"], \"look\": {\"DA_OI_Synthetic_Slot\": \"DA_OI_Synthetic_Part\"}}",
        "look: DA_OI_Synthetic_Part for slot DA_OI_Synthetic_Slot is not owned")]
    [InlineData("{\"owned\": [\"DA_OI_Synthetic_Part\", \"DA_OI_Synthetic_CompanionPart\"], \"look\": {\"DA_OI_Synthetic_Slot\": \"DA_OI_Synthetic_CompanionPart\"}}",
        "look: DA_OI_Synthetic_CompanionPart is not an item of slot DA_OI_Synthetic_Slot")]
    [InlineData("{\"owned\": [\"DA_OI_Synthetic_Part\", \"DA_OI_Synthetic_CompanionPart\"], \"look\": {\"DA_OI_Synthetic_Part\": \"DA_OI_Synthetic_Part\"}}",
        "look: the game data has no cosmetic slot DA_OI_Synthetic_Part")]
    public void The_seed_must_fit_the_game_data(string seed, string problem)
    {
        _ = SyntheticHost.Content(_directory);
        File.WriteAllText(Path.Combine(_directory, AresContent.CosmeticSeedFile), seed);

        Assert.Contains(problem, Assert.Throws<AresContentException>(() => SyntheticHost.CatalogOf(AresContent.Load(_directory))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_synthetic_inventory_gets_the_synthetic_seed()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, SyntheticHost.Catalog(_directory));
        store.InitializeLayout(DateTimeOffset.UnixEpoch);

        // Both roots, each with its slot holding its part.
        Assert.Equal(6, store.Snapshot.Items.Count(item => SyntheticHost.Data.Cosmetics.Find(item.GameAssetId) is not null));
        Assert.Equal(2, store.Inventory.Cosmetics!.Equipped.Count);
    }

    private const string SeenItemsKey = "UI.PersistentPlayerKey.Hints.CharacterCustomization.SeenItems";

    private InventoryStore Create()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private static InventoryOperationsRequest Equip(InventoryStore store, string item, string slot)
    {
        InventorySnapshot snapshot = store.Snapshot;
        return new InventoryOperationsRequest([new SetItemParents(Id(snapshot, item), [Id(snapshot, slot)])], "");
    }

    private static InventoryItem Item(InventorySnapshot snapshot, string name) =>
        snapshot.Items.Single(item => item.GameAssetId == TestCatalog.Data.Cosmetics.ByName[name].AssetId);

    private static string Id(InventorySnapshot snapshot, string name) => Item(snapshot, name).InstanceId;
}
