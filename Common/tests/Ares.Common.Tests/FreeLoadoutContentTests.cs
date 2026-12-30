using Ares.Common.Game.Content;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary>Validation and deterministic behavior of <see cref="FreeLoadoutContent"/>, <see cref="FreeLoadoutRules"/>, and <see cref="WorkshopContent.ShownSlot"/>.</summary>
public sealed class FreeLoadoutContentTests
{
    private static AresContentException Invalid(string message) => new($"{AresContent.FreeLoadoutFile}: {message}");

    private static FreeLoadoutKit Kit(string weapon, int weight) => new(weapon, [new FreeLoadoutItem("Ammo", 10)], [], weight);

    [Fact]
    public void Rules_accepts_a_valid_document_and_preserves_fields()
    {
        FreeLoadoutDocument document = new(
            "Augment_Free",
            "Shield_Light",
            [
                new FreeLoadoutKitDocument("Weapon_A", [new FreeLoadoutItemDocument("Ammo_A", 20)], [new FreeLoadoutItemDocument("Bandage", 2)], 2),
                new FreeLoadoutKitDocument("Weapon_B", [], [], 3),
            ]);

        FreeLoadoutRules rules = FreeLoadoutContent.Rules(document, Invalid);

        Assert.Equal("Augment_Free", rules.Augment);
        Assert.Equal("Shield_Light", rules.Shield);
        Assert.Equal(2, rules.Kits.Count);
        Assert.Equal("Weapon_A", rules.Kits[0].Weapon);
        Assert.Equal(20, Assert.Single(rules.Kits[0].Backpack).Quantity);
        Assert.Equal(2, Assert.Single(rules.Kits[0].QuickUse).Quantity);
        Assert.Equal(3, rules.Kits[1].Weight);
    }

    [Theory]
    [InlineData("", "Shield", "Weapon", 1, "augment and shield")]
    [InlineData("Augment", " ", "Weapon", 1, "augment and shield")]
    [InlineData("Augment", "Shield", "", 1, "weapon")]
    [InlineData("Augment", "Shield", "Weapon", 0, "positive weight")]
    [InlineData("Augment", "Shield", "Weapon", -5, "positive weight")]
    public void Rules_rejects_invalid_names_or_weights(string augment, string shield, string weapon, int weight, string expected)
    {
        FreeLoadoutDocument document = new(augment, shield, [new FreeLoadoutKitDocument(weapon, [], [], weight)]);

        AresContentException error = Assert.Throws<AresContentException>(() => FreeLoadoutContent.Rules(document, Invalid));

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rules_rejects_empty_kits_null_entries_and_weight_overflow()
    {
        Assert.Throws<AresContentException>(() => FreeLoadoutContent.Rules(new FreeLoadoutDocument("A", "S", []), Invalid));
        Assert.Throws<AresContentException>(() => FreeLoadoutContent.Rules(new FreeLoadoutDocument("A", "S", [null!]), Invalid));
        Assert.Throws<AresContentException>(() => FreeLoadoutContent.Rules(
            new FreeLoadoutDocument("A", "S", [new FreeLoadoutKitDocument("W", null!, [], 1)]), Invalid));
        Assert.Throws<AresContentException>(() => FreeLoadoutContent.Rules(
            new FreeLoadoutDocument("A", "S", [new FreeLoadoutKitDocument("W", [null!], [], 1)]), Invalid));
        Assert.Throws<AresContentException>(() => FreeLoadoutContent.Rules(
            new FreeLoadoutDocument("A", "S", [new FreeLoadoutKitDocument("W", [], [new FreeLoadoutItemDocument(" ", 1)], 1)]), Invalid));
        Assert.Throws<AresContentException>(() => FreeLoadoutContent.Rules(
            new FreeLoadoutDocument("A", "S", [new FreeLoadoutKitDocument("W1", [], [], int.MaxValue), new FreeLoadoutKitDocument("W2", [], [], 1)]), Invalid));
    }

    [Theory]
    [InlineData(0, "W1")]
    [InlineData(1, "W1")]
    [InlineData(2, "W2")]
    [InlineData(4, "W2")]
    [InlineData(5, "W3")]
    public void RollKit_picks_deterministically_by_weight(int roll, string expectedWeapon)
    {
        FreeLoadoutRules rules = new("Augment", "Shield", [Kit("W1", 2), Kit("W2", 3), Kit("W3", 1)]);

        FreeLoadoutKit picked = rules.RollKit(total =>
        {
            Assert.Equal(6, total);
            return roll;
        });

        Assert.Equal(expectedWeapon, picked.Weapon);
    }

    [Fact]
    public void RollKit_guards_empty_non_positive_and_overflowing_weights()
    {
        Assert.Throws<InvalidOperationException>(() => new FreeLoadoutRules("A", "S", []).RollKit(_ => 0));
        Assert.Throws<InvalidOperationException>(() => new FreeLoadoutRules("A", "S", [Kit("W1", 0)]).RollKit(_ => 0));
        Assert.Throws<InvalidOperationException>(() => new FreeLoadoutRules("A", "S", [Kit("W1", int.MaxValue), Kit("W2", 1)]).RollKit(_ => 0));
    }

    [Theory]
    [InlineData(-1, -1)]
    [InlineData(-100, -1)]
    [InlineData(0, 0)]
    public void Workshop_ShownSlot_rejects_negative_slot_indices_without_station_order(int slot, int expected)
    {
        WorkshopDocument document = new(
            RootAssetId: 1,
            RoomSlotAssetId: 2,
            RoomAssetId: 3,
            StartingStations: [10],
            Currencies: [],
            Definitions:
            [
                new ItemDescription(1, "Root", 1, false, false, [], []) { SlotConfig = new StructuralItemSlots([2]) },
                new ItemDescription(2, "RoomSlot", 1, false, false, [], []) { SlotConfig = new SingleItemSlot([3], true, 3) },
                new ItemDescription(3, "Room", 1, false, false, [], []) { SlotConfig = new ItemSlotArray(4, 2) },
                new ItemDescription(4, "StationSlot", 1, false, false, [], []) { SlotConfig = new SingleItemSlot([10], false, 0) },
                new ItemDescription(10, "Station", 1, false, false, [], []) { SlotConfig = new NoItemSlots() },
            ]);

        WorkshopContent workshop = new(document, message => new AresContentException($"{AresContent.WorkshopFile}: {message}"));

        Assert.Equal(expected, workshop.ShownSlot(10, slot));
        Assert.Equal(-1, workshop.ShownSlot(10, workshop.StationSlots));
    }

    [Fact]
    public void Shipped_free_loadout_passes_validation()
    {
        FreeLoadoutRules shipped = ShippedContent.Value.FreeLoadout;

        Assert.NotEmpty(shipped.Kits);
        Assert.All(shipped.Kits, kit => Assert.True(kit.Weight > 0));
        Assert.NotNull(shipped.RollKit(_ => 0));
    }
}
