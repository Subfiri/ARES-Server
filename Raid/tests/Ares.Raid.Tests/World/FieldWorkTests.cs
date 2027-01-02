using Ares.Common.Game.Inventory;
using Ares.Common.Game.Skills;
using Ares.Common.Testing;
using Ares.Raid.Transport;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Crafting, salvaging and repairing during a raid: what each takes and gives, who may do it, and what the clients are shown.</summary>
public sealed class FieldWorkTests
{
    private const string Unlock = GameNames.FieldWorkTags.UnlockCrafting;

    private static FieldWorkRules Rules => TestGameData.Raid.FieldWork;

    private static IReadOnlyList<OfferDescription> Offers => ShippedContent.Value.FieldCrafting.Recipes;

    // A recipe In-Round Crafting alone unlocks.
    private static long Basic => Offers.First(offer => offer.RequiredItems.All(item => item.ItemGameAssetId == Skill(Unlock))).OfferId;

    [Fact]
    public void Every_recipe_can_be_unlocked_by_the_skills_and_blueprints_of_the_game()
    {
        long[] skills = [Skill(Unlock), Skill(GameNames.FieldWorkTags.BonusRecipes), Skill(GameNames.FieldWorkTags.SuperCrafting)];
        Assert.All(skills, skill => Assert.Contains(Offers, offer => offer.RequiredItems.Any(item => item.ItemGameAssetId == skill)));
        HashSet<long> unlocks = [.. ShippedContent.Value.RecipeUnlocks.Select(item => item.GameAssetId)];
        Assert.All(Offers.SelectMany(offer => offer.RequiredItems), item => Assert.True(skills.Contains(item.ItemGameAssetId) || unlocks.Contains(item.ItemGameAssetId)));
    }

    [Fact]
    public void A_craft_takes_the_materials_and_gives_the_item_in_one_step()
    {
        ScriptedPlayer session = Ready(Unlock);
        FieldRecipe recipe = Rules.Recipe(Basic)!;
        Give(session, recipe.Cost);

        Start(session, true);
        Assert.True(session.Member.FieldWork.Crafting);
        Assert.All(recipe.Cost, cost => Assert.Equal(cost.Amount, Owned(session, cost.GameAssetId)));
        Craft(session, Basic);

        Assert.All(recipe.Cost, cost => Assert.Equal(0, Owned(session, cost.GameAssetId)));
        Assert.All(recipe.Rewards, reward => Assert.Equal(reward.Amount, Owned(session, reward.GameAssetId)));
        Assert.Equal(new FieldWorkState(false, 1, 0, 0), session.Member.FieldWork);
        Assert.Equal(0, session.Channels.RejectedFieldWork);
    }

    [Fact]
    public void The_same_materials_pay_for_one_craft_only()
    {
        ScriptedPlayer session = Ready(Unlock);
        FieldRecipe recipe = Rules.Recipe(Basic)!;
        Give(session, recipe.Cost);

        Receive(session, FieldWorkProtocol.CraftingComponent, [CraftCall(session, Basic), CraftCall(session, Basic)]);

        Assert.All(recipe.Rewards, reward => Assert.Equal(reward.Amount, Owned(session, reward.GameAssetId)));
        Assert.Equal((1, 1), (session.Member.FieldWork.Crafted, session.Channels.RejectedFieldWork));
    }

    [Fact]
    public void A_craft_with_a_material_short_changes_nothing()
    {
        ScriptedPlayer session = Ready(Unlock);
        FieldRecipe recipe = Rules.Recipe(Offers.First(offer => Rules.Recipe(offer.OfferId)!.Cost.Count > 1 && offer.RequiredItems.All(item => item.ItemGameAssetId == Skill(Unlock))).OfferId)!;
        Give(session, [.. recipe.Cost.SkipLast(1)]);
        IReadOnlyList<ItemContainerState> before = session.Member.Inventory.Containers;

        Assert.False(session.Member.Inventory.Craft(recipe));

        Assert.Same(before, session.Member.Inventory.Containers);
    }

    [Fact]
    public void Materials_dropped_during_the_craft_no_longer_pay_for_it()
    {
        ScriptedPlayer session = Ready(Unlock);
        FieldRecipe recipe = Rules.Recipe(Basic)!;
        Give(session, recipe.Cost);
        Start(session, true);
        ItemContainerSlot slot = SlotOf(session, recipe.Cost[0].GameAssetId);
        Assert.True(session.Member.Inventory.Apply(new InventoryCommand(InventoryCommandType.DropItem, slot, default, 0, default)));

        Craft(session, Basic);

        Assert.All(recipe.Rewards, reward => Assert.Equal(0, Owned(session, reward.GameAssetId)));
        Assert.Equal((false, 0L, 1), (session.Member.FieldWork.Crafting, session.Member.FieldWork.Crafted, session.Channels.RejectedFieldWork));
    }

    [Fact]
    public void A_recipe_needs_its_skill_and_its_blueprint()
    {
        long bonus = Offers.First(offer => offer.RequiredItems.Any(item => item.ItemGameAssetId == Skill(GameNames.FieldWorkTags.BonusRecipes))).OfferId;
        Assert.Equal(0, Crafted(Basic, []));
        Assert.Equal(0, Crafted(bonus, [Unlock]));
        Assert.Equal(0, Crafted(12345, [Unlock]));

        OfferDescription[] learned = [.. Offers.Where(offer => offer.RequiredItems.Any(item => ShippedContent.Value.RecipeUnlocks.Any(unlock => unlock.GameAssetId == item.ItemGameAssetId)))];
        string[] every = [Unlock, GameNames.FieldWorkTags.BonusRecipes, GameNames.FieldWorkTags.SuperCrafting];
        Assert.All(learned, offer =>
        {
            Assert.Equal(0, Crafted(offer.OfferId, every));
            Assert.Equal(1, Crafted(offer.OfferId, every, [.. offer.RequiredItems.Select(item => item.ItemGameAssetId)]));
        });
        return;

        static long Crafted(long offer, string[] skills, params long[] unlocks)
        {
            ScriptedPlayer session = Ready(unlocks, skills);
            Give(session, Rules.Recipe(offer)?.Cost ?? []);
            Craft(session, offer);
            return session.Member.FieldWork.Crafted;
        }
    }

