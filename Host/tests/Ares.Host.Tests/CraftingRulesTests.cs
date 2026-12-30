using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Fast deterministic unit tests for crafting, blueprint unlock requirements, ingredient consumption, stack limits,
/// and field-crafting menu isolation without MongoDB or <c>ARES_GAMEDATA_DIR</c>.
/// </summary>
public sealed class CraftingRulesTests : IDisposable
{
    private const long UnlockAssetId = 6_100_001;
    private const long UnlockOfferId = 6_200_001;
    private const long BlueprintRecipeOfferId = 6_200_002;
    private const long MultiStackRecipeOfferId = 6_200_003;
    private const long WorkshopStationAssetId = 4_000_024;
    private const string Etag = "test-etag";
    private const long Now = 1_700_000_000;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-crafting-rules-" + Guid.NewGuid().ToString("N"));
    private readonly InventoryCatalog _catalog;
    private readonly InventoryRules _rules;

    public CraftingRulesTests()
    {
        _ = SyntheticHost.Content(_directory);
        WriteRecipeUnlocksAndOffers(_directory);
        _catalog = SyntheticHost.CatalogOf(AresContent.Load(_directory));
        _rules = new InventoryRules(_catalog);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Field_crafting_and_salvage_offers_are_served_but_rejected_by_menu_crafting()
    {
        PlayerInventory inventory = EmptyInventory([
            Item("metal-1", ItemTechnicalNames.MetalParts, 10),
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1),
        ]);

        foreach (long offerId in (long[])[SyntheticHost.FieldRecipeId, SyntheticHost.FieldSalvageId])
        {
            InventoryOperationsRequest request = new([new AcceptOffer(offerId, 1, null, [])], "field-check");
            Assert.True(_rules.TryValidate(request, out IReadOnlyList<InventoryOperation>? operations, out _));

            AppliedOperations? applied = _rules.Apply(inventory, operations, new Dictionary<string, InventoryItem>(), Etag, Now, Now, out string rejection);

            Assert.Null(applied);
            Assert.Equal("offer_not_available", rejection);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AcceptOffer_rejects_non_positive_times(long times)
    {
        InventoryOperationsRequest request = new([new AcceptOffer(BlueprintRecipeOfferId, times, null, [])], "bad-times");

        Assert.False(_rules.TryValidate(request, out _, out string rejection));
        Assert.Equal("invalid_inventory_operations", rejection);
    }

    [Fact]
    public void AcceptOffer_rejects_invalid_payment_entries_and_unknown_offer()
    {
        InventoryOperationsRequest zeroAmount = new([new AcceptOffer(BlueprintRecipeOfferId, 1, [new ItemAmountToConsume("metal-1", 0)], null)], "bad-pay-0");
        InventoryOperationsRequest negativeAmount = new([new AcceptOffer(BlueprintRecipeOfferId, 1, [new ItemAmountToConsume("metal-1", -2)], null)], "bad-pay-neg");
        InventoryOperationsRequest emptyId = new([new AcceptOffer(BlueprintRecipeOfferId, 1, [new ItemAmountToConsume("", 1)], null)], "bad-pay-id");
        InventoryOperationsRequest unknown = new([new AcceptOffer(9_999_999, 1, null, [])], "unknown");

        Assert.False(_rules.TryValidate(zeroAmount, out _, out string zeroRejection));
        Assert.Equal("invalid_inventory_operations", zeroRejection);
        Assert.False(_rules.TryValidate(negativeAmount, out _, out string negRejection));
        Assert.Equal("invalid_inventory_operations", negRejection);
        Assert.False(_rules.TryValidate(emptyId, out _, out string idRejection));
        Assert.Equal("invalid_inventory_operations", idRejection);
        Assert.False(_rules.TryValidate(unknown, out _, out string unknownRejection));
        Assert.Equal("unknown_offer", unknownRejection);
    }

    [Fact]
    public void Hidden_crafting_recipe_requires_blueprint_unlock_and_unlock_is_granted_once()
    {
        PlayerInventory withoutUnlock = EmptyInventory([Item("metal-1", ItemTechnicalNames.MetalParts, 10)]);
        Assert.Null(Apply(withoutUnlock, new AcceptOffer(BlueprintRecipeOfferId, 1, null, []), out string missingUnlock));
        Assert.Equal("offer_requirements_not_met", missingUnlock);

        Assert.Null(Apply(withoutUnlock, new AcceptOffer(UnlockOfferId, 2, null, []), out string multipleUnlocks));
        Assert.Equal("already_owned", multipleUnlocks);

        AppliedOperations? unlocked = Apply(withoutUnlock, new AcceptOffer(UnlockOfferId, 1, null, []), out _);
        Assert.NotNull(unlocked);
        Assert.Contains(UnlockAssetId, unlocked.Inventory.Unlocks);

        Assert.Null(Apply(unlocked.Inventory, new AcceptOffer(UnlockOfferId, 1, null, []), out string duplicateUnlock));
        Assert.Equal("already_owned", duplicateUnlock);

        AppliedOperations? crafted = Apply(unlocked.Inventory, new AcceptOffer(BlueprintRecipeOfferId, 1, null, []), out _);
        Assert.NotNull(crafted);
        Assert.Equal(1, Amount(crafted.Inventory, ItemTechnicalNames.Wires));
        Assert.Equal(5, Amount(crafted.Inventory, ItemTechnicalNames.MetalParts));
    }

    [Fact]
    public void Auto_payment_consumes_smallest_stacks_first_and_marks_emptied_stacks_consumed()
    {
        PlayerInventory inventory = EmptyInventory([
            Item("metal-large", ItemTechnicalNames.MetalParts, 10),
            Item("metal-small", ItemTechnicalNames.MetalParts, 3),
        ], [UnlockAssetId]);

        AppliedOperations? crafted = Apply(inventory, new AcceptOffer(BlueprintRecipeOfferId, 1, null, []), out _);

        Assert.NotNull(crafted);
        Assert.Contains("metal-small", crafted.Consumed);
        Assert.DoesNotContain("metal-large", crafted.Consumed);
        Assert.Equal(8, Amount(crafted.Inventory, ItemTechnicalNames.MetalParts));
        Assert.Equal(1, Amount(crafted.Inventory, ItemTechnicalNames.Wires));
    }

    [Fact]
    public void Named_payment_rejects_duplicate_wrong_item_and_short_amounts()
    {
        PlayerInventory inventory = EmptyInventory([
            Item("metal-1", ItemTechnicalNames.MetalParts, 5),
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1),
        ], [UnlockAssetId]);

        Assert.Null(Apply(inventory, new AcceptOffer(BlueprintRecipeOfferId, 1,
        [
            new ItemAmountToConsume("metal-1", 2),
            new ItemAmountToConsume("metal-1", 3),
        ], null), out string duplicate));
        Assert.Equal("offer_cost_not_met", duplicate);

        Assert.Null(Apply(inventory, new AcceptOffer(BlueprintRecipeOfferId, 1,
        [
            new ItemAmountToConsume("duck-1", 1),
            new ItemAmountToConsume("metal-1", 4),
        ], null), out string wrongItem));
        Assert.Equal("offer_cost_not_met", wrongItem);

        Assert.Null(Apply(inventory, new AcceptOffer(BlueprintRecipeOfferId, 1,
        [
            new ItemAmountToConsume("metal-1", 4),
        ], null), out string shortAmount));
        Assert.Equal("offer_cost_not_met", shortAmount);
    }

    [Fact]
    public void Crafting_reward_fills_existing_partial_stack_before_starting_a_new_stack()
    {
        PlayerInventory inventory = EmptyInventory([
            Item("metal-1", ItemTechnicalNames.MetalParts, 20),
            Item("wires-partial", ItemTechnicalNames.Wires, 900),
        ]);

        AppliedOperations? crafted = Apply(inventory, new AcceptOffer(MultiStackRecipeOfferId, 1, null, []), out _);

        Assert.NotNull(crafted);
        OwnedItem[] wireStacks = [.. crafted.Inventory.Stash.Items.Where(item => item.Type == ItemTechnicalNames.Wires)];
        Assert.Equal(2, wireStacks.Length);
        Assert.Contains(wireStacks, stack => stack.InstanceId == "wires-partial" && stack.Quantity == 1000);
        Assert.Contains(wireStacks, stack => stack.InstanceId != "wires-partial" && stack.Quantity == 150);
    }

    [Fact]
    public void Full_stash_refuses_craft_unless_paying_ingredients_frees_a_slot()
    {
        PlayerInventory blocked = EmptyInventory([
            Item("metal-1", ItemTechnicalNames.MetalParts, 6),
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1),
            Item("duck-2", ItemTechnicalNames.RubberDuck, 1),
            Item("duck-3", ItemTechnicalNames.RubberDuck, 1),
        ], [UnlockAssetId]);

        Assert.Null(Apply(blocked, new AcceptOffer(BlueprintRecipeOfferId, 1, null, []), out string full));
        Assert.Equal("stash_full", full);

        PlayerInventory exact = EmptyInventory([
            Item("metal-1", ItemTechnicalNames.MetalParts, 5),
            Item("duck-1", ItemTechnicalNames.RubberDuck, 1),
            Item("duck-2", ItemTechnicalNames.RubberDuck, 1),
            Item("duck-3", ItemTechnicalNames.RubberDuck, 1),
        ], [UnlockAssetId]);

        AppliedOperations? crafted = Apply(exact, new AcceptOffer(BlueprintRecipeOfferId, 1, null, []), out _);
        Assert.NotNull(crafted);
        Assert.Contains("metal-1", crafted.Consumed);
        Assert.Equal(1, Amount(crafted.Inventory, ItemTechnicalNames.Wires));
        Assert.Equal(0, Amount(crafted.Inventory, ItemTechnicalNames.MetalParts));
    }

