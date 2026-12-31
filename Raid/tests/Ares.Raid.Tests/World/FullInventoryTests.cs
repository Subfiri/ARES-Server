using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Raid.Transport;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>Inventories so full that the client gets them in a message larger than a packet.</summary>
public sealed class FullInventoryTests
{
    /// <summary>The first frame with the containers has every item at once; guns with their mods are more than a packet holds.</summary>
    [Theory]
    [InlineData(null, 10, false)]
    [InlineData(GameNames.Items.LootingMk1, 18, false)]
    [InlineData(GameNames.Items.LootingMk1, 18, true)]
    public void A_player_who_joins_with_a_full_backpack_gets_all_of_it(string? augment, int slots, bool guns)
    {
        ScriptedPlayer session = Joined(augment, guns);
        RaidInventory inventory = session.Member.Inventory;
        Assert.Equal(slots, inventory.Containers[inventory.Backpack].Items.Count(item => item is not null));

        Dictionary<int, PendulumSlot> state = Follow(session, session.SpawnState, ScriptedPlayer.SettledFrames);

        Assert.Equal(guns, session.Io.Sender.TakeTimings().Splits.Count > 0);
        Assert.Equal(Slots(inventory), Slots(state));
    }

    /// <summary>The frame of every augment has room in a raid for a backpack full of guns with their mods.</summary>
    [Fact]
    public void Every_augment_goes_into_a_raid_with_a_backpack_full_of_guns()
    {
        long[] augments = [.. TestGameData.Data.Items.Augments.Select(augment => augment.AssetId)];
        Assert.NotEmpty(augments);
        Assert.All(augments, augment =>
        {
            RaidInventory inventory = new(TestGameData.Items, WithFullBackpack(InventoryTests.StandardLoadout(augment), TestGameData.Items.FerroI.AssetId));
            Assert.Equal(augment, inventory.AugmentAssetId);
            Assert.Equal(TestGameData.Data.Menu.Augments.FrameAssetIds[augment], inventory.FrameAssetId);
            Assert.All(inventory.Containers[inventory.Backpack].Items, Assert.NotNull);
            Assert.True(ItemContainerState.Fit(inventory.Containers));
        });
    }

    /// <summary>A player whose backpack is full can still open another one full of guns.</summary>
    [Fact]
    public void A_player_with_a_full_backpack_who_opens_one_full_of_guns_gets_all_of_it()
    {
        ScriptedPlayer session = Joined(GameNames.Items.LootingMk1, guns: false);
        RaidInventory inventory = session.Member.Inventory;
        RaidInventory body = Joined(GameNames.Items.LootingMk1, guns: true).Member.Inventory;
        Dictionary<int, PendulumSlot> state = Follow(session, session.SpawnState, ScriptedPlayer.SettledFrames);
        session.Io.Sender.TakeTimings();

        // Guns left in a container keep their mods.
        ContainerItem?[] guns = [.. body.Containers[body.Backpack].Items.Select(item => item?.ModContainerId is { } mods ? item with { Mods = body.Containers[mods].Items } : item)];
        inventory.OpenWorldContainer(guns, new Dictionary<ushort, double>());
        state = Follow(session, state, ScriptedPlayer.SettledFrames + 1);

        OversizedBunches splits = session.Io.Sender.TakeTimings().Splits;
        Assert.True(splits.Count > 0, $"{splits}");
        Assert.Equal(Slots(inventory), Slots(state));
    }