    [Theory]
    [InlineData("downed")]
    [InlineData("dead")]
    [InlineData("disconnected")]
    public void A_raider_who_drops_out_stops_crafting_and_keeps_the_materials(string how)
    {
        ScriptedPlayer session = Ready(Unlock);
        FieldRecipe recipe = Rules.Recipe(Basic)!;
        Give(session, recipe.Cost);
        Start(session, true);
        switch (how)
        {
            case "downed":
                Assert.True(session.Member.Vitals.Down());
                Craft(session, Basic);
                break;
            case "dead":
                session.Call(FunctionNames.ServerSurrender, []);
                Craft(session, Basic);
                break;
            default:
                // Nothing arrives any more after the connection closed.
                session.Channels.Closed();
                break;
        }

        Assert.Equal(FieldWorkState.None, session.Member.FieldWork);
        Assert.Equal(recipe.Cost.Sum(cost => cost.Amount), recipe.Cost.Sum(cost => Owned(session, cost.GameAssetId) + Dropped(session, cost.GameAssetId)));
        Assert.All(recipe.Rewards, reward => Assert.Equal(0, Owned(session, reward.GameAssetId) + Dropped(session, reward.GameAssetId)));
    }

    [Fact]
    public void A_craft_ends_when_the_client_lets_go_or_goes_silent()
    {
        ScriptedPlayer session = Ready(Unlock);
        Start(session, true);
        Start(session, false);
        Assert.False(session.Member.FieldWork.Crafting);

        Start(session, true);
        double at = session.ServiceTimes[^1];
        session.Service(at + Rules.CraftTimeoutSeconds - 1);
        session.Channels.Commit();
        Assert.True(session.Member.FieldWork.Crafting);
        session.Service(at + Rules.CraftTimeoutSeconds + 1);
        session.Channels.Commit();
        Assert.False(session.Member.FieldWork.Crafting);
    }

    /// <summary>A slot the materials leave is room enough; without one, what is made lands on the ground.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_craft_that_finds_no_room_lands_at_the_raiders_feet(int spare, bool room)
    {
        ScriptedPlayer session = Ready(Unlock);
        FieldRecipe recipe = Rules.Recipe(Basic)!;
        Give(session, [.. recipe.Cost.Select(cost => cost with { Amount = cost.Amount + spare })]);
        FillBackpack(session);

        Start(session, true);
        Craft(session, Basic);

        Assert.All(recipe.Cost, cost => Assert.Equal(spare, Owned(session, cost.GameAssetId)));
        Assert.All(recipe.Rewards, reward => Assert.Equal(room ? (reward.Amount, 0) : (0, reward.Amount),
            (Owned(session, reward.GameAssetId), Dropped(session, reward.GameAssetId))));
        Assert.Equal((false, 1), (session.Member.FieldWork.Crafting, session.Member.FieldWork.Crafted));
        Assert.Equal(0, session.Channels.RejectedFieldWork);
    }

    /// <summary>When only part of what a recipe gives finds room, the rest is dropped.</summary>
    [Fact]
    public void A_craft_drops_only_what_finds_no_room()
    {
        ScriptedPlayer session = Ready();
        RaidInventory inventory = session.Member.Inventory;
        long duck = TestGameData.RubberDuck.AssetId;
        FillBackpack(session);
        Assert.True(inventory.Apply(InventoryTests.Drop(inventory.Backpack, 0)));
        long owned = Owned(session, duck);
        while (inventory.TryTakeDropped(out _))
        {
        }

        Assert.True(inventory.Craft(new FieldRecipe([], [new ItemAssetAmount(duck, Stack(duck) + 1)], [])));
        Assert.Equal(owned + Stack(duck), Owned(session, duck));
        Assert.True(inventory.TryTakeDropped(out ContainerItem rest));
        Assert.Equal((duck, 1), (inventory.Items.AssetId(rest), rest.Amount));
        Assert.False(inventory.TryTakeDropped(out _));
    }

    [Fact]
    public void What_a_salvage_gives_beyond_the_room_lands_at_the_raiders_feet()
    {
        ScriptedPlayer session = Ready(GameNames.FieldWorkTags.ExpertScavenging);
        // An item that lies in the backpack, where what it gives can go.
        (long item, IReadOnlyList<ItemAssetAmount> outputs) = TestGameData.Items.Definitions.CarriedItems
            .Where(entry => entry.Category is ItemCategory.Misc or ItemCategory.CraftingPart or ItemCategory.CraftingReagent)
            .Select(entry => (entry.AssetId, Rules.Yield(entry.AssetId, true) ?? []))
            .First(entry => entry.Item2.Count > 1 && entry.Item2.All(output => output.GameAssetId != entry.AssetId));
        // No room but the slot the item leaves.
        Give(session, [new ItemAssetAmount(item, 1)]);
        FillBackpack(session);

        Salvage(session, SlotOf(session, item));

        Assert.Equal((0, 1), (Owned(session, item), session.Member.FieldWork.Salvaged));
        Assert.All(outputs, output => Assert.Equal(output.Amount, Owned(session, output.GameAssetId) + Dropped(session, output.GameAssetId)));
        Assert.Contains(outputs, output => Dropped(session, output.GameAssetId) > 0);
        Assert.Contains(outputs, output => Owned(session, output.GameAssetId) > 0);
    }

