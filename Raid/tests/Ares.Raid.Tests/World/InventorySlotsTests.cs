using Ares.Common.Game.Inventory;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>The slots and pages of guns and quick-use items, which must never overlap in the character state.</summary>
public sealed class InventorySlotsTests
{
    private const int First = WeaponProtocol.FirstWeaponSlot;
    private const int Page = WeaponProtocol.FirstWeaponPosition;

    private static readonly FirearmNodeLayout s_large = new(0, 4, []);

    [Fact]
    public void A_large_gun_moves_what_follows_it()
    {
        InventorySlots slots = new();
        slots.SetGun(0, FirearmNodes.Plain);
        slots.SetGun(1, FirearmNodes.Plain);
        int item = slots.Allocate(pages: 2, frame: 10, _ => false);
        int other = slots.Allocate(pages: 1, frame: 10, slot => slot == item);
        Assert.Equal((First + 2, First + 3), (item, other));
        Assert.Equal((Page, Page + 1, Page + 2, Page + 4), (slots.GunPosition(0), slots.GunPosition(1), slots.ItemPosition(item), slots.ItemPosition(other)));

        slots.SetGun(0, s_large);
        Assert.Equal((Page, Page + 4, Page + 5, Page + 7), (slots.GunPosition(0), slots.GunPosition(1), slots.ItemPosition(item), slots.ItemPosition(other)));
    }

    [Fact]
    public void Without_a_gun_an_item_leaves_the_page_of_the_first_weapon_slot_alone()
    {
        InventorySlots slots = new();
        int item = slots.Allocate(pages: 1, frame: 10, _ => false);
        int next = slots.Allocate(pages: 1, frame: 10, slot => slot == item);
        Assert.Equal((First + 1, Page + 1, First + 2, Page + 2), (item, slots.ItemPosition(item), next, slots.ItemPosition(next)));
    }

    [Fact]
    public void Nothing_shares_a_page_while_a_raider_without_a_gun_uses_up_an_item_and_draws_another()
    {
        const ulong Unarmed = 34;
        const ulong UsedUp = 36;
        const ulong Next = 38;
        PlayerLoadout loadout = InventoryTests.StandardLoadout();
        for (int slot = 0; slot < 2; slot++)
        {
            string name = TestGameData.Data.Items.HealingItems[slot].TechnicalName;
            loadout = HealingItemUseTests.AddBeltItem(loadout, slot, TestGameData.Data.Items.ByTechnicalName[name].AssetId, 1);
        }

        RaidInventory inventory = new(TestGameData.Items, loadout);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Guid usedUp = inventory.Containers[inventory.Belt].Items[0]!.Id;
        Dictionary<Guid, ulong> objects = new()
        {
            [inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.UnarmedSlot]!.Id] = Unarmed,
            [usedUp] = UsedUp,
            [inventory.Containers[inventory.Belt].Items[1]!.Id] = Next,
        };
        List<bool> held = [];
        for (uint frame = 30; frame < 240; frame++)
        {
            if (frame == 100)
            {
                Assert.True(inventory.TakeFrom(usedUp, 1));
            }

            weapons.Apply(frame switch
            {
                < 40 => new WeaponInput(frame, 0, 0, 0),
                < 100 => new WeaponInput(frame, 0, UsedUp, 1),
                < 140 => new WeaponInput(frame, 0, Unarmed, 2),
                < 200 => new WeaponInput(frame, 0, Next, 3),
                _ => new WeaponInput(frame, 0, Unarmed, 4),
            }, objects);
            if (weapons.HoldsFrames(frame))
            {
                continue;
            }

            PendulumSlot[] slots = [.. PawnBlackboardFrames.State(TestGameData.Data, frame, new PawnMotion(default), 0, weapons: weapons.Variables(frame, objects),
                emptySlots: weapons.EmptyItemSlots(frame)).Values];
            int[] pages = [.. slots.SelectMany(slot => Enumerable.Range(slot.Position, slot.Size))];
            Assert.Equal(pages.Distinct().Order(), pages.Order());
            Assert.Contains(slots, slot => slot is { Slot: First, Position: Page, DescriptorId: WeaponProtocol.WeaponDescriptor });
            bool holds = slots.Any(slot => slot is { Slot: > First, DescriptorId: QuickItemNodes.PlainItemNodeDescriptor });
            if (held.Count == 0 || held[^1] != holds)
            {
                held.Add(holds);
            }
        }

        // The first item, nothing once it is used up, then the second one.
        Assert.Equal([false, true, false, true], held);
    }

    [Fact]
    public void An_emptied_slot_keeps_its_pages()
    {
        InventorySlots slots = new();
        slots.SetGun(0, s_large);
        slots.SetGun(1, FirearmNodes.Plain);
        slots.SetGun(0, null);

        Assert.False(slots.HoldsGun(First));
        Assert.Equal(Page + 4, slots.GunPosition(1));
        int item = slots.Allocate(pages: 1, frame: 10, _ => false);
        Assert.Equal(Page + 5, slots.ItemPosition(item));
        Assert.Equal((item, Page + 5, 1), Assert.Single(slots.Empty(10, _ => false)) is var empty ? (empty.Slot, empty.Position, empty.Size) : default);
        Assert.Empty(slots.Empty(9, _ => false));
        Assert.Empty(slots.Empty(10, slot => slot == item));
    }

    [Fact]
    public void A_gun_takes_the_slot_of_an_item_that_had_it()
    {
        InventorySlots slots = new();
        slots.SetGun(0, FirearmNodes.Plain);
        int item = slots.Allocate(pages: 1, frame: 10, _ => false);
        int next = slots.Allocate(pages: 1, frame: 10, slot => slot == item);
        Assert.Equal((First + 1, First + 2), (item, next));

        slots.SetGun(1, s_large);
        Assert.True(slots.HoldsGun(item));
        Assert.Equal(Page + 5, slots.ItemPosition(next));
        Assert.Equal(next, Assert.Single(slots.Empty(10, _ => false)).Slot);
    }

    [Fact]
    public void An_item_reuses_only_a_free_slot_of_its_size()
    {
        InventorySlots slots = new();
        slots.SetGun(0, FirearmNodes.Plain);
        int large = slots.Allocate(pages: 2, frame: 10, _ => false);
        int small = slots.Allocate(pages: 1, frame: 20, _ => false);

        Assert.NotEqual(large, small);
        Assert.Equal(large, slots.Allocate(pages: 2, frame: 30, _ => false));
        Assert.Equal(small, slots.Allocate(pages: 1, frame: 30, _ => false));
    }
}
