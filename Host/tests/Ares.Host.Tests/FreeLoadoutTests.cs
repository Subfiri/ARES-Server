using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Accounts;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class FreeLoadoutTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_raid_accepts_every_shipped_kit()
    {
        FreeLoadoutRules rules = AresContent.Load(FindContentDirectory()).FreeLoadout;
        InventoryCatalog catalog = TestCatalog.Real;
        using TestDatabase database = new();
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(s_now);

        Assert.Equal(8, rules.Kits.Count);
        Assert.All(rules.Kits, kit =>
        {
            string ticket = Guid.NewGuid().ToString("D");
            PlayerLoadout reserved = store.Reserve(ticket, new FreeLoadoutConfig(rules with { Kits = [kit] }).BuildLoadoutState(s_now));
            store.Release(ticket);

            Assert.Equal(catalog.AssetId(rules.Augment), LoadoutTree.Parse(catalog.Items, reserved).Augment?.GameAssetId);
            Assert.Contains(reserved.Items, item => item.GameAssetId == catalog.AssetId(rules.Shield));
            Assert.Contains(reserved.Items, item => item.GameAssetId == catalog.AssetId(kit.Weapon));
            Assert.All(kit.Backpack.Concat(kit.QuickUse), expected =>
                Assert.Contains(reserved.Items, item => item.GameAssetId == catalog.AssetId(expected.Item) && item.Amount == expected.Quantity));
        });
    }

    [Fact]
    public void Load_throws_when_free_loadout_file_is_missing()
    {
        string emptyDir = Path.Combine(Path.GetTempPath(), $"ares-free-loadout-{Guid.NewGuid():N}");
        Directory.CreateDirectory(emptyDir);
        try
        {
            Assert.Throws<AresContentException>(() => AresContent.Load(emptyDir));
        }
        finally
        {
            Directory.Delete(emptyDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("DA_Item_DoesNotExist", 1, "backpack names DA_Item_DoesNotExist")]
    [InlineData(ItemTechnicalNames.Wires, 0, "backpack has 0 ")]
    [InlineData(ItemTechnicalNames.Wires, 1001, "backpack has 1001 ")]
    public void CheckItems_refuses_unknown_items_and_impossible_stacks(string item, long quantity, string problem)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"ares-free-loadout-bad-{Guid.NewGuid():N}");
        try
        {
            _ = SyntheticHost.Content(tempDir);
            File.WriteAllText(Path.Combine(tempDir, AresContent.FreeLoadoutFile), $$"""
                {
                  "augment": "{{ItemTechnicalNames.RubberDuck}}",
                  "shield": "{{ItemTechnicalNames.Wires}}",
                  "kits": [{ "weapon": "{{ItemTechnicalNames.MetalParts}}", "backpack": [{ "item": "{{item}}", "quantity": {{quantity}} }], "quickUse": [] }]
                }
                """);
            AresContent content = AresContent.Load(tempDir);
            LoadoutDefinitions items = content.ItemDefinitions(SyntheticHost.Data);

            AresContentException error = Assert.Throws<AresContentException>(() => content.CheckItems(SyntheticHost.Data, items));
            Assert.Contains(problem, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(0, "common")]
    [InlineData(2, "common")]
    [InlineData(3, "rare")]
    public void Kits_are_picked_by_weight(int roll, string expected)
    {
        FreeLoadoutRules rules = new("augment", "shield", [new FreeLoadoutKit("common", [], [], 3), new FreeLoadoutKit("rare", [], [], 1)]);

        int rolledBelow = 0;

        FreeLoadoutKit kit = rules.RollKit(total =>
        {
            rolledBelow = total;
            return roll;
        });

        Assert.Equal(4, rolledBelow);
        Assert.Equal(expected, kit.Weapon);
    }

    [Fact]
    public void AccountStore_IsFreeLoadoutSelected_handles_absent_false_malformed_and_true()
    {
        using TestDatabase database = new();
        AccountStore account = new(database.Store, TestDatabase.UserId);

        Assert.False(account.IsFreeLoadoutSelected());

        Assert.Null(account.SetKeys([new PersistentPlayerKeyWrite(MatchmakingPreferenceKeys.SearchSettings, "{\"generatedLoadout\":false}")]).Error);
        Assert.False(account.IsFreeLoadoutSelected());

        Assert.Null(account.SetKeys([new PersistentPlayerKeyWrite(MatchmakingPreferenceKeys.SearchSettings, "{not json")]).Error);
        Assert.False(account.IsFreeLoadoutSelected());

        Assert.Null(account.SetKeys([new PersistentPlayerKeyWrite(MatchmakingPreferenceKeys.SearchSettings, "{\"generatedLoadout\":true}")]).Error);
        Assert.True(account.IsFreeLoadoutSelected());
    }

    [Fact]
    public void Free_loadout_death_preserves_main_stash_and_equipped_loadout()
    {
        using TestDatabase database = new();
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(s_now);
        store.AddItem("DA_Item_Augment_Looting_FreeLoadout", s_now);
        PlayerInventory before = store.Inventory;
        string ticket = Guid.NewGuid().ToString("D");

        FreeLoadoutConfig config = new(AresContent.Load(FindContentDirectory()).FreeLoadout);
        PlayerLoadoutState generated = config.BuildLoadoutState(s_now, _ => 2); // The first Stitcher kit.
        PlayerLoadout reserved = store.Reserve(ticket, generated);

        Assert.Contains(reserved.Items, item => item.GameAssetId == catalog.AssetId("DA_Item_Augment_Looting_FreeLoadout"));
        Assert.Contains(reserved.Items, item => item.GameAssetId == catalog.AssetId("DA_Item_SMG_LowTier_01"));
        Assert.Equal(before.Stash.Items.Select(i => i.InstanceId), store.Inventory.Stash.Items.Select(i => i.InstanceId));
        AssertSameLoadout(before.Loadout, store.Inventory.Loadout);

        RaidResult died = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Lost, []) { Experience = 100, Seconds = 180 };
        Assert.Equal(RaidSettlement.Saved, store.Settle(died, s_now.AddMinutes(3)));

        Assert.Null(store.ReservedTicketId);
        Assert.Equal(before.Stash.Items.Select(i => i.InstanceId), store.Inventory.Stash.Items.Select(i => i.InstanceId));
        AssertSameLoadout(before.Loadout, store.Inventory.Loadout);
        Assert.Equal(before.Experience + 100, store.Inventory.Experience);
        Assert.Equal(before.KnownRaidsPlayed + 1, store.Inventory.RaidsPlayed);
        Assert.Equal(before.KnownRaidsExtracted, store.Inventory.KnownRaidsExtracted);
    }

    [Fact]
    public void Free_loadout_extraction_adds_loot_to_stash_and_preserves_equipped_loadout()
    {
        using TestDatabase database = new();
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(s_now);
        PlayerInventory before = store.Inventory;
        string ticket = Guid.NewGuid().ToString("D");

        FreeLoadoutConfig config = new(AresContent.Load(FindContentDirectory()).FreeLoadout);
        PlayerLoadoutState generated = config.BuildLoadoutState(s_now, _ => 6); // The first Ferro kit.
        PlayerLoadout reserved = store.Reserve(ticket, generated);

        Assert.Contains(reserved.Items, item => item.GameAssetId == catalog.AssetId("DA_Item_BattleRifle_BreachAction_01"));

        string extractedId = Guid.NewGuid().ToString("D");
        CarriedItem loot = new(
            CarriedPlaces.Backpack,
            0,
            new InventoryItem(extractedId, catalog.AssetId("DA_Item_LightAmmo"), 25, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", "", 0));
        RaidResult extracted = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, [loot]) { Experience = 250, Seconds = 300 };

        Assert.Equal(RaidSettlement.Saved, store.Settle(extracted, s_now.AddMinutes(5)));

        Assert.Null(store.ReservedTicketId);
        AssertSameLoadout(before.Loadout, store.Inventory.Loadout);
        Assert.Contains(store.Inventory.Stash.Items, item => item.InstanceId == extractedId && item.Quantity == 25);
        Assert.Equal(before.Experience + 250, store.Inventory.Experience);
        Assert.Equal(before.KnownRaidsPlayed + 1, store.Inventory.RaidsPlayed);
        Assert.Equal(before.KnownRaidsExtracted + 1, store.Inventory.RaidsExtracted);
    }

    [Fact]
    public void Free_loadout_extraction_drops_overflow_when_stash_is_full()
    {
        using TestDatabase database = new();
        using StringWriter log = new();
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog, new JsonEventLog(log));
        store.InitializeLayout(s_now);
        int capacity = catalog.Capacity(store.Inventory, InventoryArea.Stash);
        while (store.Inventory.Stash.Items.Count < capacity)
        {
            store.AddItem("DA_Item_LightAmmo", s_now);
        }

        PlayerInventory before = store.Inventory;
        string ticket = Guid.NewGuid().ToString("D");
        FreeLoadoutConfig config = new(AresContent.Load(FindContentDirectory()).FreeLoadout);
        PlayerLoadout reserved = store.Reserve(ticket, config.BuildLoadoutState(s_now));

        string overflowId = Guid.NewGuid().ToString("D");
        CarriedItem loot = new(
            CarriedPlaces.Backpack,
            0,
            new InventoryItem(overflowId, catalog.AssetId("DA_Item_LightAmmo"), 25, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", "", 0));
        RaidResult extracted = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, [loot]) { Experience = 150, Seconds = 240 };

        Assert.Equal(RaidSettlement.Saved, store.Settle(extracted, s_now.AddMinutes(4)));
        Assert.Null(store.ReservedTicketId);
        Assert.Equal(capacity, store.Inventory.Stash.Items.Count);
        Assert.DoesNotContain(store.Inventory.Stash.Items, item => item.InstanceId == overflowId);
        Assert.Contains("\"player_data\":\"loot_without_room\"", log.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"stacks_lost\":1", log.ToString(), StringComparison.Ordinal);
        Assert.Equal(before.Experience + 150, store.Inventory.Experience);
        Assert.Equal(before.KnownRaidsPlayed + 1, store.Inventory.RaidsPlayed);
        Assert.Equal(before.KnownRaidsExtracted + 1, store.Inventory.RaidsExtracted);
    }

    [Fact]
    public void Normal_reservation_without_free_loadout_uses_equipped_loadout()
    {
        using TestDatabase database = new();
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = new(database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(s_now);
        string ticket = Guid.NewGuid().ToString("D");

        PlayerLoadout reserved = store.Reserve(ticket);

        Assert.DoesNotContain(reserved.Items, item => item.GameAssetId == catalog.AssetId("DA_Item_Armor_LightBody"));
        Assert.DoesNotContain(reserved.Items, item => item.GameAssetId == catalog.AssetId("DA_Item_Augment_Looting_FreeLoadout"));
        Assert.Equal(ticket, store.ReservedTicketId);
        store.Release(ticket);
        Assert.Null(store.ReservedTicketId);
    }

    private static void AssertSameLoadout(PlayerLoadoutState expected, PlayerLoadoutState actual)
    {
        Assert.Equal(expected.Augment, actual.Augment);
        Assert.Equal(expected.Shield, actual.Shield);
        Assert.Equal(expected.MainWeapon, actual.MainWeapon);
        Assert.Equal(expected.SecondaryWeapon, actual.SecondaryWeapon);
        Assert.Equal(expected.Backpack.Items, actual.Backpack.Items);
        Assert.Equal(expected.QuickUse.Items, actual.QuickUse.Items);
        Assert.Equal(expected.SafePockets.Items, actual.SafePockets.Items);
    }

    private static string FindContentDirectory()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "content");
            if (File.Exists(Path.Combine(candidate, AresContent.FreeLoadoutFile)))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find content/free-loadout.json");
    }
}
