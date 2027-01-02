using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Raid.World.Inventory;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>The items built into augments: in reach from the start of the raid, fixed in their slot and gone with the raid.</summary>
public sealed class IntegratedItemTests
{
    private const string Binoculars = "DA_Item_IntegratedBinoculars";
    private const string Defibrillator = "DA_Item_IntegratedDefibrillator";
    private const string ShieldRecharger = "DA_Item_IntegratedShieldRepair";
    private const string BinocularsAugment = "DA_Item_Augment_Looting_T3_Cautious";
    private const string DefibrillatorAugment = "DA_Item_Augment_Raider_T4_Revival";
    private const string ShieldRechargerAugment = "DA_Item_Augment_Utility_T3_Defensive";

    [RealDataTheory]
    [InlineData(BinocularsAugment, Binoculars)]
    [InlineData(DefibrillatorAugment, Defibrillator)]
    [InlineData(ShieldRechargerAugment, ShieldRecharger)]
    public void An_augment_brings_its_item_into_the_raid(string augment, string item)
    {
        RaidInventory inventory = Wearing(augment);

        ContainerItem builtIn = Assert.Single(inventory.Containers[inventory.Auxiliary].Items)!;
        Assert.Equal((item, 1, 1.0), (TestGameData.Data.Items.All[builtIn.AssetIndex].TechnicalName, builtIn.Amount, builtIn.Durability));
        Assert.True(inventory.IsBuiltIn(builtIn.Id));
        Assert.Equal(Wearing("DA_Item_Augment_Looting_T1").Weight, inventory.Weight, precision: 6);
    }

    [RealDataFact]
    public void Only_three_augments_have_an_item_built_in()
    {
        SkipWithoutBuiltInItems();

        Assert.Equal([BinocularsAugment, DefibrillatorAugment, ShieldRechargerAugment],
            TestGameData.Data.Items.Augments.Where(augment => augment.IntegratedItemAssetIds.Count > 0).Select(augment => augment.TechnicalName).Order(StringComparer.Ordinal));
    }

    [RealDataFact]
    public void A_built_in_item_stays_in_its_slot()
    {
        RaidInventory inventory = Wearing(DefibrillatorAugment);
        ContainerItem builtIn = inventory.Containers[inventory.Auxiliary].Items[0]!;

        InventoryCommand away = ShieldTests.Swap(inventory.Auxiliary, 0, inventory.Backpack, 0);
        InventoryCommand into = ShieldTests.Swap(inventory.Backpack, 3, inventory.Auxiliary, 0);
        InventoryCommand[] refused =
        [
            away,
            into,
            away with { Type = InventoryCommandType.SplitItems, Amount = 1 },
            into with { Type = InventoryCommandType.SplitItems, Amount = 1 },
            away with { Type = InventoryCommandType.DropItem },
            away with { Type = InventoryCommandType.DropPartialItem, Amount = 1 },
        ];
        Assert.All(refused, command =>
        {
            Assert.False(inventory.Apply(command, out string? rejection));
            Assert.Equal("built into the augment", rejection);
        });
        Assert.False(inventory.Salvage(builtIn.Id, _ => []));
        inventory.Rob();

        Assert.Equal([builtIn], inventory.Containers[inventory.Auxiliary].Items);
        Assert.False(inventory.TryTakeDropped(out _));
    }

    [RealDataTheory]
    [InlineData(BinocularsAugment)]
    [InlineData(DefibrillatorAugment)]
    [InlineData(ShieldRechargerAugment)]
    public void A_built_in_item_neither_comes_home_nor_lies_on_the_body(string augment)
    {
        RaidInventory inventory = Wearing(augment);
        ContainerItem builtIn = inventory.Containers[inventory.Auxiliary].Items[0]!;

        Assert.All((string[])[RaidOutcomes.Extracted, RaidOutcomes.Returned, RaidOutcomes.Lost], outcome =>
            Assert.DoesNotContain(inventory.CarriedHome(outcome), item => item.Place == CarriedPlaces.Auxiliary));
        Assert.DoesNotContain(inventory.DeathDrops(TestGameData.Data.PlayerDowned, TestGameData.Data.Items, keepSafePocket: false),
            item => item.AssetIndex == builtIn.AssetIndex);
    }

    [RealDataFact]
    public void The_built_in_shield_recharger_is_drawn_and_used_and_stays()
    {
        const ulong Handle = 36;
        const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
        const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
        const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);
        const uint Start = 80;
        RaidInventory inventory = Wearing(ShieldRechargerAugment);
        ContainerItem builtIn = inventory.Containers[inventory.Auxiliary].Items[0]!;
        inventory.SetShieldHealth(1);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [builtIn.Id] = Handle };
        for (uint frame = 1; frame < Start; frame++)
        {
            weapons.Apply(new WeaponInput(frame, Allowed, Handle, 1), objects);
        }

        weapons.Apply(new WeaponInput(Start, Press, Handle, 1), objects);
        for (uint frame = Start + 1; frame < Start + 1000 && weapons.CompletedItemUses == 0; frame++)
        {
            weapons.Apply(new WeaponInput(frame, Hold, Handle, 1), objects);
        }

        CompletedUse use = Assert.Single(weapons.TakeCompletedUses());
        Assert.Equal((ShieldRecharger, builtIn.Id), (use.Item.TechnicalName, use.ItemId));
        Assert.Equal([builtIn], inventory.Containers[inventory.Auxiliary].Items);
    }

    private static RaidInventory Wearing(string augment)
    {
        SkipWithoutBuiltInItems();
        return new RaidInventory(TestGameData.Items, ShieldTests.WithShield(TestGameData.Data.Items.AugmentsByTechnicalName[augment].AssetId));
    }

    private static void SkipWithoutBuiltInItems() =>
        Assert.SkipWhen(TestGameData.Data.Items.Augments.All(augment => augment.IntegratedItemAssetIds.Count == 0),
            "The game data was extracted before it held the items built into augments.");
}
