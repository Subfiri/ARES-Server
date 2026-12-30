using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Fast deterministic unit tests for repair, recycle, and salvage rules without MongoDB or <c>ARES_GAMEDATA_DIR</c>.
/// </summary>
public sealed class RepairRecycleSalvageTests : IDisposable
{
    private const string Etag = "test-etag";
    private const long Now = 1_700_000_000;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-repair-recycle-" + Guid.NewGuid().ToString("N"));
    private readonly InventoryRules _rules;

    public RepairRecycleSalvageTests()
    {
        _ = SyntheticHost.Content(_directory);
        WriteRepairAndRecycleRules(_directory);
        _rules = new InventoryRules(SyntheticHost.CatalogOf(AresContent.Load(_directory)));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(0.3, 1, 0.7)]
    [InlineData(0.8, 2, 1.0)]
    [InlineData(0.0, 1, 0.4)]
    [InlineData(-0.5, 1, 0.4)]
    public void Repair_restores_durability_caps_at_max_and_clamps_negative_durability(double start, long times, double expected)
    {
        PlayerInventory inventory = EmptyInventory([
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1, start),
            Item("metal-1", ItemTechnicalNames.MetalParts, 10),
        ]);

        AppliedOperations? repaired = Apply(inventory, new RepairItem("duck-1", times, null), out _);