    /// <summary>
    /// The client has room for 32 containers and 128 slots, mod slots included. Of a body with more than that leaves, the
    /// player sees the first items and stays in the raid; with their own guns dropped they see more of it.
    /// </summary>
    [Fact]
    public void A_body_with_more_than_there_is_room_for_opens_with_its_first_items()
    {
        PlayerLoadout guns = WithFullBackpack(InventoryTests.StandardLoadout(TestGameData.AssetId(GameNames.Items.LootingMk1)), TestGameData.Items.FerroI.AssetId);
        (ScriptedPlayer first, ScriptedPlayer second, double at) = PlayerDeathTests.Two(guns, secondLoadout: guns with { UserId = 43 });
        RaidInventory inventory = second.Member.Inventory;
        Assert.True(first.Member.Vitals.Kill());
        at = PlayerDeathTests.Run(first, second, at);
        PlayerBody body = first.Member.Body!;
        Guid?[] all = [.. body.Items.Select(item => item?.Id)];

        int seen = Open();
        Assert.InRange(seen, 1, all.Length - 1);
        PlayerDeathTests.CloseBody(first, second, at += 0.1);
        Assert.Equal(all, body.Items.Select(item => item?.Id));

        for (int slot = inventory.Containers[inventory.Backpack].Items.Count - 1; slot >= 0; slot--)
        {
            Assert.True(inventory.Apply(InventoryTests.Drop(inventory.Backpack, checked((ushort)slot))));
        }

        Assert.InRange(Open(), seen + 1, all.Length);
        return;

        // Opens the body by its button: how many of its items the player sees.
        int Open()
        {
            Assert.True(PlayerDeathTests.PressBody(first, second, ref at));
            Assert.Equal(43, body.Looter);
            Assert.True(ItemContainerState.Fit(inventory.Containers));
            Assert.Equal(all.Take(inventory.LootItems.Count), inventory.LootItems.Select(item => item?.Id));
            return inventory.LootItems.Count;
        }
    }

    /// <summary>What a looter had no room for moves up once they took some of the rest; without any left over, slots stay in place.</summary>
    [Fact]
    public void A_body_keeps_the_items_its_looter_had_no_room_for()
    {
        ContainerItem[] items = [.. Enumerable.Range(0, 5).Select(_ => new ContainerItem(InventoryBlackboard.RubberDuckIndex, Guid.NewGuid(), 1, 1))];
        PlayerBody body = new(0, items, 0);

        Assert.True(body.TryOpen(42, 1, 3));
        body.Close(42, [items[0], null, items[2]]);
        Assert.Equal([items[0], items[2], items[3], items[4]], body.Items);

        Assert.True(body.TryOpen(43, 2, 4));
        body.Release(43);
        Assert.Equal([items[0], items[2], items[3], items[4]], body.Items);

        Assert.True(body.TryOpen(43, 3, 4));
        body.Close(43, [null, items[2], null, items[4]]);
        Assert.Equal([null, items[2], null, items[4]], body.Items);
    }

    /// <summary>A player can always join with what fits into their backpack.</summary>
    [Fact]
    public void A_backpack_full_of_the_guns_with_the_most_mods_fits()
    {
        (long gun, int modSlots) = TestGameData.Items.Definitions.CarriedItems.Where(item => item.Category == ItemCategory.Rifle)
            .Select(item => (item.AssetId, ModSlots: TestGameData.Items.Traits.Of(checked((ushort)item.UsableIndex)).ModSlotCount ?? 0)).MaxBy(item => item.ModSlots);
        RaidInventory inventory = new(TestGameData.Items, WithFullBackpack(InventoryTests.StandardLoadout(TestGameData.AssetId(GameNames.Items.LootingMk1)), gun));

        // Both weapon slots can hold such a gun as well.
        Assert.InRange(inventory.Containers.Sum(container => container.Items.Count) + (2 * modSlots), 1, 128);
        Assert.InRange(inventory.Containers.Count + 2, 1, 32);
    }