    private AppliedOperations? Apply(PlayerInventory inventory, AcceptOffer offer, out string rejection)
    {
        InventoryOperationsRequest request = new([offer], "craft-test");
        Assert.True(_rules.TryValidate(request, out IReadOnlyList<InventoryOperation>? operations, out rejection));
        return _rules.Apply(inventory, operations, new Dictionary<string, InventoryItem>(), Etag, Now, Now, out rejection);
    }

    private static PlayerInventory EmptyInventory(OwnedItem[] stash, long[]? unlocks = null) =>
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
            Wallet = [],
            Unlocks = unlocks ?? [],
            Workshop = new PlayerWorkshop([new PlayerStation(WorkshopStationAssetId, 0)]),
        };

    private static OwnedItem Item(string id, string type, long quantity) =>
        new(id, type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, Etag, Now);

    private static long Amount(PlayerInventory inventory, string type) =>
        inventory.Stash.Items.Where(item => item.Type == type).Sum(item => item.Quantity);

    private static void WriteRecipeUnlocksAndOffers(string directory)
    {
        ItemDescription unlock = new(UnlockAssetId, "RecipeUnlock", 1, false, true, [], []);
        File.WriteAllText(Path.Combine(directory, AresContent.RecipeUnlocksFile), JsonSerializer.Serialize(new[] { unlock }, BackendJson.Options));

        string offersPath = Path.Combine(directory, AresContent.WorkshopOffersFile);
        JsonArray groups = JsonNode.Parse(File.ReadAllText(offersPath))!.AsArray();
        groups.Add(JsonNode.Parse(JsonSerializer.Serialize(new
        {
            owner = WorkshopStationAssetId,
            name = "SyntheticCrafting",
            offerType = "Crafting",
            offers = new object[]
            {
                new
                {
                    offerId = UnlockOfferId,
                    title = "Unlock Test Blueprint",
                    orderIndex = 10,
                    cost = Array.Empty<ItemAssetAmount>(),
                    rewards = new[] { new ItemAssetAmount(UnlockAssetId, 1) },
                },
                new
                {
                    offerId = BlueprintRecipeOfferId,
                    title = "Blueprint Wires",
                    orderIndex = 11,
                    isVisible = false,
                    cost = new[] { new ItemAssetAmount(SyntheticHost.Asset(ItemTechnicalNames.MetalParts), 5) },
                    rewards = new[] { new ItemAssetAmount(SyntheticHost.Asset(ItemTechnicalNames.Wires), 1) },
                    requiredItems = new[] { new ItemAssetAmount(UnlockAssetId, 1) },
                },
                new
                {
                    offerId = MultiStackRecipeOfferId,
                    title = "Bulk Wires",
                    orderIndex = 12,
                    cost = new[] { new ItemAssetAmount(SyntheticHost.Asset(ItemTechnicalNames.MetalParts), 2) },
                    rewards = new[] { new ItemAssetAmount(SyntheticHost.Asset(ItemTechnicalNames.Wires), 250) },
                },
            },
        }, BackendJson.Options))!);
        File.WriteAllText(offersPath, groups.ToJsonString());
    }
}
