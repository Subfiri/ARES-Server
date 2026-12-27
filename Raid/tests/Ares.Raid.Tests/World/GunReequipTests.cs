using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>The gun a raider puts away for the Raider Tool of an interaction, and its way back into the hands.</summary>
public sealed class GunReequipTests
{
    private const int PressWithTool = PendulumInput.PressRequest | PendulumInput.EquipToolRequestFlag;
    private const int PressWithGun = PressWithTool | PendulumInput.SwitchedFromWeaponFlag;

    private readonly ScriptedPlayer _session = new(loadout: WeaponTests.WithWeapons(secondary: Asset("DA_Item_Pistol_01")));
    private readonly LootContainer _container;
    private uint _frame;
    private double _at;

    /// <summary>A raider with a gun in hand at a container that takes the tool to open.</summary>
    public GunReequipTests()
    {
        _container = LootTests.Cabinet(_session);
        (_frame, _at) = LootTests.Reach(_session, _container);
        Assert.NotNull(Weapons.Firearm);
    }

    private RaidWeapons Weapons => _session.Member.Weapons;

    private RaidInventory Inventory => _session.Member.Inventory;

    [Fact]
    public void The_gun_comes_back_once_the_searched_container_is_closed()
    {
        string? gun = Weapons.Firearm;
        Search(PressWithGun);
        Run(1);
        Assert.Null(Weapons.Firearm);
        Run(12);
        Assert.NotNull(Inventory.OpenLoot);
        Assert.Null(Weapons.Firearm);

        Close();
        Run(3);
        Assert.Null(Inventory.OpenLoot);
        Assert.Equal(gun, Weapons.Firearm);
    }

    [Fact]
    public void The_gun_comes_back_from_a_search_that_is_broken_off()
    {
        string? gun = Weapons.Firearm;
        Search(PressWithGun);
        Run(1.5);
        Assert.Null(Weapons.Firearm);

        // Walking away ends the search.
        _session.Input(_frame, ++_frame, focus: _container.Interaction, position: _container.Prompt, forward: 1);
        Run(3);
        Assert.Null(Inventory.OpenLoot);
        Assert.Equal(1, _session.Channels.CancelledSearches);
        Assert.Equal(gun, Weapons.Firearm);
    }

    [Fact]
    public void Another_gun_chosen_while_the_tool_is_drawn_is_the_one_that_comes()
    {
        string? gun = Weapons.Firearm;
        Search(PressWithGun);
        while (Weapons.Firearm is not null)
        {
            Run(0.1);
        }

        Equip(InventoryBlackboard.Firearm2Slot, 2);
        _session.Input(_frame, ++_frame, focus: _container.Interaction, position: _container.Prompt, forward: 1);
        Run(3);
        Assert.Equal(1, _session.Channels.CancelledSearches);
        Assert.NotNull(Weapons.Firearm);
        Assert.NotEqual(gun, Weapons.Firearm);
    }

    [Fact]
    public void A_raider_who_had_the_tool_out_already_keeps_it()
    {
        Equip(InventoryBlackboard.MeleeSlot);
        Run(3);
        Assert.Null(Weapons.Firearm);
        Search(PendulumInput.PressRequest);
        Run(12);
        Assert.NotNull(Inventory.OpenLoot);

        Close();
        Run(3);
        Assert.Null(Weapons.Firearm);
    }

    [Fact]
    public void A_gun_comes_back_into_hands_that_take_up_an_object_right_after_the_search()
    {
        string? gun = Weapons.Firearm;
        int crate = _session.Raid.Carryables.Place(_session.Raid.Carryables.Definitions.Keys.First(), _container.Prompt, default, default, 0)!.Index;
        Search(PressWithGun);
        Run(12);
        Close();
        _session.Service(_at += 0.05);
        ulong pickUp = CarryableBunches.CarryInteraction(crate);
        _session.Input(_frame, ++_frame, pickUp, pickUp, _container.Prompt);
        _session.Service(_at += 0.05);
        Run(3);
        Assert.Equal((crate, gun), (_session.Raid.Carryables.Hands(_session.Member.Id).Object, Weapons.Firearm));
    }

    [Fact]
    public void A_gun_dropped_during_the_search_does_not_come_back()
    {
        Search(PressWithGun);
        Run(12);
        ContainerItem gun = Inventory.Containers[Inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        Assert.True(Inventory.Apply(new InventoryCommand(InventoryCommandType.DropItem,
            new ItemContainerSlot(new ItemContainerHandle(Inventory.Loadout, 0), InventoryBlackboard.Firearm1Slot), default, gun.Amount, default)));
        Close();
        Run(3);
        Assert.Null(Weapons.Firearm);
    }

    private static long Asset(string name)
    {
        ItemDefinition gun = TestGameData.Data.Items.ByTechnicalName[name];
        return gun.QualityAssetIds.Count > 0 ? gun.QualityAssetIds[0] : gun.AssetId;
    }

    // Presses on the container; a press that takes the tool out comes with the client's request for the tool.
    private void Search(int request)
    {
        if ((request & PendulumInput.EquipToolRequestFlag) != 0)
        {
            Equip(InventoryBlackboard.MeleeSlot);
        }

        _session.Input(_frame, ++_frame, _container.Interaction, _container.Interaction, _container.Prompt, request: request);
        _session.Service(_at);
        Assert.Equal(1, _session.Channels.LootSearches);
    }

    // The client's looting menu closed.
    private void Close() => _session.Input(_frame, ++_frame, 0, _container.Interaction, _container.Prompt, request: PendulumInput.LootingMenuClosedRequest);

    private void Equip(int slot, byte change = 1) =>
        _session.Equip(_frame + 1, _session.Player.HeldItems[Inventory.Containers[Inventory.Loadout].Items[slot]!.Id], change);

    private void Run(double seconds)
    {
        for (double end = _at + seconds; _at < end; _at += 0.1)
        {
            _session.Input(_frame, _frame + 3, focus: _container.Interaction, position: _container.Prompt);
            _frame += 3;
            _session.Service(_at);
        }
    }
}