    /// <summary>Dropped guns leave their empty mod slots behind, which make room for the next guns when the client's would run out.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Picking_up_one_kind_of_gun_after_the_other_never_passes_what_the_client_holds(bool mostModsFirst)
    {
        RaidInventory inventory = new(TestGameData.Items, InventoryTests.StandardLoadout(TestGameData.AssetId(GameNames.Items.LootingMk1)));
        ushort[] guns = [.. TestGameData.Items.Definitions.CarriedItems.Where(item => item.Category == ItemCategory.Rifle).Select(item => checked((ushort)item.UsableIndex))
            .GroupBy(index => TestGameData.Items.Traits.Of(index).ModSlotCount).OrderBy(group => mostModsFirst ? -group.Key : group.Key).Select(group => group.First())];
        int slots = inventory.Containers[inventory.Backpack].Items.Count(item => item is null);
        // Left behind by every kind of gun, the empty mod slots would not fit.
        Assert.True(guns.Length * slots > 32, $"{guns.Length} kinds of guns, {slots} slots");
        foreach (ushort gun in guns)
        {
            while (inventory.Containers[inventory.Backpack].Items.Contains(null))
            {
                Assert.Equal(1, inventory.PickUp(new ContainerItem(gun, Guid.NewGuid(), 1, 1)));
                Assert.True(ItemContainerState.Fit(inventory.Containers));
            }

            for (int slot = 0; slot < inventory.Containers[inventory.Backpack].Items.Count; slot++)
            {
                if (inventory.Containers[inventory.Backpack].Items[slot] is not null)
                {
                    Assert.True(inventory.Apply(InventoryTests.Drop(inventory.Backpack, checked((ushort)slot))));
                }
            }
        }
    }

    /// <summary>A crafted item with mod slots goes through the same check as one picked up: past what the client holds, it is dropped.</summary>
    [Fact]
    public void Crafting_never_passes_what_the_client_holds()
    {
        ScriptedPlayer session = Joined(GameNames.Items.LootingMk1, guns: true);
        RaidInventory inventory = session.Member.Inventory;
        // Two guns go from the backpack into the weapon slots, so a crafted one has only the backpack to go to.
        foreach ((ushort from, int to) in (ReadOnlySpan<(ushort, int)>)[(0, InventoryBlackboard.Firearm1Slot), (1, InventoryBlackboard.Firearm2Slot)])
        {
            Assert.True(inventory.Apply(new InventoryCommand(InventoryCommandType.SwapItems, new ItemContainerSlot(new ItemContainerHandle(inventory.Backpack, 0), from),
                new ItemContainerSlot(new ItemContainerHandle(inventory.Loadout, 0), checked((ushort)to)), 0, new ItemContainerHandle(-1, ushort.MaxValue))));
        }

        FieldRecipe gun = new([], [new ItemAssetAmount(TestGameData.Items.FerroI.AssetId, 1)], []);
        // An open container with as many items as there is room for leaves none for another gun's mod slots.
        ContainerItem?[] items = [.. Enumerable.Repeat<ContainerItem?>(null, 128)];
        inventory.OpenWorldContainer(items[..inventory.RoomFor(items)], new Dictionary<ushort, double>());
        while (inventory.TryTakeDropped(out _))
        {
        }

        // The free slots take as many as the client can hold; the rest lands at the raider's feet, and nothing else moves.
        int crafts = 0;
        for (; !Crafted(); crafts++)
        {
            Assert.InRange(crafts, 0, 1);
        }

        int left = Free();
        Assert.Equal(2 - crafts, left);
        Assert.True(Crafted());
        Assert.Equal(left, Free());

        inventory.CloseWorldContainer();
        for (; left > 0; left--)
        {
            Assert.False(Crafted());
            Assert.Equal(left - 1, Free());
        }

        Assert.True(Crafted());
        return;

        int Free() => inventory.Containers[inventory.Backpack].Items.Count(item => item is null);

        // Crafts one more gun: whether it was dropped.
        bool Crafted()
        {
            Assert.True(inventory.Craft(gun));
            Assert.True(ItemContainerState.Fit(inventory.Containers));
            if (!inventory.TryTakeDropped(out ContainerItem made))
            {
                return false;
            }

            Assert.Equal(TestGameData.Items.FerroI.AssetId, inventory.Items.AssetId(made));
            return true;
        }
    }

