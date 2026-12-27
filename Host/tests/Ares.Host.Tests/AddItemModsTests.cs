using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>Parsing tests for optional <c>--mods</c> on <c>inventory &lt;account&gt; add</c> (no database or game data required).</summary>
public sealed class AddItemModsParsingTests
{
    [Fact]
    public void Without_mods_flag_item_parts_are_unchanged()
    {
        (string[] itemParts, string[]? mods, string? refusal) = HostCommands.SplitAddItemMods(["Ferro", "I", "1"]);

        Assert.Null(refusal);
        Assert.Null(mods);
        Assert.Equal(["Ferro", "I", "1"], itemParts);
    }

    [Fact]
    public void Mods_flag_accepts_separate_and_equals_forms()
    {
        (string[] partsA, string[]? modsA, string? refusalA) = HostCommands.SplitAddItemMods(["DA_Item_Weapon_Ferro_I", "--mods", "ModA, ModB"]);
        Assert.Null(refusalA);
        Assert.NotNull(modsA);
        Assert.Equal(["DA_Item_Weapon_Ferro_I"], partsA);
        Assert.Equal(["ModA", "ModB"], modsA);

        (string[] partsB, string[]? modsB, string? refusalB) = HostCommands.SplitAddItemMods(["DA_Item_Weapon_Ferro_I", "1", "--mods=ModA,ModB"]);
        Assert.Null(refusalB);
        Assert.NotNull(modsB);
        Assert.Equal(["DA_Item_Weapon_Ferro_I", "1"], partsB);
        Assert.Equal(["ModA", "ModB"], modsB);
    }

    [Theory]
    [InlineData("--mods")]
    [InlineData("--mods=")]
    [InlineData("--mods", "ModA,,ModB")]
    [InlineData("--mods", "ModA", "--mods", "ModB")]
    public void Invalid_mods_flags_are_refused(params string[] flags)
    {
        (_, string[]? mods, string? refusal) = HostCommands.SplitAddItemMods(["DA_Item_Weapon_Ferro_I", .. flags]);

        Assert.Null(mods);
        Assert.NotNull(refusal);
    }
}

/// <summary>Validation and attachment tests for <c>InventoryStore.AddItem</c> with optional mods.</summary>
public sealed class AddItemModsStoreTests : IDisposable
{
    private readonly TestDatabase _database = new();

    private static string ModForFirstSlot
    {
        get
        {
            StructuralItemSlots slots = (StructuralItemSlots)TestCatalog.Definitions.ByAsset[TestCatalog.Asset(ItemTechnicalNames.FerroI)].SlotConfig!;
            return TestCatalog.Real.TechnicalName(((SingleItemSlot)TestCatalog.Definitions.ByAsset[slots.SlotAssetIds[0]].SlotConfig!).AllowedSlotAssetIds[0]);
        }
    }

    [Fact]
    public void AddItem_attaches_valid_mod_to_matching_weapon_slot()
    {
        InventoryStore store = Create();
        string modName = ModForFirstSlot;

        store.AddItem(ItemTechnicalNames.FerroI, DateTimeOffset.UnixEpoch.AddDays(1), 1, [modName]);

        OwnedItem weapon = Assert.Single(store.Inventory.Stash.Items, item => item.Type == ItemTechnicalNames.FerroI);
        OwnedItem installed = Assert.Single(weapon.Mods!);
        Assert.Equal((modName, 0, 1L), (installed.Type, installed.Slot, installed.Quantity));
    }

    [Fact]
    public void AddItem_rejects_mods_on_non_weapon_items()
    {
        InventoryStore store = Create();

        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
            store.AddItem(ItemTechnicalNames.RubberDuck, DateTimeOffset.UnixEpoch.AddDays(1), 1, [ModForFirstSlot]));
        Assert.Contains("no mod slots", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddItem_rejects_unknown_mod_name()
    {
        InventoryStore store = Create();

        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
            store.AddItem(ItemTechnicalNames.FerroI, DateTimeOffset.UnixEpoch.AddDays(1), 1, ["DA_Item_Mod_DoesNotExist"]));
        Assert.Contains("Unknown mod", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddItem_rejects_duplicate_mod_slots()
    {
        InventoryStore store = Create();
        string modName = ModForFirstSlot;

        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
            store.AddItem(ItemTechnicalNames.FerroI, DateTimeOffset.UnixEpoch.AddDays(1), 1, [modName, modName]));
        Assert.Contains("Duplicate mod slot", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AddItem_rejects_mods_when_quantity_exceeds_one()
    {
        InventoryStore store = Create();

        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
            store.AddItem(ItemTechnicalNames.FerroI, DateTimeOffset.UnixEpoch.AddDays(1), 2, [ModForFirstSlot]));
        Assert.Contains("1 item", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    private InventoryStore Create()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    public void Dispose() => _database.Dispose();
}