    [Fact]
    public void Salvaging_takes_the_whole_stack_once_and_needs_no_skill()
    {
        ScriptedPlayer session = Ready();
        (long item, IReadOnlyList<ItemAssetAmount> outputs) = Salvageable(3);
        Give(session, [new ItemAssetAmount(item, 3)]);
        ItemContainerSlot slot = SlotOf(session, item);
        Show(session);

        Receive(session, FieldWorkProtocol.SalvagingComponent, [SlotCall(session, FunctionNames.ServerSalvageItemInSlot, slot), SlotCall(session, FunctionNames.ServerSalvageItemInSlot, slot)]);

        Assert.Equal(0, Owned(session, item));
        Assert.All(outputs, output => Assert.Equal(3 * output.Amount, Owned(session, output.GameAssetId) + Dropped(session, output.GameAssetId)));
        Assert.Equal((1, 1), (session.Member.FieldWork.Salvaged, session.Channels.RejectedFieldWork));
    }

    [Fact]
    public void A_salvage_asked_for_again_before_the_client_saw_the_first_one_takes_nothing_else()
    {
        ScriptedPlayer session = Ready();
        (long item, IReadOnlyList<ItemAssetAmount> outputs) = SalvageOutputs.First(entry => entry.Outputs.All(output => Rules.Yield(output.GameAssetId, false) is not null));
        // No room but the slot the item leaves.
        Give(session, [new ItemAssetAmount(item, 1)]);
        FillBackpack(session);
        Show(session);
        ItemContainerSlot slot = SlotOf(session, item);
        ActorContentBlock[] call = [SlotCall(session, FunctionNames.ServerSalvageItemInSlot, slot)];

        Receive(session, FieldWorkProtocol.SalvagingComponent, call);
        Assert.NotNull(session.Member.Inventory.ItemIn(slot));
        Receive(session, FieldWorkProtocol.SalvagingComponent, call);

        Assert.Equal((1L, 1), (session.Member.FieldWork.Salvaged, session.Channels.RejectedFieldWork));
        Assert.All(outputs, output => Assert.Equal(output.Amount, Owned(session, output.GameAssetId) + Dropped(session, output.GameAssetId)));

        // Once the client has seen what lies there, the slot means that.
        Show(session);
        Guid there = session.Member.Inventory.ItemIn(slot)!.Value;
        Receive(session, FieldWorkProtocol.SalvagingComponent, call);
        Assert.NotEqual(there, session.Member.Inventory.ItemIn(slot));
        Assert.Equal(2, session.Member.FieldWork.Salvaged);
    }

    [Theory]
    [InlineData(FunctionNames.ServerSalvageItemInSlot, true)]
    [InlineData(FunctionNames.ServerSalvageItemInSlot, false)]
    [InlineData(FunctionNames.ServerRepairItemInSlot, true)]
    [InlineData(FunctionNames.ServerRepairItemInSlot, false)]
    public void A_call_for_a_slot_does_not_reach_the_item_just_moved_there(string function, bool samePacket)
    {
        (ScriptedPlayer session, Guid worn, FieldRepair repair) = Worn(0.1, GameNames.FieldWorkTags.FieldRepair);
        Give(session, [.. repair.Cost, new ItemAssetAmount(TestGameData.RubberDuck.AssetId, 1)]);
        RaidInventory inventory = session.Member.Inventory;
        Show(session);
        ItemContainerSlot from = SlotOf(session, worn);
        ItemContainerSlot to = SlotOf(session, TestGameData.RubberDuck.AssetId);
        string component = function == FunctionNames.ServerRepairItemInSlot ? FieldWorkProtocol.RepairComponent : FieldWorkProtocol.SalvagingComponent;
        ChannelBunch call = session.ComponentBunch(ChannelLayout.Pawn, session.Player.Pawn, component, SlotCall(session, function, to));

        if (samePacket)
        {
            session.Channels.Receive(session.Io, call);
        }

        uint frame = session.Channels.InputFrame ?? 0;
        session.Input(frame, frame + 3, position: session.Member.Spawn.Location, inventory: ShieldTests.Swap(from.Parent.Id, from.Index, to.Parent.Id, to.Index));
        Assert.Equal(worn, inventory.ItemIn(to));
        if (!samePacket)
        {
            session.Channels.Receive(session.Io, call);
            session.Channels.Commit();
        }

        Assert.Equal(worn, inventory.ItemIn(to));
        Assert.Equal(0.1, Durability(session, worn));
        Assert.Equal((FieldWorkState.None, 1), (session.Member.FieldWork, session.Channels.RejectedFieldWork));

        // Once the client was shown the item there, the slot means it.
        Show(session);
        Receive(session, component, [SlotCall(session, function, to)]);
        Assert.Equal((1L, 1), (session.Member.FieldWork.Salvaged + session.Member.FieldWork.Repaired, session.Channels.RejectedFieldWork));
    }

