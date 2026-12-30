using Ares.Common.Game.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary>Validation of the weapon mods a raid result reports for a carried item.</summary>
public sealed class RaidResultModTests
{
    private static readonly string s_ticket = Guid.NewGuid().ToString("D");

    [Fact]
    public void A_carried_weapon_with_valid_mods_is_accepted()
    {
        RaidResults.Validate(Result([Mod(0, "mod-a"), Mod(1, "mod-b")]));
    }

    [Fact]
    public void A_carried_weapon_without_mods_is_accepted()
    {
        RaidResults.Validate(Result([]));
    }

    [Fact]
    public void Two_mods_in_the_same_slot_are_refused()
    {
        Assert.Throws<InvalidDataException>(() => RaidResults.Validate(Result([Mod(0, "mod-a"), Mod(0, "mod-b")])));
    }

    [Fact]
    public void A_mod_with_a_negative_slot_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => RaidResults.Validate(Result([Mod(-1, "mod-a")])));
    }

    [Fact]
    public void A_mod_that_is_not_a_single_item_is_refused()
    {
        CarriedMod stack = new(0, Item("mod-a", amount: 2));
        Assert.Throws<InvalidDataException>(() => RaidResults.Validate(Result([stack])));
    }

    [Fact]
    public void A_mod_with_child_slots_is_refused()
    {
        CarriedMod nested = new(0, Item("mod-a") with { Slots = ["child"] });
        Assert.Throws<InvalidDataException>(() => RaidResults.Validate(Result([nested])));
    }

    [Fact]
    public void A_mod_sharing_the_weapons_id_is_refused()
    {
        CarriedMod same = new(0, Item("gun"));
        Assert.Throws<InvalidDataException>(() => RaidResults.Validate(Result([same])));
    }

    [Fact]
    public void A_carried_item_with_null_mods_list_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => RaidResults.Validate(Result(null!)));
    }

    private static RaidResult Result(IReadOnlyList<CarriedMod> mods) =>
        new(s_ticket, 42, 0, RaidOutcomes.Extracted, [new CarriedItem(CarriedPlaces.MainWeapon, 0, Item("gun")) { Mods = mods }]);

    private static CarriedMod Mod(int slot, string id) => new(slot, Item(id));

    private static InventoryItem Item(string id, long amount = 1) =>
        new(id, 1000, amount, [], 1, 1, "", "", 0);
}