    private static ScriptedPlayer Joined(string? augment, bool guns)
    {
        long item = guns ? TestGameData.Items.FerroI.AssetId : TestGameData.RubberDuck.AssetId;
        ScriptedPlayer session = new(loadout: WithFullBackpack(InventoryTests.StandardLoadout(TestGameData.AssetId(augment)), item));
        session.Possess();
        session.Sent.Clear();
        return session;
    }

    // What the client knows of its character once the server has sent that many frames in all.
    private static Dictionary<int, PendulumSlot> Follow(ScriptedPlayer session, Dictionary<int, PendulumSlot> state, int frames)
    {
        for (int step = 0; step < 10 && session.Channels.BlackboardFrames < frames; step++)
        {
            // The input goes on where it stopped: the server only builds a frame from input without gaps.
            int before = session.Channels.BlackboardFrames;
            uint latest = session.Channels.InputFrame!.Value;
            session.Input(latest, latest + 3, position: session.Member.Spawn.Location);
            session.Service(100 + ((latest - 30) / 30.0));
            if (session.Channels.BlackboardFrames > before)
            {
                state = session.PawnFrame(state);
            }

            session.Sent.Clear();
        }

        Assert.Equal(frames, session.Channels.BlackboardFrames);
        return state;
    }

    private static string Slots(RaidInventory inventory) =>
        Slots(PawnBlackboardFrames.State(TestGameData.Data, PawnBlackboardFrames.FirstTick, new PawnMotion(default), 0, inventory.Blackboard));

    // The bytes of the containers' slots in a character's state.
    private static string Slots(IReadOnlyDictionary<int, PendulumSlot> state)
    {
        PendulumArrayField field = (PendulumArrayField)PendulumRegistry.Descriptors[InventoryBlackboard.Descriptor].Fields[InventoryBlackboard.SlotsField];
        return Convert.ToHexString(state[InventoryBlackboard.Slot].Value.AsSpan(field.Offset, field.Capacity * field.Stride));
    }

    // Every free backpack slot gets an item of its own, a gun with a mod in each of its mod slots and a skin.
    private static PlayerLoadout WithFullBackpack(PlayerLoadout loadout, long asset)
    {
        ItemSkinSlot? skinSlot = TestGameData.Items.Definitions.Skins.SlotOf(asset);
        IReadOnlyDictionary<long, ItemDescription> definitions = TestGameData.Items.Definitions.ByAsset;
        IReadOnlyList<long> modSlots = TestGameData.Items.Definitions.ModSlots(asset);
        List<InventoryItem> items = [.. loadout.Items];
        InventoryItem branch = items.Single(item => TestGameData.Items.Definitions.StandardBranch(item.GameAssetId) == TestGameData.Loadout.Branches.Backpack);
        foreach (string slot in items.Single(item => item.InstanceId == branch.Slots[0]).Slots)
        {
            int at = items.FindIndex(item => item.InstanceId == slot);
            if (items[at].Slots.Count != 0)
            {
                continue;
            }

            InventoryItem[] mods = [.. modSlots.Select(node => New(((SingleItemSlot)definitions[node].SlotConfig!).AllowedSlotAssetIds.First(definitions.ContainsKey)))];
            InventoryItem[] skins = skinSlot is null ? [] : [.. skinSlot.Skins.TakeLast(1).Select(skin => New(skin))];
            InventoryItem[] nodes = [.. modSlots.Zip(mods, (node, mod) => New(node, mod)), .. skinSlot is null ? Array.Empty<InventoryItem>() : [New(skinSlot.AssetId, skins)]];
            InventoryItem item = New(asset, nodes);
            items[at] = items[at] with { Slots = [item.InstanceId] };
            items.AddRange([item, .. nodes, .. mods, .. skins]);
        }

        return loadout with { Items = [.. items] };

        static InventoryItem New(long asset, params InventoryItem[] children) =>
            new(Guid.NewGuid().ToString("D"), asset, 1, [.. children.Select(child => child.InstanceId)], .65, 1, "", "v1", 0);
    }
}