    [Fact]
    public void Road_Warrior_gives_all_that_recycling_does()
    {
        IReadOnlyDictionary<long, IReadOnlyList<ItemAssetAmount>> recycled = ShippedContent.Value.RecycleOutputs;
        (long item, IReadOnlyList<ItemAssetAmount> outputs) = recycled.Where(entry => TestGameData.Items.Definitions.SupportsCarriedItem(entry.Key) && Stack(entry.Key) > 0
            && Rules.Yield(entry.Key, false) is { } yield && !yield.SequenceEqual(entry.Value) && entry.Value.All(output => output.GameAssetId != entry.Key)).Select(entry => (entry.Key, entry.Value)).First();
        ScriptedPlayer session = Ready(GameNames.FieldWorkTags.ExpertScavenging);
        Give(session, [new ItemAssetAmount(item, 1)]);

        Salvage(session, SlotOf(session, item));

        Assert.All(outputs, output => Assert.Equal(output.Amount, Owned(session, output.GameAssetId) + Dropped(session, output.GameAssetId)));
    }

    [Fact]
    public void A_weapon_Road_Warrior_salvages_gives_its_mods_and_loaded_rounds_back()
    {
        (PlayerLoadout loadout, _, string modId, _, int modSlot) = WeaponModHandoffTests.ModdedLoadout();
        ScriptedPlayer session = Ready([], [GameNames.FieldWorkTags.ExpertScavenging], loadout);
        RaidInventory inventory = session.Member.Inventory;
        ContainerItem gun = inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        Guid mod = Guid.Parse(modId);
        Assert.Equal(mod, inventory.Containers[gun.ModContainerId!.Value].Items[modSlot]!.Id);
        Assert.True(gun.AmmoInClip > 0);
        long ammunition = TestGameData.Items.HeavyAmmo.AssetId;
        long rounds = Owned(session, ammunition) + gun.AmmoInClip;

        Salvage(session, SlotOf(session, gun.Id));

        Assert.Equal((1L, 0), (session.Member.FieldWork.Salvaged, session.Channels.RejectedFieldWork));
        ContainerItem[] held = [.. inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>()];
        Assert.DoesNotContain(held, item => item.Id == gun.Id);
        Assert.All(inventory.Containers[gun.ModContainerId.Value].Items, Assert.Null);
        Assert.Single(held.Select(item => item.Id).Concat(session.Raid.Pickups.All.Select(pickup => pickup.Item.Id)), id => id == mod);
        Assert.Equal(rounds, Owned(session, ammunition) + Dropped(session, ammunition));
    }

    [Fact]
    public void An_item_of_an_open_container_is_salvaged_there_unless_it_is_still_hidden()
    {
        ScriptedPlayer session = Ready();
        RaidInventory inventory = session.Member.Inventory;
        (long item, IReadOnlyList<ItemAssetAmount> outputs) = Salvageable(1);
        ContainerItem[] items = [.. Enumerable.Range(0, 2).Select(_ => new ContainerItem(Index(item), Guid.NewGuid(), 1, 1) { Quality = TestGameData.Items.Quality(item) })];
        int loot = inventory.OpenWorldContainer(items, TestGameData.Items.UnitWeights, [ItemSearchStatus.Shown, ItemSearchStatus.Hidden]);

        Salvage(session, Slot(loot, 1));
        Assert.Equal((0L, 1), (session.Member.FieldWork.Salvaged, session.Channels.RejectedFieldWork));
        Salvage(session, Slot(loot, 0));

        Assert.Null(inventory.LootItems[0]);
        Assert.NotNull(inventory.LootItems[1]);
        Assert.All(outputs, output => Assert.Equal(output.Amount, Owned(session, output.GameAssetId) + Dropped(session, output.GameAssetId)));
    }

    [Fact]
    public void An_item_that_cannot_be_salvaged_and_an_unknown_slot_stay_as_they_are()
    {
        ScriptedPlayer session = Ready();
        RaidInventory inventory = session.Member.Inventory;
        ContainerItem hands = inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>().First(item => !TestGameData.Items.MaxAmounts.ContainsKey(item.AssetIndex));
        IReadOnlyList<ItemContainerState> before = inventory.Containers;

        Assert.False(inventory.Salvage(hands.Id, asset => Rules.Yield(asset, true)));
        Salvage(session, Slot(9999, 0));
        Salvage(session, Slot(inventory.Backpack, ushort.MaxValue));
        Salvage(session, Slot(-1, 0));

        Assert.Same(before, inventory.Containers);
        Assert.Equal(3, session.Channels.RejectedFieldWork);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unloading_a_gun_gives_the_rounds_in_its_magazine_back(bool named)
    {
        ScriptedPlayer session = Ready([], [], WeaponModHandoffTests.ModdedLoadout().Loadout);
        RaidInventory inventory = session.Member.Inventory;
        ContainerItem gun = inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        Assert.True(gun.AmmoInClip > 0);
        long ammunition = TestGameData.Items.HeavyAmmo.AssetId;
        long rounds = Owned(session, ammunition) + gun.AmmoInClip;

        Unload(session, SlotOf(session, gun.Id), named);

        Assert.Equal(gun with { AmmoInClip = 0 }, inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]);
        Assert.Equal(rounds, Owned(session, ammunition) + Dropped(session, ammunition));
        Assert.Equal(0, session.Channels.RejectedFieldWork);

        // An empty magazine has nothing to give.
        Unload(session, SlotOf(session, gun.Id), named);
        Assert.Equal((rounds, 1), (Owned(session, ammunition) + Dropped(session, ammunition), session.Channels.RejectedFieldWork));
    }

