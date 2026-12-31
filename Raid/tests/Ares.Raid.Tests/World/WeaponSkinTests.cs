using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Raid.World;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>The skin a weapon wears in a raid: every client sees the same one, and it stays on the weapon wherever that goes.</summary>
public sealed class WeaponSkinTests
{
    private static LoadoutDefinitions Rules => TestGameData.Items.Definitions;

    private static long Ferro => TestGameData.Items.FerroI.AssetId;

    [Fact]
    public void A_brought_skin_shows_in_the_inventory_and_in_the_hands_and_comes_home_with_its_identity()
    {
        // Not the first skin: an index that is always 0 would pass for it.
        long skin = Rules.Skins.SlotOf(Ferro)!.Skins[^1];
        byte index = Rules.Skins.IndexOf(Ferro, skin);
        Assert.InRange(index, 1, ItemSkinCatalog.NoSkinIndex - 1);
        (PlayerLoadout loadout, InventoryItem worn) = Wearing(WeaponTests.WithWeapons(), skin);

        RaidInventory inventory = new(TestGameData.Items, loadout);

        Assert.Equal(new ContainerItemSkin(Guid.Parse(worn.InstanceId), skin, index), Gun(inventory).Skin);
        Assert.Equal(index, SentIndex(inventory));
        Assert.Equal(index, HandsIndex(inventory));
        InventoryItem home = MainWeapon(inventory).Skin!;
        Assert.Equal((worn.InstanceId, skin, 1L), (home.InstanceId, home.GameAssetId, home.Amount));
    }

    [Fact]
    public void A_weapon_without_a_skin_shows_its_own_look()
    {
        RaidInventory inventory = new(TestGameData.Items, WeaponTests.WithWeapons());

        Assert.Null(Gun(inventory).Skin);
        Assert.Null(SentIndex(inventory));
        Assert.Equal(-1, HandsIndex(inventory));
        Assert.Null(MainWeapon(inventory).Skin);
    }

    [Fact]
    public void No_index_is_ever_given_for_a_skin_a_weapon_cannot_wear()
    {
        Assert.Equal(ItemSkinCatalog.NoSkinIndex, Rules.Skins.IndexOf(Ferro, null));
        Assert.Equal(ItemSkinCatalog.NoSkinIndex, Rules.Skins.IndexOf(Ferro, 123_456_789));
        long unfitting = Rules.Skins.All.First(skin => !Rules.Skins.SlotOf(Ferro)!.Skins.Contains(skin.AssetId)).AssetId;
        Assert.Equal(ItemSkinCatalog.NoSkinIndex, Rules.Skins.IndexOf(Ferro, unfitting));

        // Host never hands such a skin over; a loadout that holds one is refused rather than sent on.
        Assert.Throws<WorldPreparationException>(() => new RaidInventory(TestGameData.Items, Wearing(WeaponTests.WithWeapons(), unfitting).Loadout));
        Assert.Throws<WorldPreparationException>(() => new RaidInventory(TestGameData.Items, Wearing(WeaponTests.WithWeapons(), 123_456_789).Loadout));
    }

    [Fact]
    public void A_skin_stays_on_a_weapon_that_is_put_away_looted_and_taken_home_by_another()
    {
        long skin = Rules.Skins.SlotOf(Ferro)!.Skins[^1];
        (PlayerLoadout loadout, InventoryItem worn) = Wearing(WeaponTests.WithWeapons(), skin);
        RaidInventory owner = new(TestGameData.Items, loadout);
        LootStates states = new ScriptedPlayer().Raid.LootStates;
        states.Store(0, [null]);
        int loot = owner.OpenWorldContainer(states.Items(0), TestGameData.Items.UnitWeights);
        Assert.True(owner.Apply(ShieldTests.Swap(owner.Loadout, InventoryBlackboard.Firearm1Slot, loot, 0)));
        states.Store(0, owner.CloseWorldContainer());
        Assert.DoesNotContain(owner.CarriedHome(RaidOutcomes.Extracted), item => item.Skin is not null);

        RaidInventory finder = new(TestGameData.Items, InventoryTests.StandardLoadout());
        loot = finder.OpenWorldContainer(states.Items(0), TestGameData.Items.UnitWeights);
        Assert.Equal(skin, finder.LootItems[0]!.Skin!.AssetId);
        Assert.True(finder.Apply(ShieldTests.Swap(loot, 0, finder.Loadout, InventoryBlackboard.Firearm1Slot)));
        states.Store(0, finder.CloseWorldContainer());

        Assert.Equal(Rules.Skins.IndexOf(Ferro, skin), HandsIndex(finder));
        InventoryItem home = MainWeapon(finder).Skin!;
        Assert.Equal((worn.InstanceId, skin), (home.InstanceId, home.GameAssetId));
    }

    // The loadout with its Ferro wearing the skin.
    private static (PlayerLoadout Loadout, InventoryItem Skin) Wearing(PlayerLoadout loadout, long skinAsset)
    {
        InventoryItem skin = new(Guid.NewGuid().ToString("D"), skinAsset, 1, [], 1, 1, "", "skin-test", 0);
        string slot = loadout.Items.Single(item => item.GameAssetId == Ferro).Slots[^1];
        Assert.Equal(Rules.SkinSlot(Ferro), loadout.Items.Single(item => item.InstanceId == slot).GameAssetId);
        return (loadout with { Items = [.. loadout.Items.Select(item => item.InstanceId == slot ? item with { Slots = [skin.InstanceId] } : item), skin] }, skin);
    }

    private static ContainerItem Gun(RaidInventory inventory) => inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;

    // The skin index the inventory sends for the gun, null when it sends none.
    private static int? SentIndex(RaidInventory inventory)
    {
        PendulumArrayValue slots = ItemContainerState.Encode([new ItemContainerState(0, [Gun(inventory) with { ModContainerId = null }])]).Values
            .OfType<PendulumArrayValue>().Single(value => value.Field == InventoryBlackboard.SlotsField);
        return (int?)slots.Elements.Single().Values.OfType<PendulumIntegerValue>().SingleOrDefault(value => value.Field == InventoryBlackboard.SkinIndexField)?.Value;
    }

    // The skin index the gun in the hands sends to every client; -1 for its own look.
    private static int HandsIndex(RaidInventory inventory)
    {
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        weapons.Apply(new WeaponInput(30, 0, 0, 0));
        PendulumVariable node = weapons.Variables(30).Single(item => item.Slot == WeaponProtocol.FirstWeaponSlot);
        ulong sent = PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[WeaponProtocol.WeaponVisualIndexField],
            PendulumCodec.Default.Value(node.DescriptorId, node.Values));
        return (int)((long)sent - 0x80000000L);
    }

    // The gun an extraction carries home, in a report Host accepts.
    private static CarriedItem MainWeapon(RaidInventory inventory)
    {
        IReadOnlyList<CarriedItem> home = inventory.CarriedHome(RaidOutcomes.Extracted);
        RaidResults.Validate(new RaidResult(Guid.NewGuid().ToString("D"), 42, 7, RaidOutcomes.Extracted, home));
        return home.Single(item => item.Place == CarriedPlaces.MainWeapon);
    }
}
