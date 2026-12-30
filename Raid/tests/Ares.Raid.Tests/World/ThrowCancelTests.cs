using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>The throw of a grenade held ready, cancelled with the secondary control.</summary>
public sealed class ThrowCancelTests
{
    private const ulong Gun = 30;
    private const ulong Unarmed = 34;
    private const ulong Grenade = 36;
    private const ulong Allowed = (1UL << WeaponProtocol.AllowPrimaryBit) | (1UL << FirearmProtocol.AllowSecondaryBit);
    private const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);
    private const ulong CancelPressed = 1UL << WeaponProtocol.SecondaryDownBit;
    private const ulong CancelHeld = CancelPressed | (1UL << WeaponProtocol.SecondaryOldBit);
    private const ulong ToggleCancelPressed = 1UL << FirearmProtocol.ToggleAimDownBit;

    // It is drawn well before this frame.
    private const uint Start = 80;

    [Theory]
    [InlineData(CancelPressed)]
    [InlineData(ToggleCancelPressed)]
    public void Either_secondary_control_cancels_a_grenade_held_ready_and_letting_go_throws_nothing(ulong cancel)
    {
        Raider raider = new();
        raider.Run(Start, Start, Press);
        raider.Run(Start + 1, Start + 9, Hold);
        Assert.Equal(new ItemUseState(raider.Id, true, null), raider.Weapons.UseState);
        uint version = raider.Weapons.Version;

        raider.Run(Start + 10, Start + 10, Hold | cancel);

        // The frame of the press says so, on the item object and on the node every client reads.
        Assert.Equal(new ItemUseState(raider.Id, false, ItemEndUseReason.Cancelled), raider.Weapons.UseState);
        Assert.NotEqual(version, raider.Weapons.Version);
        Assert.False(raider.Weapons.HeldItem.BeingUsed);
        Assert.Equal((1UL, 0UL), (raider.Node(Start + 9, QuickItemNodes.PlainItemNodeUseBitsField), raider.Node(Start + 10, QuickItemNodes.PlainItemNodeUseBitsField)));
        Assert.Equal((ulong)ItemEndUseReason.Cancelled, raider.Node(Start + 10, QuickItemNodes.PlainItemNodeLastEndUseReasonField));
        Assert.Equal((ulong)LastItemUseState.PrimaryUse, raider.Node(Start + 10, QuickItemNodes.PlainItemNodeLastUseStateField));

        // The primary control is still down: that readies nothing, and neither does its release.
        raider.Run(Start + 11, Start + 60, Hold);
        raider.Run(Start + 61, Start + 70, Allowed);
        Assert.Equal(new ItemUseState(raider.Id, false, ItemEndUseReason.Cancelled), raider.Weapons.UseState);
        Assert.Empty(raider.Weapons.TakeThrownGrenades());
        Assert.Equal((0, 2), (raider.Weapons.CompletedItemUses, raider.Left));
        Assert.Equal(Grenade, raider.Node(Start + 70, QuickItemNodes.PlainItemNodeItemInstanceField));
    }

    [Fact]
    public void A_new_press_right_after_a_cancel_readies_and_throws_the_grenade()
    {
        Raider raider = new();
        raider.Run(Start, Start, Press);
        raider.Run(Start + 1, Start + 1, Hold | CancelPressed);
        raider.Run(Start + 2, Start + 2, Allowed | CancelHeld);

        // The secondary control is still down, which cancels nothing a second time.
        raider.Run(Start + 3, Start + 3, Press | CancelHeld);
        raider.Run(Start + 4, Start + 9, Hold | CancelHeld);
        Assert.Equal(new ItemUseState(raider.Id, true, null), raider.Weapons.UseState);
        raider.Run(Start + 10, Start + 10, Allowed);

        Assert.Equal((raider.Id, Start + 10), Thrown(raider));
        Assert.Equal(1, raider.Left);
    }

    [Fact]
    public void The_secondary_control_does_nothing_with_no_grenade_held_ready()
    {
        Raider raider = new();
        raider.Run(Start, Start, Allowed | CancelPressed);
        Assert.Null(raider.Weapons.UseState);

        // Held on, it doesn't cancel the grenade that is readied next either.
        raider.Run(Start + 1, Start + 5, Allowed | CancelHeld);
        raider.Run(Start + 6, Start + 6, Press | CancelHeld);
        raider.Run(Start + 7, Start + 9, Hold | CancelHeld);
        raider.Run(Start + 10, Start + 10, Allowed | CancelHeld);

        Assert.Equal((raider.Id, Start + 10), Thrown(raider));
    }

    [Fact]
    public void Both_controls_pressed_on_one_frame_ready_nothing()
    {
        Raider raider = new();
        raider.Run(Start, Start, Press | CancelPressed);
        Assert.Equal(new ItemUseState(raider.Id, false, ItemEndUseReason.Cancelled), raider.Weapons.UseState);
        Assert.Equal(0UL, raider.Node(Start, QuickItemNodes.PlainItemNodeUseBitsField));

        raider.Run(Start + 1, Start + 5, Hold | CancelHeld);
        raider.Run(Start + 6, Start + 6, Allowed);
        Assert.Empty(raider.Weapons.TakeThrownGrenades());
        Assert.Equal(2, raider.Left);
    }

    [Fact]
    public void A_cancel_on_the_frame_of_the_release_comes_too_late()
    {
        Raider raider = new();
        raider.Run(Start, Start, Press);
        raider.Run(Start + 1, Start + 5, Hold);
        raider.Run(Start + 6, Start + 6, Allowed | CancelPressed);

        Assert.Equal((raider.Id, Start + 6), Thrown(raider));
        Assert.Equal(new ItemUseState(raider.Id, false, ItemEndUseReason.Finished), raider.Weapons.UseState);
    }

    [Fact]
    public void A_cancel_that_is_not_allowed_yet_waits_while_it_is_held()
    {
        const ulong Barred = Hold & ~(1UL << FirearmProtocol.AllowSecondaryBit);
        Raider raider = new();
        raider.Run(Start, Start, Press);
        raider.Run(Start + 1, Start + 1, Barred | CancelPressed);
        raider.Run(Start + 2, Start + 4, Barred | CancelHeld);
        Assert.Equal(new ItemUseState(raider.Id, true, null), raider.Weapons.UseState);

        raider.Run(Start + 5, Start + 5, Hold | CancelHeld);
        Assert.Equal(new ItemUseState(raider.Id, false, ItemEndUseReason.Cancelled), raider.Weapons.UseState);
    }

    private static (Guid Item, uint Frame) Thrown(Raider raider)
    {
        ThrownGrenade thrown = Assert.Single(raider.Weapons.TakeThrownGrenades());
        return (thrown.ItemId, thrown.Frame);
    }

    /// <summary>A raider with two grenades in the belt and one of them in hand.</summary>
    private sealed class Raider
    {
        private readonly RaidInventory _inventory;
        private readonly Dictionary<Guid, ulong> _objects;

        public Raider()
        {
            Assert.SkipWhen(TestGameData.Data.Items.Throwables.IsEmpty, "The game data has no throwables.");
            long asset = TestGameData.Data.Items.Throwables.First(WorldGrenades.IsStandardTimed).AssetId;
            _inventory = new RaidInventory(TestGameData.Items, HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, asset, 2));
            ContainerItem?[] slots = [.. _inventory.Containers[_inventory.Loadout].Items];
            Id = _inventory.Containers[_inventory.Belt].Items[0]!.Id;
            _objects = new Dictionary<Guid, ulong>
            {
                [slots[InventoryBlackboard.Firearm1Slot]!.Id] = Gun,
                [slots[InventoryBlackboard.UnarmedSlot]!.Id] = Unarmed,
                [Id] = Grenade,
            };
            Weapons = new RaidWeapons(_inventory, TestGameData.Data);
            for (uint frame = 30; frame < 40; frame++)
            {
                Weapons.Apply(new WeaponInput(frame, Allowed, 0, 0), _objects);
            }

            Run(40, Start - 1, Allowed);
        }

        public Guid Id { get; }

        public RaidWeapons Weapons { get; }

        public int Left => _inventory.Containers[_inventory.Belt].Items.FirstOrDefault(item => item?.Id == Id)?.Amount ?? 0;

        public void Run(uint from, uint to, ulong flags)
        {
            for (uint frame = from; frame <= to; frame++)
            {
                Weapons.Apply(new WeaponInput(frame, flags, Grenade, 1), _objects);
            }
        }

        public ulong Node(uint frame, int field)
        {
            PendulumVariable node = Weapons.Variables(frame, _objects).Single(variable => variable.DescriptorId == QuickItemNodes.PlainItemNodeDescriptor);
            return PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[field], PendulumCodec.Default.Value(node.DescriptorId, node.Values));
        }
    }
}