        Assert.NotNull(repaired);
        OwnedItem duck = Assert.Single(repaired.Inventory.Stash.Items, item => item.InstanceId == "duck-1");
        Assert.Equal(expected, duck.Durability, precision: 6);
        Assert.Equal(10 - (2 * times), Amount(repaired.Inventory, ItemTechnicalNames.MetalParts));
    }

    [Fact]
    public void Repair_rejects_full_nan_non_repairable_and_invalid_operations()
    {
        PlayerInventory fullDurability = EmptyInventory([
            Item("duck-full", ItemTechnicalNames.RubberDuck, 1, 1.0),
            Item("metal-1", ItemTechnicalNames.MetalParts, 10),
        ]);
        Assert.Null(Apply(fullDurability, new RepairItem("duck-full", 1, null), out string fullReason));
        Assert.Equal("item_not_repairable", fullReason);

        PlayerInventory nanDurability = EmptyInventory([
            Item("duck-nan", ItemTechnicalNames.RubberDuck, 1, double.NaN),
            Item("metal-1", ItemTechnicalNames.MetalParts, 10),
        ]);
        Assert.Null(Apply(nanDurability, new RepairItem("duck-nan", 1, null), out string nanReason));
        Assert.Equal("item_not_repairable", nanReason);

        PlayerInventory nonRepairable = EmptyInventory([
            Item("metal-1", ItemTechnicalNames.MetalParts, 10),
        ]);
        Assert.Null(Apply(nonRepairable, new RepairItem("metal-1", 1, null), out string nonRepairableReason));
        Assert.Equal("item_not_repairable", nonRepairableReason);

        Assert.False(_rules.TryValidate(new InventoryOperationsRequest([new RepairItem("duck-full", 0, null)], "r0"), out _, out string r0));
        Assert.Equal("invalid_inventory_operations", r0);
        Assert.False(_rules.TryValidate(new InventoryOperationsRequest([new RepairItem("duck-full", -1, null)], "r-1"), out _, out string rNeg));
        Assert.Equal("invalid_inventory_operations", rNeg);
        Assert.False(_rules.TryValidate(new InventoryOperationsRequest([
            new RepairItem("duck-full", 1, new UpgradePayment([new ItemAmountToConsume("metal-1", 0)])),
        ], "r-pay-0"), out _, out string rPay));
        Assert.Equal("invalid_inventory_operations", rPay);
    }

    [Fact]
    public void Repair_rejects_short_ingredients_and_consuming_the_item_itself()
    {
        PlayerInventory shortCost = EmptyInventory([
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1, 0.2),
            Item("metal-1", ItemTechnicalNames.MetalParts, 1),
        ]);
        Assert.Null(Apply(shortCost, new RepairItem("duck-1", 1, null), out string shortReason));
        Assert.Equal("repair_cost_not_met", shortReason);

        PlayerInventory selfPay = EmptyInventory([
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1, 0.2),
            Item("metal-1", ItemTechnicalNames.MetalParts, 10),
        ]);
        Assert.Null(Apply(selfPay, new RepairItem("duck-1", 1, new UpgradePayment([new ItemAmountToConsume("duck-1", 1)])), out string selfReason));
        Assert.Equal("repair_cost_not_met", selfReason);
    }

    [Fact]
    public void Recycle_returns_installed_mods_to_stash_and_rejects_when_stash_is_full()
    {
        OwnedItem mod = Item("mod-1", ItemTechnicalNames.MetalParts, 1, 0.6) with { Slot = 0 };
        OwnedItem modded = Item("duck-modded", ItemTechnicalNames.RubberDuck, 1, 0.5) with { Mods = [mod] };

        PlayerInventory roomy = EmptyInventory([modded]);
        AppliedOperations? recycled = Apply(roomy, new RecycleItem("duck-modded", 1), out _);
        Assert.NotNull(recycled);
        Assert.Contains("duck-modded", recycled.Consumed);
        OwnedItem returnedMod = Assert.Single(recycled.Inventory.Stash.Items, item => item.InstanceId == "mod-1");
        Assert.Null(returnedMod.Slot);
        Assert.Equal(0.6, returnedMod.Durability, precision: 6);
        Assert.Equal(600, Amount(recycled.Inventory, ItemTechnicalNames.Wires));

        PlayerInventory full = EmptyInventory([
            modded,
            Item("filler-1", ItemTechnicalNames.MetalParts, 1),
            Item("filler-2", ItemTechnicalNames.MetalParts, 1),
            Item("filler-3", ItemTechnicalNames.MetalParts, 1),
        ]);
        Assert.Null(Apply(full, new RecycleItem("duck-modded", 1), out string fullReason));
        Assert.Equal("stash_full", fullReason);
    }

    [Fact]
    public void Recycle_fills_existing_partial_stack_before_starting_a_new_stack()
    {
        PlayerInventory inventory = EmptyInventory([
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1),
            Item("wires-partial", ItemTechnicalNames.Wires, 700),
        ]);

        AppliedOperations? recycled = Apply(inventory, new RecycleItem("duck-1", 1), out _);

        Assert.NotNull(recycled);
        OwnedItem[] wireStacks = [.. recycled.Inventory.Stash.Items.Where(item => item.Type == ItemTechnicalNames.Wires)];
        Assert.Equal(2, wireStacks.Length);
        Assert.Contains(wireStacks, stack => stack.InstanceId == "wires-partial" && stack.Quantity == 1000);
        Assert.Contains(wireStacks, stack => stack.InstanceId != "wires-partial" && stack.Quantity == 300);
    }

    [Fact]
    public void Recycle_handles_partial_stack_unrecyclable_wallet_and_over_amount()
    {
        PlayerInventory inventory = EmptyInventory([
            Item("duck-stack", ItemTechnicalNames.RubberDuck, 3),
            Item("metal-1", ItemTechnicalNames.MetalParts, 5),
        ], wallet: [Item("coins-1", ItemTechnicalNames.Coins, 50)]);

        AppliedOperations? partial = Apply(inventory, new RecycleItem("duck-stack", 1), out _);
        Assert.NotNull(partial);
        Assert.DoesNotContain("duck-stack", partial.Consumed);
        Assert.Equal(2, Amount(partial.Inventory, ItemTechnicalNames.RubberDuck));
        Assert.Equal(600, Amount(partial.Inventory, ItemTechnicalNames.Wires));

        Assert.Null(Apply(inventory, new RecycleItem("metal-1", 1), out string unrecyclable));
        Assert.Equal("item_not_recyclable", unrecyclable);

        Assert.Null(Apply(inventory, new RecycleItem("coins-1", 1), out string walletItem));
        Assert.Equal("item_not_recyclable", walletItem);

        Assert.Null(Apply(inventory, new RecycleItem("duck-stack", 4), out string tooMany));
        Assert.Equal("invalid_recycle_amount", tooMany);
    }

    [Theory]
    [InlineData(1.0, 100, 100)]
    [InlineData(0.5, 100, 50)]
    [InlineData(0.0, 100, 10)]
    [InlineData(-0.5, 100, 10)]
    public void SaleUnitPrice_scales_with_durability_and_floors_at_minimum(double durability, long value, long expected)
    {
        Assert.Equal(expected, ItemRewardPackages.SaleUnitPrice(value, durability));
    }

    [Fact]
    public void Scrap_returns_mods_to_stash_and_rejects_wallet_full_stash_and_invalid_amounts()
    {
        OwnedItem mod = Item("mod-1", ItemTechnicalNames.MetalParts, 1, 0.5) with { Slot = 0 };
        OwnedItem modded = Item("duck-modded", ItemTechnicalNames.RubberDuck, 1, 0.5) with { Mods = [mod] };
        PlayerInventory inventory = EmptyInventory([
            modded,
            Item("metal-1", ItemTechnicalNames.MetalParts, 3),
        ], wallet: [Item("coins-1", ItemTechnicalNames.Coins, 50)]);

        Assert.Null(Apply(inventory, new ScrapItem("coins-1", 1), out string walletItem));
        Assert.Equal("item_not_sellable", walletItem);

        Assert.Null(Apply(inventory, new ScrapItem("metal-1", 4), out string tooMany));
        Assert.Equal("invalid_scrap_amount", tooMany);

        Assert.False(_rules.TryValidate(new InventoryOperationsRequest([new ScrapItem("metal-1", 0)], "s0"), out _, out string s0));
        Assert.Equal("invalid_inventory_operations", s0);

        AppliedOperations? scrapped = Apply(inventory, new ScrapItem("duck-modded", 1), out _);
        Assert.NotNull(scrapped);
        Assert.Contains("duck-modded", scrapped.Consumed);
        OwnedItem returnedMod = Assert.Single(scrapped.Inventory.Stash.Items, item => item.InstanceId == "mod-1");
        Assert.Null(returnedMod.Slot);

        PlayerInventory full = EmptyInventory([
            modded,
            Item("filler-1", ItemTechnicalNames.MetalParts, 1),
            Item("filler-2", ItemTechnicalNames.MetalParts, 1),
            Item("filler-3", ItemTechnicalNames.MetalParts, 1),
            Item("filler-4", ItemTechnicalNames.MetalParts, 1),
        ]);
        Assert.Null(Apply(full, new ScrapItem("duck-modded", 1), out string fullReason));
        Assert.Equal("stash_full", fullReason);
    }

    private AppliedOperations? Apply(PlayerInventory inventory, InventoryOperation operation, out string rejection)
    {
        InventoryOperationsRequest request = new([operation], "rrs-test");
        Assert.True(_rules.TryValidate(request, out IReadOnlyList<InventoryOperation>? operations, out rejection));
        return _rules.Apply(inventory, operations, new Dictionary<string, InventoryItem>(), Etag, Now, Now, out rejection);
    }

    private static PlayerInventory EmptyInventory(OwnedItem[] stash, OwnedItem[]? wallet = null) =>
        new(
            Revision: 1,
            Stash: new PlayerStash(SyntheticHost.FirstTier, stash),
            Loadout: new PlayerLoadoutState(
                Augment: null,
                Shield: null,
                MainWeapon: null,
                SecondaryWeapon: null,
                Backpack: new PlayerItemContainer([]),
                QuickUse: new PlayerItemContainer([]),
                SafePockets: new PlayerItemContainer([])))
        {
            Wallet = wallet ?? [],
            Unlocks = [],
        };

    private static OwnedItem Item(string id, string type, long quantity, double durability = OwnedItem.FullDurability) =>
        new(id, type, quantity, durability, OwnedItem.FullDurability, Etag, Now);

    private static long Amount(PlayerInventory inventory, string type) =>
        inventory.Stash.Items.Where(item => item.Type == type).Sum(item => item.Quantity);

    private static void WriteRepairAndRecycleRules(string directory)
    {
        File.WriteAllText(Path.Combine(directory, AresContent.ItemRepairsFile), JsonSerializer.Serialize(new[]
        {
            new ItemRepairRow(SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), [new ItemAssetAmount(SyntheticHost.Asset(ItemTechnicalNames.MetalParts), 2)], 0.4),
        }, BackendJson.Options));

        File.WriteAllText(Path.Combine(directory, AresContent.RecyclingFile), JsonSerializer.Serialize(new[]
        {
            new { gameAssetId = SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), outputs = new[] { new ItemAssetAmount(SyntheticHost.Asset(ItemTechnicalNames.Wires), 600) } },
        }, BackendJson.Options));
    }
}
