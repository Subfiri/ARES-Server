using Ares.Common.Game.Loot;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;

namespace Ares.Common.Tests;

public sealed class ArcLootEdgeTests
{
    private static ItemDefinition Item(string name, long id) => new(
        UsableIndex: 0,
        TechnicalName: name,
        DataAsset: $"/Game/Items/{name}.{name}",
        AssetId: id,
        BaseAssetId: id,
        QualityAssetIds: [],
        Category: default,
        Rarity: ItemRarity.Common,
        MaxStack: 10,
        Weight: 1,
        HasDurability: false,
        Unique: false,
        HasChildSlots: false,
        ItemTypeTags: [],
        DropTags: [],
        Tags: [],
        LootPlacements: [],
        LootAvoidGroups: [],
        ItemClass: "",
        EquipSeconds: 0,
        UnequipSeconds: 0,
        UnequipToItemsSeconds: 0,
        ReEquipFromItemSeconds: 0);

    private static LootListItem Entry(string name, long id, double weight, int min = 1, int max = 1) =>
        new(Item(name, id), weight, new LootRange(min, max));

    [Fact]
    public void Roll_filters_out_non_finite_and_non_positive_extra_weights()
    {
        ArcLootList list = new(
            Guaranteed: [Entry("guaranteed", 1, 1, 2, 2)],
            ExtraStacks: new LootRange(3, 3),
            Extra:
            [
                Entry("nan", 2, double.NaN),
                Entry("inf", 3, double.PositiveInfinity),
                Entry("zero", 4, 0),
                Entry("neg", 5, -1),
                Entry("valid", 6, 1.5, 1, 1),
            ]);

        IReadOnlyList<(ItemDefinition Item, int Amount)> rolled = list.Roll(new Random(42));

        Assert.Equal(2, rolled.Count);
        Assert.Equal(("guaranteed", 2), (rolled[0].Item.TechnicalName, rolled[0].Amount));
        Assert.Equal(("valid", 1), (rolled[1].Item.TechnicalName, rolled[1].Amount));
    }

    [Fact]
    public void Roll_returns_only_guaranteed_when_all_extra_weights_are_invalid()
    {
        ArcLootList list = new(
            Guaranteed: [Entry("guaranteed", 1, 1)],
            ExtraStacks: new LootRange(2, 4),
            Extra:
            [
                Entry("nan", 2, double.NaN),
                Entry("zero", 3, 0),
                Entry("inf", 4, double.PositiveInfinity),
            ]);

        IReadOnlyList<(ItemDefinition Item, int Amount)> rolled = list.Roll(new Random(7));

        (ItemDefinition item, int amount) = Assert.Single(rolled);
        Assert.Equal("guaranteed", item.TechnicalName);
        Assert.Equal(1, amount);
    }

    [Fact]
    public void Roll_draws_unique_extra_items_and_rejects_null_random()
    {
        ArcLootList list = new(
            Guaranteed: [],
            ExtraStacks: new LootRange(3, 3),
            Extra: [Entry("a", 1, 1), Entry("b", 2, 2), Entry("c", 3, 3)]);

        Assert.Throws<ArgumentNullException>(() => list.Roll(null!));

        IReadOnlyList<(ItemDefinition Item, int Amount)> rolled = list.Roll(new Random(123));
        Assert.Equal(3, rolled.Count);
        Assert.Equal(3, rolled.Select(r => r.Item.AssetId).Distinct().Count());
    }

    [Fact]
    public void Settings_of_selects_arc_list_other_parts_or_default()
    {
        ArcLootList fallback = new([], new LootRange(0, 0), []);
        ArcLootList otherPart = new([Entry("other", 10, 1)], new LootRange(0, 0), []);
        ArcLootList wasp = new([Entry("wasp", 11, 1)], new LootRange(0, 0), []) { OtherParts = otherPart };
        ArcLootList pop = new([Entry("pop", 12, 1)], new LootRange(0, 0), []);

        ArcLootSettings settings = new(
            Enabled: true,
            OpenSeconds: 0.5,
            RevealDelaySeconds: 1,
            RemoveEmptiedSeconds: 30,
            Default: fallback,
            Arcs: new Dictionary<string, ArcLootList> { ["Wasp"] = wasp, ["Pop"] = pop });

        Assert.Same(wasp, settings.Of("Wasp"));
        Assert.Same(otherPart, settings.Of("Wasp", part: 1));
        Assert.Same(pop, settings.Of("Pop"));
        Assert.Same(fallback, settings.Of("Pop", part: 1));
        Assert.Same(fallback, settings.Of("Unknown"));
    }
}