    [Fact]
    public void Only_a_gun_is_unloaded_and_one_in_an_open_container_gives_its_rounds_too()
    {
        ScriptedPlayer session = Ready([], [], WeaponModHandoffTests.ModdedLoadout().Loadout);
        RaidInventory inventory = session.Member.Inventory;
        ContainerItem gun = inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]! with { Id = Guid.NewGuid(), ModContainerId = null };
        (long other, _) = Salvageable(1);
        ContainerItem[] items = [gun, new(Index(other), Guid.NewGuid(), 1, 1) { Quality = TestGameData.Items.Quality(other) }];
        int loot = inventory.OpenWorldContainer(items, TestGameData.Items.UnitWeights, [ItemSearchStatus.Shown, ItemSearchStatus.Shown]);
        long ammunition = TestGameData.Items.HeavyAmmo.AssetId;
        long rounds = Owned(session, ammunition) + gun.AmmoInClip;

        Unload(session, Slot(loot, 1), false);
        Unload(session, Slot(9999, 0), false);
        Assert.Equal(2, session.Channels.RejectedFieldWork);
        Unload(session, Slot(loot, 0), false);

        Assert.Equal((0, 2), (inventory.LootItems[0]!.AmmoInClip, session.Channels.RejectedFieldWork));
        Assert.Equal(rounds, Owned(session, ammunition) + Dropped(session, ammunition));
    }

    [Fact]
    public void Field_Repair_restores_part_of_the_durability_for_the_items_price()
    {
        (ScriptedPlayer session, Guid id, FieldRepair repair) = Worn(0.1, GameNames.FieldWorkTags.FieldRepair);
        Give(session, repair.Cost);

        Repair(session, SlotOf(session, id));

        double durability = Durability(session, id);
        Assert.Equal(Math.Min(1, 0.1 + repair.Durability), durability, 9);
        Assert.InRange(repair.Durability, 0.01, 1);
        Assert.All(repair.Cost, cost => Assert.Equal(0, Owned(session, cost.GameAssetId)));
        Assert.Equal(1, session.Member.FieldWork.Repaired);

        // The client is told once.
        Run(session);
        StableSubobjectContent told = session.Raid.State.RepairApplied(session.Player, SlotOf(session, id), durability);
        Assert.Equal(1, Count(session, told.Write));

        Repair(session, SlotOf(session, id));
        Assert.Equal((durability, 1), (Durability(session, id), session.Channels.RejectedFieldWork));
    }

    [Fact]
    public void A_players_Expeditions_restore_more_with_every_repair()
    {
        (ScriptedPlayer session, Guid id, FieldRepair repair) = Worn(0.01, new RaidBonuses(0, 0.1), GameNames.FieldWorkTags.FieldRepair);
        Give(session, repair.Cost);
        long asset = TestGameData.Items.AssetId(session.Member.Inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>().Single(item => item.Id == id))!.Value;
        double whole = ShippedContent.Value.ItemRepairs[asset].Durability;

        Repair(session, SlotOf(session, id));

        // The buff counts before a repair in the field takes its share, as it does for the repair itself.
        Assert.Equal(Math.Min(1, 0.01 + (repair.Durability * (whole + 0.1) / whole)), Durability(session, id), 9);
    }

    [Fact]
    public void A_repair_needs_the_skill_and_an_item_that_is_worn_and_never_goes_past_new()
    {
        (ScriptedPlayer unskilled, Guid id, FieldRepair repair) = Worn(0.1);
        Give(unskilled, repair.Cost);
        Repair(unskilled, SlotOf(unskilled, id));
        Assert.Equal((0.1, 1), (Durability(unskilled, id), unskilled.Channels.RejectedFieldWork));

        (ScriptedPlayer session, id, repair) = Worn(0.99, GameNames.FieldWorkTags.FieldRepair);
        Give(session, [.. repair.Cost.Select(cost => cost with { Amount = 2 * cost.Amount })]);
        Repair(session, SlotOf(session, id));
        Repair(session, SlotOf(session, id));
        Assert.Equal((1.0, 1L, 1), (Durability(session, id), session.Member.FieldWork.Repaired, session.Channels.RejectedFieldWork));
        Assert.All(repair.Cost, cost => Assert.Equal(cost.Amount, Owned(session, cost.GameAssetId)));
    }

    [Fact]
    public void What_was_crafted_salvaged_and_repaired_goes_home_or_is_lost_with_the_raider()
    {
        (PlayerLoadout loadout, string weapon, string mod, long modAsset, _) = WeaponModHandoffTests.ModdedLoadout();
        FieldRecipe recipe = Rules.Recipe(Basic)!;
        FieldRepair repair = Rules.Repair(TestGameData.Items.FerroI.AssetId)!;
        foreach (bool salvage in (bool[])[false, true])
        {
            ScriptedPlayer session = Ready([], [Unlock, GameNames.FieldWorkTags.FieldRepair, GameNames.FieldWorkTags.ExpertScavenging], loadout);
            RaidInventory inventory = session.Member.Inventory;
            double before = Durability(session, Guid.Parse(weapon));
            Give(session, [.. recipe.Cost, .. repair.Cost]);
            Craft(session, Basic);
            Repair(session, SlotOf(session, Guid.Parse(weapon)));
            Assert.Equal((1L, 1L, 0), (session.Member.FieldWork.Crafted, session.Member.FieldWork.Repaired, session.Channels.RejectedFieldWork));
            if (salvage)
            {
                Salvage(session, SlotOf(session, Guid.Parse(weapon)));
                Assert.Equal(1, session.Member.FieldWork.Salvaged);
            }

            CarriedItem[] home = [.. inventory.CarriedHome(RaidOutcomes.Extracted)];
            Assert.Equal(recipe.Rewards.Select(reward => (reward.GameAssetId, reward.Amount)),
                recipe.Rewards.Select(reward => (reward.GameAssetId, home.Where(item => item.Item.GameAssetId == reward.GameAssetId).Sum(item => item.Item.Amount))));
            string[] identities = [.. home.SelectMany(item => (string[])[item.Item.InstanceId, .. item.Mods.Select(installed => installed.Item.InstanceId)])];
            Assert.Equal(identities.Length, identities.Distinct().Count());
            Assert.Single(identities, id => id == mod);
            if (salvage)
            {
                Assert.DoesNotContain(weapon, identities);
                Assert.Equal(modAsset, Assert.Single(home, item => item.Item.InstanceId == mod).Item.GameAssetId);
            }
            else
            {
                InventoryItem kept = Assert.Single(home, item => item.Place == CarriedPlaces.MainWeapon).Item;
                Assert.Equal((weapon, Math.Round(Math.Min(1, before + repair.Durability), 9)), (kept.InstanceId, Math.Round(kept.Durability / kept.MaxDurability, 9)));
            }

            // Lost with the raider, but for what lies in the safe pocket.
            Assert.Empty(inventory.CarriedHome(RaidOutcomes.Lost));
            ItemContainerSlot made = SlotOf(session, recipe.Rewards[0].GameAssetId);
            Guid saved = inventory.ItemIn(made)!.Value;
            Assert.True(inventory.Apply(ShieldTests.Swap(made.Parent.Id, made.Index, inventory.SafePouch, 0)));
            Assert.Equal(saved.ToString("D"), Assert.Single(inventory.CarriedHome(RaidOutcomes.Lost)).Item.InstanceId);
        }
    }

    [Fact]
    public void A_craft_call_in_a_packet_that_is_dropped_changes_nothing()
    {
        ScriptedPlayer session = Ready(Unlock);
        FieldRecipe recipe = Rules.Recipe(Basic)!;
        Give(session, recipe.Cost);
        IReadOnlyList<ItemContainerState> before = session.Member.Inventory.Containers;
        ChannelBunch call = session.ComponentBunch(ChannelLayout.Pawn, session.Player.Pawn, FieldWorkProtocol.CraftingComponent, CraftCall(session, Basic));

        IPlayerChannels copy = session.Channels.Copy();
        copy.Receive(new ChannelIo(session.Io.Sender.Copy(), session.Io.Receiver.Copy()), call);
        session.Channels.Commit();
        Assert.Same(before, session.Member.Inventory.Containers);
        Assert.Equal((FieldWorkState.None, 0), (session.Member.FieldWork, session.Channels.RejectedFieldWork));

        session.Channels.Receive(session.Io, call);
        session.Channels.Commit();
        Assert.Equal(1, session.Member.FieldWork.Crafted);
    }

    [Fact]
    public void A_raider_who_left_the_raid_crafts_no_more()
    {
        ScriptedPlayer session = Ready(Unlock);
        Give(session, Rules.Recipe(Basic)!.Cost);
        Assert.Equal(AdminRefusal.None, session.Channels.Extract());
        session.Service(session.ServiceTimes[^1] + 0.05);
        Assert.True(session.Member.Departed);
        IReadOnlyList<ItemContainerState> before = session.Member.Inventory.Containers;

        Start(session, true);
        Craft(session, Basic);

        Assert.Same(before, session.Member.Inventory.Containers);
        Assert.Equal((FieldWorkState.None, 1), (session.Member.FieldWork, session.Channels.RejectedFieldWork));
    }

    [Theory]
    [InlineData(31, 1)]
    [InlineData(32, 0)]
    public void Only_so_many_calls_of_one_packet_are_taken(int before, int crafted)
    {
        ScriptedPlayer session = Ready(Unlock);
        Give(session, Rules.Recipe(Basic)!.Cost);

        Receive(session, FieldWorkProtocol.CraftingComponent, [.. Enumerable.Repeat(StartCall(session, false), before), CraftCall(session, Basic)]);

        Assert.Equal((crafted, 1 - crafted), ((int)session.Member.FieldWork.Crafted, session.Channels.RejectedFieldWork));
    }

    [Fact]
    public void The_others_see_and_hear_it_and_a_late_one_is_not_shown_what_is_over()
    {
        ScriptedPlayer first = new(loadout: Loadout([], [Unlock]));
        ScriptedPlayer second = new(first, 43);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (_, at) = second.Settle(30, at);
        Both();
        FieldWorkState idle = FieldWorkState.None;
        FieldWorkState crafting = idle with { Crafting = true };
        FieldRecipe recipe = Rules.Recipe(Basic)!;
        (long item, _) = Salvageable(1);
        Give(first, [.. recipe.Cost, new ItemAssetAmount(item, 1)]);

        Start(first, true);
        Both();
        Assert.Equal((1, 1), (Shown(second, idle, crafting, true), Shown(first, idle, crafting, false)));
        Craft(first, Basic);
        Both();
        FieldWorkState crafted = idle with { Crafted = 1 };
        Assert.Equal((1, 1), (Shown(second, crafting, crafted, true), Shown(first, crafting, crafted, false)));
        Salvage(first, SlotOf(first, item));
        Both();
        Assert.Equal(1, Shown(second, crafted, crafted with { Salvaged = 1 }, true));

        ScriptedPlayer third = new(first, 44);
        third.Possess();
        (_, at) = third.Settle(30, at);
        Both();
        for (int step = 0; step < 10; step++)
        {
            third.Service(at += 0.1);
        }

        Assert.Equal((0, 0), (Shown(third, crafting, crafted, true), Shown(third, crafted, crafted with { Salvaged = 1 }, true)));
        return;

        int Shown(ScriptedPlayer viewer, FieldWorkState from, FieldWorkState to, bool other) =>
            Count(viewer, first.Raid.State.FieldWorkChange(first.Player, from, to, other ? Rules.CraftingTag : null));

        void Both()
        {
            for (int step = 0; step < 10; step++)
            {
                first.Service(at += 0.1);
                second.Service(at += 0.1);
            }
        }
    }

    [Fact]
    public void Calls_on_the_named_components_are_taken_and_what_cannot_be_read_is_counted()
    {
        ScriptedPlayer session = Ready(Unlock);
        Run(session);
        Assert.NotNull(Rules.CraftingTag);
        session.SubobjectCall(ChannelLayout.Pawn, session.Player.FieldCrafting, StartCall(session, true));
        Assert.True(session.Member.FieldWork.Crafting);

        NetFieldTable table = session.Raid.State.Replication.Calls().Fields(ClassPaths.FieldSalvagingComponent);
        BitWriter writer = new();
        new ActorFieldPayload(table.Field(FunctionNames.ServerSalvageItemInSlot).Index, [0b101], 3).Write(writer, table.Count);
        session.ComponentCall(ChannelLayout.Pawn, session.Player.Pawn, FieldWorkProtocol.SalvagingComponent, new ActorContentBlock(writer.ToArray(), writer.Length, false));

        Assert.Single(session.Channels.IgnoredCalls, call => call.Key.StartsWith($"fieldwork:undecodable {FunctionNames.ServerSalvageItemInSlot} 3b ", StringComparison.Ordinal));
    }

    private static long Skill(string tag) => PlayerSkillTests.Skill(tag).AssetId;

    private static PlayerLoadout Loadout(long[] unlocks, string[] skills, PlayerLoadout? items = null) => (items ?? InventoryTests.StandardLoadout()) with
    {
        Skills = [.. skills.Select(tag => new SkillRank(Skill(tag), 1))],
        RecipeUnlocks = unlocks,
    };

    private static ScriptedPlayer Ready(params string[] skills) => Ready([], skills);

    // A possessed raider with these skills and recipe unlocks, with its abilities granted.
    private static ScriptedPlayer Ready(long[] unlocks, string[] skills, PlayerLoadout? items = null)
    {
        ScriptedPlayer session = new(loadout: Loadout(unlocks, skills, items));
        session.Possess();
        _ = session.Settle(30, 100);
        return session;
    }

    private static void Run(ScriptedPlayer session)
    {
        double at = session.ServiceTimes[^1];
        for (int step = 0; step < 10; step++)
        {
            session.Service(at += 0.1);
        }
    }

    private static ushort Index(long asset) => checked((ushort)TestGameData.Items.Definitions.UsableIndex(asset));

    private static int Stack(long asset) => TestGameData.Items.MaxAmounts.GetValueOrDefault(Index(asset));

    private static void Give(ScriptedPlayer session, IReadOnlyList<ItemAssetAmount> items)
    {
        foreach (ItemAssetAmount item in items)
        {
            for (int left = (int)item.Amount; left > 0; left -= Stack(item.GameAssetId))
            {
                int amount = Math.Min(left, Stack(item.GameAssetId));
                Assert.Equal(amount, session.Member.Inventory.PickUp(new ContainerItem(Index(item.GameAssetId), Guid.NewGuid(), amount, 1) { Quality = TestGameData.Items.Quality(item.GameAssetId) }));
            }
        }
    }

    // Rubber ducks in full stacks until none fits.
    private static void FillBackpack(ScriptedPlayer session)
    {
        long duck = TestGameData.RubberDuck.AssetId;
        while (session.Member.Inventory.PickUp(new ContainerItem(Index(duck), Guid.NewGuid(), Stack(duck), 1)) > 0)
        {
        }
    }

    private static long Owned(ScriptedPlayer session, long asset) => session.Member.Inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>()
        .Where(item => TestGameData.Items.AssetId(item) == asset).Sum(item => (long)item.Amount);

    private static long Dropped(ScriptedPlayer session, long asset) => session.Raid.Pickups.All
        .Where(pickup => !pickup.FromMap && TestGameData.Items.AssetId(pickup.Item) == asset).Sum(pickup => (long)pickup.Item.Amount);

    private static ItemContainerSlot Slot(int container, int slot) => new(new ItemContainerHandle(container, 0), checked((ushort)slot));

    private static ItemContainerSlot SlotOf(ScriptedPlayer session, long asset) => SlotOf(session, item => TestGameData.Items.AssetId(item) == asset);

    private static ItemContainerSlot SlotOf(ScriptedPlayer session, Guid id) => SlotOf(session, item => item.Id == id);

    private static ItemContainerSlot SlotOf(ScriptedPlayer session, Func<ContainerItem, bool> wanted) => session.Member.Inventory.Containers
        .SelectMany(container => container.Items.Select((item, slot) => (item, Slot: Slot(container.Id, slot)))).First(entry => entry.item is { } item && wanted(item)).Slot;

    // An item that a stack of the given size of can be carried and salvaged.
    private static (long Item, IReadOnlyList<ItemAssetAmount> Outputs) Salvageable(int amount) => SalvageOutputs.First(entry => Stack(entry.Item) >= amount);

    // What can be carried and salvaged, and gives.
    private static IEnumerable<(long Item, IReadOnlyList<ItemAssetAmount> Outputs)> SalvageOutputs => ShippedContent.Value.FieldCrafting.SalvageOutputs
        .Where(entry => TestGameData.Items.Definitions.SupportsCarriedItem(entry.Key) && entry.Value.All(output => output.GameAssetId != entry.Key)).Select(entry => (entry.Key, entry.Value));

    // A raider who carries one worn item that can be repaired.
    private static (ScriptedPlayer Session, Guid Id, FieldRepair Repair) Worn(double durability, params string[] skills) => Worn(durability, RaidBonuses.None, skills);

    private static (ScriptedPlayer Session, Guid Id, FieldRepair Repair) Worn(double durability, RaidBonuses bonuses, params string[] skills)
    {
        ScriptedPlayer session = Ready([], skills, InventoryTests.StandardLoadout() with { Bonuses = bonuses });
        long asset = ShippedContent.Value.ItemRepairs.Keys.First(key => TestGameData.Items.Definitions.SupportsCarriedItem(key) && Stack(key) == 1
            && Rules.Repair(key)!.Cost.All(cost => cost.GameAssetId != key));
        Guid id = Guid.NewGuid();
        Assert.Equal(1, session.Member.Inventory.PickUp(new ContainerItem(Index(asset), id, 1, durability) { Quality = TestGameData.Items.Quality(asset) }));
        return (session, id, Rules.Repair(asset)!);
    }

    private static double Durability(ScriptedPlayer session, Guid id) =>
        session.Member.Inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>().Single(item => item.Id == id).Durability;

    private static void Start(ScriptedPlayer session, bool start) => Receive(session, FieldWorkProtocol.CraftingComponent, [StartCall(session, start)]);

    private static void Craft(ScriptedPlayer session, long offer) => Receive(session, FieldWorkProtocol.CraftingComponent, [CraftCall(session, offer)]);

    private static void Salvage(ScriptedPlayer session, ItemContainerSlot slot)
    {
        Show(session);
        Receive(session, FieldWorkProtocol.SalvagingComponent, [SlotCall(session, FunctionNames.ServerSalvageItemInSlot, slot)]);
    }

    private static void Repair(ScriptedPlayer session, ItemContainerSlot slot)
    {
        Show(session);
        Receive(session, FieldWorkProtocol.RepairComponent, [SlotCall(session, FunctionNames.ServerRepairItemInSlot, slot)]);
    }

    // The client's call on the inventory component, named by path or by the id the server gave it.
    private static void Unload(ScriptedPlayer session, ItemContainerSlot slot, bool named)
    {
        Show(session);
        ActorContentBlock call = SlotCall(session, FunctionNames.ServerUnloadAmmo, slot);
        if (named)
        {
            session.SubobjectCall(ChannelLayout.Pawn, session.Player.Inventory, call);
        }
        else
        {
            Receive(session, InventoryBlackboard.ComponentName, [call]);
        }
    }

    // The client gets a frame with its inventory as it is now, standing still.
    private static void Show(ScriptedPlayer session)
    {
        int frames = session.Channels.BlackboardFrames;
        double at = session.ServiceTimes[^1];
        for (int step = 0; step < 10 && session.Channels.BlackboardFrames == frames; step++)
        {
            uint frame = session.Channels.InputFrame ?? 0;
            session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
            session.Service(at += 0.1);
        }
    }

    // Calls of one packet on a component the client names by path.
    private static void Receive(ScriptedPlayer session, string component, ActorContentBlock[] calls)
    {
        BitWriter all = new();
        foreach (ActorContentBlock call in calls)
        {
            all.WriteBits(call.Payload, call.PayloadBits);
        }

        session.ComponentCall(ChannelLayout.Pawn, session.Player.Pawn, component, new ActorContentBlock(all.ToArray(), all.Length, false));
    }

    private static ActorContentBlock StartCall(ScriptedPlayer session, bool start) =>
        ServerCall(session, ClassPaths.FieldCraftingComponent, FunctionNames.ServerStartOrStopCrafting, new Dictionary<string, object?> { [PropertyNames.BStart] = start });

    private static ActorContentBlock CraftCall(ScriptedPlayer session, long offer) =>
        ServerCall(session, ClassPaths.FieldCraftingComponent, FunctionNames.ServerCraftOffer, new Dictionary<string, object?> { [PropertyNames.OfferId] = offer });

    private static ActorContentBlock SlotCall(ScriptedPlayer session, string function, ItemContainerSlot slot) =>
        ServerCall(session, function switch
        {
            FunctionNames.ServerRepairItemInSlot => ClassPaths.FieldRepairComponent,
            FunctionNames.ServerUnloadAmmo => ClassPaths.InventoryComponent,
            _ => ClassPaths.FieldSalvagingComponent,
        }, function, new Dictionary<string, object?>
        {
            [PropertyNames.Slot] = new Dictionary<string, object?>
            {
                [PropertyNames.Parent] = new Dictionary<string, object?> { [PropertyNames.Id] = slot.Parent.Id, [PropertyNames.Revision] = slot.Parent.Revision },
                [PropertyNames.SlotIndex] = slot.Index,
            },
        });

    private static ActorContentBlock ServerCall(ScriptedPlayer session, string component, string function, Dictionary<string, object?> parameters) =>
        session.Raid.State.Replication.Calls().Call(component, function, parameters, RpcDirection.Server);

    private static int Count(ScriptedPlayer viewer, Action<BitWriter> write)
    {
        BitWriter writer = new();
        write(writer);
        byte[] expected = writer.ToArray();
        return viewer.Sent.Count(bunch => !bunch.PackageExports && bunch.PayloadBits == writer.Length && bunch.Payload.AsSpan(0, expected.Length).SequenceEqual(expected));
    }
}
