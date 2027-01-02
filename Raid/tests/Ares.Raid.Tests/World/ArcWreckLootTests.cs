using System.Numerics;
using Ares.Common.Game.Loot;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players searching destroyed ARCs.</summary>
public sealed partial class ArcWreckLootTests
{
    private const double Tick = 0.1;
    private const int MenuClosed = PendulumInput.LootingMenuClosedRequest | PendulumInput.LastInteractionSuccessfulFlag;

    private static ArcLootSettings Settings => TestGameData.Raid.ArcLoot;

    [Fact]
    public void A_wreck_is_searched_its_items_revealed_one_by_one_and_taken_and_left_empty_it_goes()
    {
        Scene scene = new(Arcs.Wasp);
        (ScriptedPlayer first, ScriptedPlayer second) = (scene.First, scene.Second);
        WorldArc arc = scene.Arc;
        ArcWreckLoot loot = scene.Loot;
        int channel = scene.Channel(first);
        RaidInventory inventory = first.Member.Inventory;
        int id = ArcWreckLoot.ContainerId(arc.Index, 0);
        Assert.Equal([new ArcDebrisContainer(id, 0)], Service(scene.Arcs, arc).Containers);
        Assert.Empty(Service(scene.Arcs, arc).RemovedParts);

        // The press shows the wreck in use to both players; it opens once the character is lined up.
        scene.Clear();
        double pressed = scene.Press(first);
        Assert.All(scene.Players, player => Assert.True(player.Channels.HasArc(arc.Index)));
        Assert.Null(inventory.OpenLoot);
        Assert.Equal(CurrentInteractionState.Ongoing, loot.ViewOf(new WreckPart(arc.Index, 0)).State);
        Assert.Equal(42, loot.HolderOf(new WreckPart(arc.Index, 0)));
        ChannelBunch used = scene.Arcs.WreckSearchBunch(arc, 0, channel, [], loot.ViewOf(new WreckPart(arc.Index, 0)));
        scene.Run(Tick);
        Assert.Contains(first.Sent, bunch => Same(bunch, used));
        Assert.Contains(second.Sent, bunch => Same(bunch, scene.Arcs.WreckSearchBunch(arc, 0, scene.Channel(second), [], loot.ViewOf(new WreckPart(arc.Index, 0)))));
        scene.RunUntil(() => inventory.OpenLoot is not null, 2);
        Assert.InRange(scene.Now - pressed, Settings.OpenSeconds, Settings.OpenSeconds + (3 * Tick));

        // The wreck's items are among the player's containers under the id the ARC names, all hidden, and the loot screen opens.
        double opened = scene.Now;
        Assert.Equal((uint)id ^ 0x80000000UL, OpenContainerId(inventory));
        IReadOnlyList<ContainerItem?> items = loot.Items(new WreckPart(arc.Index, 0));
        Assert.Equal(items, inventory.LootItems);
        Assert.InRange(items.Count, 4, 5);
        Assert.All(items, item => Assert.Equal(ItemSource.PickupEnemy, item!.Source));
        Assert.Equal(0, Shown(inventory));
        Assert.Contains(first.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn,
            first.Raid.State.InteractorCall(first.Player, FunctionNames.ClientOpenUiInteractionScreen, arc.FrameInteraction, Arcs.PartInteractionClass).Write)));
        Assert.DoesNotContain(second.Sent, bunch => bunch is { Channel: ChannelLayout.Pawn, PayloadBits: > 0 } && second.Member.Inventory.OpenLoot is not null);
        scene.Run(Tick);
        Assert.Equal([ItemContainerSoundState.Opening, ItemContainerSoundState.Opened], Sounds(scene, second));

        // One item a second, after the delay of a wreck's first search.
        int revealed = 0;
        while (revealed < items.Count)
        {
            int before = revealed;
            scene.RunUntil(() => Shown(inventory) > before, 3);
            revealed++;
            Assert.Equal(revealed, Shown(inventory));
            Assert.InRange(scene.Now - opened - Settings.RevealDelaySeconds - (revealed * ItemRevealTime.Default.Seconds), -0.001, 3 * Tick);
        }

        scene.Run(3 * Tick);
        Assert.Equal([ItemContainerSoundState.Opening, ItemContainerSoundState.Opened, ItemContainerSoundState.OpenedSearching, ItemContainerSoundState.Opened], Sounds(scene, second));

        // The client's requests name the container by the ARC's id, never by its place among the player's.
        int place = inventory.OpenLoot!.Value;
        Assert.False(inventory.Apply(RaidEndTests.Move(place, 0, inventory.Backpack, Free(inventory))));
        for (ushort slot = 0; slot < items.Count; slot++)
        {
            ushort free = Free(inventory);
            scene.Input(first, inventory: RaidEndTests.Move(id, slot, inventory.Backpack, free));
            Assert.Equal(items[slot]!.Id, inventory.Containers[inventory.Backpack].Items[free]?.Id);
            scene.Run(Tick);
        }

        // Closed empty, it is done with for everyone and its part is gone; it goes 30 s after the death, or a multiple.
        scene.Clear();
        scene.Input(first, request: MenuClosed);
        scene.Run(4 * Tick);
        Assert.Null(inventory.OpenLoot);
        Assert.Equal(CurrentInteractionState.SuccessDisabled, loot.ViewOf(new WreckPart(arc.Index, 0)).State);
        Assert.Equal([ItemContainerSoundState.None], Sounds(scene, second));
        Assert.Equal([0], Service(scene.Arcs, arc).RemovedParts);
        Assert.Empty(ArcDebrisContainersOf(scene.Arcs.DeathState(arc), arc).RemovedParts);
        Assert.Contains(first.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn,
            first.Raid.State.InteractorCall(first.Player, FunctionNames.ClientEndInteractionSuccessfullyImplementation, arc.FrameInteraction, Arcs.PartInteractionClass).Write)));
        scene.Press(second);
        scene.Run(1);
        Assert.Null(second.Member.Inventory.OpenLoot);
        scene.RunUntil(() => scene.Arcs.All[arc.Index].Destroyed, 40);
        Assert.InRange(scene.Now - scene.DiedAt, 30, 30 + (4 * Tick));
        scene.Run(1);
        Assert.All(scene.Players, player => Assert.Contains(player.Sent, bunch => bunch.Channel == scene.Channel(player) && bunch.CloseReason == Bunches.Destroyed));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_wreck_is_free_again_once_its_searcher_is_dropped(bool halfChanged)
    {
        Scene scene = new(Arcs.Wasp);
        scene.Press(scene.First);
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 2);
        Assert.Equal(42, scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));

        // A failure may leave the inventory without the wreck the player's loot still has open.
        if (halfChanged)
        {
            scene.First.Member.Inventory.CloseWorldContainer();
            Assert.Single(Assert.Throws<AggregateException>(() => scene.First.Channels.Closed()).InnerExceptions);
        }
        else
        {
            scene.First.Channels.Closed();
        }

        Assert.Null(scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));
        Assert.Equal(CurrentInteractionState.SuccessIdle, scene.Loot.ViewOf(new WreckPart(scene.Arc.Index, 0)).State);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1)]
    public void Everyone_hears_a_wreck_searched_as_loud_as_its_player_searches(double volume)
    {
        Scene scene = new(Arcs.Wasp);
        scene.First.Member.LootReveal = new LootRevealModifiers(Volume: volume);
        scene.Clear();
        scene.Press(scene.First);
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 2);
        scene.Run(Tick);
        Assert.All(scene.Players, player =>
        {
            double[] volumes = [.. Blocks(scene, player).Where(block => block.Guid == scene.Arc.ItemContainer).Select(block => ArcItemContainer.ReadSoundBlock(block.Content).Volume)];
            Assert.NotEmpty(volumes);
            Assert.All(volumes, heard => Assert.Equal(volume, heard));
        });
    }

    [Fact]
    public void One_player_at_a_time_searches_a_wreck_and_the_next_reveals_what_was_left_on_their_own()
    {
        Scene scene = new(Arcs.Hornet);
        (ScriptedPlayer first, ScriptedPlayer second) = (scene.First, scene.Second);
        scene.Press(first);
        scene.RunUntil(() => first.Member.Inventory.OpenLoot is not null, 2);

        // Held by the first player, it does not open for the second.
        scene.Press(second);
        scene.Run(1);
        Assert.Null(second.Member.Inventory.OpenLoot);
        Assert.Equal(42, scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));

        // The first takes one item and closes; the rest stays, as does the wreck.
        RaidInventory inventory = first.Member.Inventory;
        scene.RunUntil(() => Shown(inventory) == inventory.LootItems.Count, 10);
        int id = ArcWreckLoot.ContainerId(scene.Arc.Index, 0);
        scene.Input(first, inventory: RaidEndTests.Move(id, 0, inventory.Backpack, Free(inventory)));
        scene.Input(first, request: MenuClosed);
        scene.Run(2 * Tick);
        Assert.Null(inventory.OpenLoot);
        Assert.Equal(CurrentInteractionState.SuccessIdle, scene.Loot.ViewOf(new WreckPart(scene.Arc.Index, 0)).State);
        Assert.Empty(Service(scene.Arcs, scene.Arc).RemovedParts);

        // The second opens the same container and reveals the rest from the start, without the delay of a first search.
        scene.Press(second);
        scene.RunUntil(() => second.Member.Inventory.OpenLoot is not null, 2);
        double opened = scene.Now;
        RaidInventory other = second.Member.Inventory;
        Assert.Null(other.LootItems[0]);
        Assert.Equal((uint)id ^ 0x80000000UL, OpenContainerId(other));
        int left = other.LootItems.Count(item => item is not null);
        Assert.Equal(0, Shown(other));
        scene.RunUntil(() => Shown(other) == left, 10);
        Assert.InRange(scene.Now - opened - (left * ItemRevealTime.Default.Seconds), -0.001, 3 * Tick);

        // The first saw every item already.
        scene.Input(second, request: MenuClosed);
        scene.Run(2 * Tick);
        scene.Press(first);
        scene.RunUntil(() => inventory.OpenLoot is not null, 2);
        Assert.Equal(left, Shown(inventory));
        scene.Input(first, request: MenuClosed);

        // Partly looted, it outlives the time an empty one goes.
        scene.Run(35);
        Assert.False(scene.Arcs.All[scene.Arc.Index].Destroyed);
        Assert.True(scene.Arcs.WreckSearchable(scene.Arc));
    }

    [Fact]
    public void A_search_ends_on_movement_and_an_open_wreck_when_its_player_walks_off_or_disconnects()
    {
        Scene scene = new(Arcs.Wasp);
        ScriptedPlayer first = scene.First;
        scene.Press(first);
        Assert.Equal(42, scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));
        scene.Input(first, forward: 1);
        scene.Serve(first);
        Assert.Null(scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));
        scene.Run(1);
        Assert.Null(first.Member.Inventory.OpenLoot);
        Assert.Null(scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));
        Assert.Equal(CurrentInteractionState.Idle, scene.Loot.ViewOf(new WreckPart(scene.Arc.Index, 0)).State);

        scene.Press(first);
        scene.RunUntil(() => first.Member.Inventory.OpenLoot is not null, 2);
        scene.Offset = new Vector3D(250, 0, 0);
        scene.Run(3 * Tick);
        Assert.Null(first.Member.Inventory.OpenLoot);
        Assert.Equal(CurrentInteractionState.SuccessIdle, scene.Loot.ViewOf(new WreckPart(scene.Arc.Index, 0)).State);

        scene.Offset = default;
        scene.Run(3 * Tick);
        scene.Press(first);
        scene.RunUntil(() => first.Member.Inventory.OpenLoot is not null, 2);
        first.Channels.Closed();
        Assert.Null(first.Member.Inventory.OpenLoot);
        Assert.Null(scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_wreck_is_free_again_once_its_searcher_goes_down(bool opened)
    {
        Scene scene = new(Arcs.Wasp);
        ScriptedPlayer first = scene.First;
        scene.Press(first);
        if (opened)
        {
            scene.RunUntil(() => first.Member.Inventory.OpenLoot is not null, 2);
        }

        scene.Run(Tick);
        Assert.Equal(42, scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));

        first.Suffer("downed");
        scene.Run(2 * Tick);

        Assert.Null(scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));
        Assert.Null(first.Member.Inventory.OpenLoot);
    }

    [Fact]
    public void A_client_that_missed_many_sounds_of_a_wreck_gets_only_the_latest()
    {
        Scene scene = new(Arcs.Hornet);
        scene.Clear();
        for (int search = 0; search < 100; search++)
        {
            scene.Loot.SetSound(new WreckPart(scene.Arc.Index, 0), ItemContainerSoundState.Opening);
            scene.Loot.SetSound(new WreckPart(scene.Arc.Index, 0), ItemContainerSoundState.Opened);
        }

        scene.Run(2 * Tick);
        List<ItemContainerSoundState> heard = Sounds(scene, scene.First);
        Assert.Equal(8, heard.Count);
        Assert.Equal(ItemContainerSoundState.Opened, heard[^1]);
    }

    [Fact]
    public void A_wreck_that_comes_back_into_range_shows_how_its_search_stands()
    {
        Scene scene = new(Arcs.Wasp);
        ScriptedPlayer first = scene.First;
        scene.Press(first);
        scene.RunUntil(() => first.Member.Inventory.OpenLoot is not null, 2);
        scene.Input(first, request: MenuClosed);
        scene.Run(2 * Tick);
        ArcWreckView view = scene.Loot.ViewOf(new WreckPart(scene.Arc.Index, 0));
        Assert.Equal((CurrentInteractionState.SuccessIdle, true, true, null), (view.State, view.FirstOpenedAt is not null, view.Searched, view.OpenedAt));

        scene.Offset = new Vector3D(scene.Arc.Class.NetCullDistance + 5000, 0, 0);
        scene.RunUntil(() => !first.Channels.HasArc(scene.Arc.Index), 5);
        scene.Offset = default;
        scene.Clear();
        scene.RunUntil(() => first.Channels.HasArc(scene.Arc.Index), 10);
        scene.Run(1);
        Dictionary<string, object?> shown = Interaction(scene, first);
        Assert.Equal((ulong)CurrentInteractionState.SuccessIdle, Convert.ToUInt64(shown[PropertyNames.CurrentInteractionState], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(true, shown[PropertyNames.HasBeenOpened]);
        Assert.Equal(false, shown[PropertyNames.UseWaitDelayForAnimationNonLocal]);
        scene.Press(first);
        scene.RunUntil(() => first.Member.Inventory.OpenLoot is not null, 2);
    }

    /// <summary>The client walks the character to the place it is told, and closes the wreck when that takes it out of reach.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_client_is_told_to_search_at_the_part_itself_wherever_the_player_stands(bool turret)
    {
        Scene scene = new(turret ? Arcs.Turret : Arcs.Wasp) { Beside = 0, Offset = new Vector3D(120, 40, 0) };
        scene.Run(5);
        scene.Press(scene.First);
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 2);
        scene.Run(3);

        Assert.NotNull(scene.First.Member.Inventory.OpenLoot);
        PawnInteraction searched = scene.First.Member.Motion!.Interaction!.Value;
        Assert.Equal(scene.Arc.FrameInteraction, searched.Current);
        Vector3D middle = turret ? TurretArc.Class.Pieces.Single(piece => piece.PartId == TurretArc.ArmPartId).Body!.Center : Arcs.Wasp.WreckBody?.Center ?? default(Vector3D);
        Assert.Equal(middle, searched.Location);
    }

    [Fact]
    public void A_pop_s_wreck_is_searched_by_the_part_its_class_names()
    {
        Scene scene = new(Arcs.Pop);
        int part = Arcs.Pop.SearchedPart!.Value.PartId;
        Assert.Equal(3, part);
        Assert.Equal([new ArcDebrisContainer(ArcWreckLoot.ContainerId(scene.Arc.Index, part), part)], Service(scene.Arcs, scene.Arc).Containers);
        Assert.Equal(ComponentOrStyle.Style(scene.Arc.Guid, (ushort)part), Interaction(scene, scene.First)[PropertyNames.ProxyPromptComponentOrStyle]);
        scene.Press(scene.First);
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 2);
        Assert.Equal((uint)ArcWreckLoot.ContainerId(scene.Arc.Index, part) ^ 0x80000000UL, OpenContainerId(scene.First.Member.Inventory));
        Assert.Contains(scene.Loot.Items(new WreckPart(scene.Arc.Index, 0)), item => item!.AssetIndex == TestGameData.Data.Items.ByTechnicalName["DA_Item_Salvage_PopPart"].UsableIndex);
    }

    [Fact]
    public void A_shot_down_spotter_does_not_explode_and_leaves_a_wreck_with_a_spotter_relay_in_it()
    {
        Scene scene = new(Arcs.Spotter);
        int explosions = Arcs.Spotter.Blackboard.InitialState.Single(variable => variable.DescriptorId == ArcExplosions.DescriptorId).Slot;
        Assert.Empty(ArcExplosions.Read(scene.Arcs.State(scene.Arc)[explosions].Value).Explosions);
        Assert.True(scene.Arcs.IsWreck(scene.Arc));
        Assert.Equal([new ArcDebrisContainer(ArcWreckLoot.ContainerId(scene.Arc.Index, 0), SpotterArc.FramePartId)], Service(scene.Arcs, scene.Arc).Containers);
        scene.Press(scene.First);
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 2);
        Assert.Contains(scene.First.Member.Inventory.LootItems, item => item?.AssetIndex == TestGameData.Data.Items.ByTechnicalName["DA_Item_Salvage_PingerPart"].UsableIndex);
    }

    [Fact]
    public void Two_players_search_different_parts_of_a_bastion_s_wreck_and_an_emptied_part_leaves_the_others()
    {
        if (!TestGameData.Data.ArcWalkers.ByClass.ContainsKey(Arcs.Bastion.Class.Class))
        {
            Assert.Skip("The game data was extracted before it had the Bastion");
        }

        Scene scene = new(Arcs.Bastion);
        WorldArc arc = scene.Arc;
        ArcDebrisContainers service = Service(scene.Arcs, arc);
        Assert.Equal([2, 4, 5, 6, 7, 16, 17, 22, 23, 28, 29, 34, 35, 40, 41, 46, 47], service.Containers.Select(container => container.PartId));
        Assert.Equal(17, service.Containers.Select(container => container.ContainerId).Distinct().Count());

        const int Leg = 5;
        scene.Press(scene.First);
        scene.Press(scene.Second, arc.PartInteraction(Leg));
        scene.RunUntil(() => Array.TrueForAll(scene.Players, player => player.Member.Inventory.OpenLoot is not null), 2);
        Assert.Equal(42, scene.Loot.HolderOf(new WreckPart(arc.Index, 0)));
        Assert.Equal(43, scene.Loot.HolderOf(new WreckPart(arc.Index, Leg)));
        RaidInventory inventory = scene.Second.Member.Inventory;
        int id = ArcWreckLoot.ContainerId(arc.Index, 16);
        Assert.Equal((uint)id ^ 0x80000000UL, OpenContainerId(inventory));

        int stacks = inventory.LootItems.Count(item => item is not null);
        scene.RunUntil(() => Shown(inventory) == stacks, 20);
        for (ushort slot = 0; slot < stacks; slot++)
        {
            scene.Input(scene.Second, inventory: RaidEndTests.Move(id, slot, inventory.Backpack, Free(inventory)));
            scene.Run(Tick);
        }

        scene.Input(scene.Second, request: MenuClosed);
        scene.Run(4 * Tick);
        Assert.Equal([16], Service(scene.Arcs, arc).RemovedParts);
        Assert.Equal(17, Service(scene.Arcs, arc).Containers.Count);
        Assert.Equal([16], ArcPartPoses.FromValue(scene.Arcs.State(arc)[BastionArc.PartPosesSlot].Value).Parts.Where(part => part.State == ArcPartPose.Gone).Select(part => part.PartId));
        Assert.Null(scene.Arcs.ByWreckInteraction(arc.PartInteraction(Leg)));
        Assert.Equal((arc, 0), scene.Arcs.ByWreckInteraction(arc.PartInteraction(0)));
        Assert.True(scene.Arcs.WreckSearchable(arc));

        // The other player still has the head open, and keeps it when this one goes on to another part and then disconnects.
        Assert.Equal(42, scene.Loot.HolderOf(new WreckPart(arc.Index, 0)));
        scene.Press(scene.Second, arc.PartInteraction(Leg + 1));
        scene.RunUntil(() => inventory.OpenLoot is not null, 2);
        Assert.Equal(43, scene.Loot.HolderOf(new WreckPart(arc.Index, Leg + 1)));
        scene.Second.Channels.Closed();
        Assert.Equal(42, scene.Loot.HolderOf(new WreckPart(arc.Index, 0)));
        Assert.Null(scene.Loot.HolderOf(new WreckPart(arc.Index, Leg + 1)));
        Assert.NotNull(scene.First.Member.Inventory.OpenLoot);
        Assert.False(scene.Arcs.All[arc.Index].Destroyed);
    }

    /// <summary>The client looks for what it can search past the ARC's own parts, so the cover is in nobody's way.</summary>
    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void The_core_of_a_giant_that_dies_with_its_cover_shut_is_searched_where_it_is(string name)
    {
        ArcClass type = Arcs.Find(name)!;
        if (!TestGameData.Data.ArcWalkers.ByClass.ContainsKey(type.Class.Class))
        {
            Assert.Skip($"The game data was extracted before it had the {name}");
        }

        Scene scene = new(type);
        ArcAnimationSet set = type.Animations!;
        Assert.NotEqual(ArcAnimationPlayMode.Forward, ArcAnimations.Read(scene.Arcs.State(scene.Arc)[set.Slot].Value).Animations[set.CoreCover!.Animation].PlayMode);
        Assert.Equal(type.SearchedPart!.Value.PartId, scene.Arcs.SearchedPartId(scene.Arc));
        Assert.Equal(scene.Arcs.PartPlace(scene.Arc, type.SearchedPart.Value.PartId), scene.Arcs.WreckLocation(scene.Arc, 0));
        scene.Press(scene.First, scene.Arc.PartInteraction(0));
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 4);
        Assert.Equal(42, scene.Loot.HolderOf(new WreckPart(scene.Arc.Index, 0)));
    }

    [Fact]
    public void Each_part_of_a_bastion_s_wreck_is_searched_where_it_lies()
    {
        if (!TestGameData.Data.ArcWalkers.ByClass.ContainsKey(Arcs.Bastion.Class.Class))
        {
            Assert.Skip("The game data was extracted before it had the Bastion");
        }

        Scene scene = new(Arcs.Bastion);
        Vector3D[] places = [.. Enumerable.Range(0, WorldArcs.SearchedParts(scene.Arc)).Select(index => scene.Arcs.WreckLocation(scene.Arc, index))];
        Vector3D middle = scene.Arcs.Pose(scene.Arc).Location;
        Assert.All(places, place => Assert.InRange(ArcRoutes.Distance(place, middle), 0, 500));
        Assert.All(places, (_, index) => Assert.Null(scene.Arcs.WreckSearchPoint(scene.Arc, index)));

        // Every prompt has a place of its own.
        Assert.All(places, (place, index) => Assert.All(places[..index], other => Assert.True(ArcRoutes.Distance(place, other) > 20)));

        // The lower parts of its first legs, on the left and on the right.
        Assert.True(ArcRoutes.Distance(places[6], places[12]) > 200);
        IReadOnlyList<ArcPartPose> parts = ArcPartPoses.FromValue(scene.Arcs.State(scene.Arc)[BastionArc.PartPosesSlot].Value).Parts;

        // Clients get the joint a part starts at; it is searched around its middle, at most 1 m along a leg.
        Assert.All(parts.Where(part => part.PartId != BastionArc.FramePartId), part => Assert.InRange(ArcRoutes.Distance(part.Location, places[Index(part.PartId)]), 0, 100));
        Assert.InRange(ArcRoutes.Distance(Assert.Single(parts, part => part.PartId == BastionArc.FramePartId).Location, middle), 0, 2);
        return;

        int Index(int partId) => Enumerable.Range(0, places.Length).Single(index => scene.Arcs.SearchedPartId(scene.Arc, index) == partId);
    }

    /// <summary>The client shows a prompt only where the server names its search interaction as the client does.</summary>
    [Fact]
    public void The_core_and_the_lower_legs_of_a_leaper_s_wreck_are_searched_under_the_names_the_client_gives_them()
    {
        if (!TestGameData.Data.ArcWalkers.ByClass.ContainsKey(Arcs.Leaper.Class.Class))
        {
            Assert.Skip("The game data was extracted before it had the Leaper");
        }

        Scene scene = new(Arcs.Leaper);
        ChannelBunch naming = scene.Arcs.WreckExportBunch(scene.Arc);
        ObjectExports exports = ObjectExports.Read(new BitReader(naming.Payload, naming.PayloadBits)).Exports;
        Assert.Equal(
            [
                "C_BullCrab_01_C_Part_Scavengeable Part - CORE_1", "C_BullCrab_01_C_Part_Scavenge+Leg_23", "C_BullCrab_01_C_Part_Scavenge+Leg_34",
                "C_BullCrab_01_C_Part_Scavenge+Leg_45", "C_BullCrab_01_C_Part_Scavenge+Leg_56",
            ],
            Enumerable.Range(0, WorldArcs.SearchedParts(scene.Arc)).Select(index => Assert.IsType<StableSubobjectExport>(exports.Records[scene.Arc.PartInteraction(index)]).Path));
        Assert.Equal([1, 23, 34, 45, 56], Service(scene.Arcs, scene.Arc).Containers.Select(container => container.PartId));

        // Each lies in a place of its own, the legs around the core.
        Vector3D[] places = [.. Enumerable.Range(0, 5).Select(index => scene.Arcs.WreckLocation(scene.Arc, index))];
        Assert.All(places, (place, index) => Assert.All(places[..index], other => Assert.True(ArcRoutes.Distance(place, other) > 50)));

        scene.Press(scene.First, scene.Arc.PartInteraction(0));
        scene.Press(scene.Second, scene.Arc.PartInteraction(3));
        scene.RunUntil(() => Array.TrueForAll(scene.Players, player => player.Member.Inventory.OpenLoot is not null), 2);
        Assert.Equal((uint)ArcWreckLoot.ContainerId(scene.Arc.Index, 1) ^ 0x80000000UL, OpenContainerId(scene.First.Member.Inventory));
        Assert.Equal((uint)ArcWreckLoot.ContainerId(scene.Arc.Index, 45) ^ 0x80000000UL, OpenContainerId(scene.Second.Member.Inventory));
    }

    [Fact]
    public void The_frame_plates_head_and_spinner_of_a_turbine_s_wreck_are_searched_under_the_names_the_client_gives_them()
    {
        Assert.SkipUnless(TestGameData.Raid.ArcBuilds.ContainsKey(Arcs.Turbine), "The game data was extracted before it had the Turbine");
        Scene scene = new(Arcs.Turbine);
        scene.Run(8);
        Assert.Equal([0, 18, 23, 31, 36, 44, 49, 57, 62, TurbineArc.HeadPartId, TurbineArc.SpinnerPartId],
            Enumerable.Range(0, WorldArcs.SearchedParts(scene.Arc)).Select(index => scene.Arcs.SearchedPartId(scene.Arc, index)));
        ChannelBunch naming = scene.Arcs.WreckExportBunch(scene.Arc);
        ObjectExports exports = ObjectExports.Read(new BitReader(naming.Payload, naming.PayloadBits)).Exports;
        string[] names = [.. Enumerable.Range(0, 11).Select(index => Assert.IsType<StableSubobjectExport>(exports.Records[scene.Arc.PartInteraction(index)]).Path)];
        Assert.Equal(("C_Monolith_C_Part_Scavenge Armor_18", "C_Monolith_C_Part_Scavengeable Head_11", "C_Monolith_C_Part_Spinner_1"), (names[1], names[9], names[10]));

        scene.Offset = default;
        scene.Press(scene.First, scene.Arc.PartInteraction(0));
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 5);
        Assert.NotNull(scene.First.Member.Inventory.OpenLoot);
    }

    /// <summary>The two giants' game files describe the same leg parts in different words.</summary>
    [Theory]
    [InlineData("queen", "C_Peppermint_C_Part_Scavengeable Part - LEG")]
    [InlineData("matriarch", "C_Spearmint_C_Part_Scavenge Part - LEG")]
    public void The_searches_of_a_giant_s_core_legs_and_armor_have_the_names_the_client_gives_them(string name, string leg)
    {
        ArcClass type = Arcs.Find(name)!;
        if (!TestGameData.Data.ArcDamage.ByClass.TryGetValue(type.Class.Class, out ArcDamageModel? model))
        {
            Assert.Skip($"The game data was extracted before it had the {name}");
        }

        string arc = leg[..leg.IndexOf("Scav", StringComparison.Ordinal)];
        Assert.Equal((arc + "Scavengeable Part - CORE_2", 24), (Arcs.PartInteractionName(type, type.SearchedPart!.Value.Kind, type.SearchedPart.Value.PartId), type.OtherSearchedKinds.Count));
        Assert.All(type.OtherSearchedParts, part => Assert.Equal(
            $"{leg}{(model.Parts.Single(known => known.PartId == part).Tags.Contains("Part.Decorator.ID.Armor.Leg") ? "_ARMOR" : "")}_{part}",
            Arcs.PartInteractionName(type, type.OtherSearchedKinds[part], part)));
    }

    [Fact]
    public void Armor_shot_off_a_bastion_is_searched_on_the_ground_where_it_fell()
    {
        WalkerYard yard = new(Arcs.Bastion, shutIn: false);
        yard.Run(1);
        Vector3D sat = yard.Arcs.WreckLocation(yard.Arc, 1);
        Assert.InRange(sat.Z - WalkerYard.FloorHeight, 100, 400);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "4"));
        yard.Run(4);
        Vector3D fell = yard.Arcs.WreckLocation(yard.Arc, 1);
        Assert.InRange(fell.Z - WalkerYard.FloorHeight, 0, 40);
        Assert.InRange(double.Hypot(fell.X - sat.X, fell.Y - sat.Y), 0, 150);

        // It stays there when the Bastion walks on and dies; the piece on the other side stays on its head.
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(8);
        Assert.Equal(fell, yard.Arcs.WreckLocation(yard.Arc, 1));
        Assert.True(yard.Arcs.WreckLocation(yard.Arc, 2).Z > fell.Z);
    }

    [Fact]
    public void A_sound_that_plays_already_changes_nothing_for_the_clients()
    {
        ArcWreckLoot loot = new(Settings, 7);
        loot.Died(0, Arcs.Bastion.EnemyType, 10, 2);
        WreckPart part = new(0, 1);
        Assert.True(loot.TryHold(part, 42));
        loot.Open(part, 0);
        loot.SetSound(part, ItemContainerSoundState.OpenedSearching);
        int changes = loot.Changes(0);
        loot.SetSound(part, ItemContainerSoundState.OpenedSearching);
        Assert.Equal(changes, loot.Changes(0));
        loot.SetSound(part, ItemContainerSoundState.Opened);
        Assert.Equal(changes + 1, loot.Changes(0));
    }

    [Fact]
    public void A_wreck_goes_once_its_last_part_is_left_empty()
    {
        ArcWreckLoot loot = new(Settings, 7);
        loot.Died(0, Arcs.Bastion.EnemyType, 10, 2);
        foreach (int part in (int[])[1, 0])
        {
            Assert.False(loot.Emptied(0));
            Assert.Empty(loot.TakeRemovals(1000));
            Assert.True(loot.TryHold(new WreckPart(0, part), 42));
            loot.Open(new WreckPart(0, part), 0);
            loot.Close(new WreckPart(0, part), 42, [null], 20);
        }

        Assert.True(loot.Emptied(0));
        Assert.Equal([0], loot.TakeRemovals(10 + 30));
    }

    [Fact]
    public void An_arc_without_a_list_of_its_own_holds_the_default_and_a_raid_s_seed_decides()
    {
        ArcWreckLoot loot = new(Settings, 7);
        loot.Died(0, "DA_EnemyType_Unlisted", 10);
        loot.Died(1, Arcs.Wasp.EnemyType, 10);
        HashSet<int> listed = [.. Settings.Default.Guaranteed.Concat(Settings.Default.Extra).Select(entry => entry.Item.UsableIndex)];
        Assert.NotEmpty(loot.Items(new WreckPart(0, 0)));
        Assert.All(loot.Items(new WreckPart(0, 0)), item => Assert.Contains(item!.AssetIndex, listed));
        ArcWreckLoot same = new(Settings, 7);
        same.Died(1, Arcs.Wasp.EnemyType, 50);
        Assert.Equal(loot.Items(new WreckPart(1, 0)).Select(item => (item!.AssetIndex, item.Amount)), same.Items(new WreckPart(1, 0)).Select(item => (item!.AssetIndex, item.Amount)));

        // Emptied a while after the death, it goes at the next multiple of the step.
        Assert.True(loot.TryHold(new WreckPart(1, 0), 42));
        Assert.False(loot.TryHold(new WreckPart(1, 0), 43));
        loot.Open(new WreckPart(1, 0), 0);
        loot.Close(new WreckPart(1, 0), 42, [null, null], 10 + 31);
        Assert.True(loot.Emptied(1));
        Assert.False(loot.TryHold(new WreckPart(1, 0), 43));
        Assert.Empty(loot.TakeRemovals(10 + 59.9));
        Assert.Equal([1], loot.TakeRemovals(10 + 60));
        Assert.Empty(loot.TakeRemovals(1000));
    }

    [Fact]
    public void Switched_off_wrecks_name_no_container_and_cannot_be_searched()
    {
        ArcWreckLoot loot = new(Settings with { Enabled = false }, 7);
        WorldArcs arcs = new ArcYard { Moves = false, WreckLoot = loot }.Build();
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 0, 1000), default)!;
        ArcMeetings.Kill(arcs, arc);
        Assert.False(arcs.WreckSearchable(arc));
        Assert.Null(arcs.ByWreckInteraction(arc.FrameInteraction));
        Assert.False(loot.TryHold(new WreckPart(arc.Index, 0), 42));
        Assert.Empty(Service(arcs, arc).Containers);
    }

    [Fact]
    public void Opening_a_wreck_logs_its_kind_the_part_and_what_killed_it()
    {
        Scene scene = new(Arcs.Wasp);
        scene.Arcs.DamageEvents.Take();

        scene.Press(scene.First);
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 2);

        ArcDamageLogEntry entry = Assert.Single(scene.Arcs.DamageEvents.Take(), e => e.Name == WorldArcs.WreckOpenedEventName);
        Assert.Contains($"arc #{scene.Arc.Index} {scene.Arc.Class.Name} part 0 ", entry.Entry, StringComparison.Ordinal);
        Assert.EndsWith($"cause {ArcDeathCause.Operator}", entry.Entry, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refused_wreck_press_shows_nothing_and_logs_the_reason()
    {
        Scene scene = new(Arcs.Wasp);
        ScriptedPlayer first = scene.First;
        scene.Arcs.DamageEvents.Take();
        scene.Offset = new Vector3D(1000, 0, 0);

        scene.Press(first);

        Assert.Null(first.Member.Motion!.Interaction);
        ArcDamageLogEntry entry = Assert.Single(scene.Arcs.DamageEvents.Take(), e => e.Name == WorldArcs.WreckPressRejectedEventName);
        Assert.Contains(scene.Arc.Class.EnemyType, entry.Entry, StringComparison.Ordinal);
        Assert.Contains($"#{scene.Arc.Index}", entry.Entry, StringComparison.Ordinal);
        Assert.Contains("part 0", entry.Entry, StringComparison.Ordinal);
        Assert.Contains("reason too_far", entry.Entry, StringComparison.Ordinal);
    }

    [Fact]
    public void A_wreck_press_refused_while_another_player_holds_the_part_shows_nothing_and_logs_hold_refused()
    {
        Scene scene = new(Arcs.Wasp);
        scene.Press(scene.First);
        scene.Arcs.DamageEvents.Take();

        scene.Press(scene.Second);

        Assert.Null(scene.Second.Member.Motion!.Interaction);
        ArcDamageLogEntry entry = Assert.Single(scene.Arcs.DamageEvents.Take(), e => e.Name == WorldArcs.WreckPressRejectedEventName);
        Assert.Contains("reason hold_refused", entry.Entry, StringComparison.Ordinal);
    }

    [Fact]
    public void Death_bunch_omits_part_interaction_when_wreck_is_not_searchable()
    {
        ArcWreckLoot loot = new(Settings with { Enabled = false }, 7);
        WorldArcs arcs = new ArcYard { Moves = false, WreckLoot = loot }.Build();
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 0, 1000), default)!;
        ArcMeetings.Kill(arcs, arc);
        Assert.False(arcs.WreckSearchable(arc));

        ChannelBunch bunch = arcs.DeathBunch(arc, 5, new ActorContentBlock([], 0, false));
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        ActorContentBlock.Read(reader);
        Assert.Equal(0, reader.Remaining);
    }

    private static ArcDebrisContainers Service(WorldArcs arcs, WorldArc arc) => ArcDebrisContainersOf(arcs.State(arc), arc);

    private static ArcDebrisContainers ArcDebrisContainersOf(IReadOnlyDictionary<int, PendulumSlot> state, WorldArc arc)
    {
        PendulumSlot slot = state[arc.Class.Blackboard.InitialState.Single(variable => ArcDebrisContainers.Describes(variable.DescriptorId)).Slot];
        return ArcDebrisContainers.FromValue(slot.DescriptorId!.Value, slot.Value);
    }

    // The sounds of a wreck's search a client got since its list of bunches was cleared.
    private static List<ItemContainerSoundState> Sounds(Scene scene, ScriptedPlayer player) =>
        [.. Blocks(scene, player).Where(block => block.Guid == scene.Arc.ItemContainer).Select(block => ArcItemContainer.ReadSoundBlock(block.Content).Sound)];

    // What the client's first bunch with a wreck's search interaction shows on it.
    private static Dictionary<string, object?> Interaction(Scene scene, ScriptedPlayer player) =>
        Decoded(scene, Blocks(scene, player).First(block => block.Guid == scene.Arc.FrameInteraction));

    private static Dictionary<string, object?> Decoded(Scene scene, StableSubobjectContent interaction) =>
        new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole, DoorClasses.InteractionState], new Dictionary<ulong, string> { [scene.Arc.Guid] = Arcs.ActorClass }))
            .Decode(new PropertyLayout(GameReplication.Catalog, ClassPaths.LootInteractionComponent), interaction.Content, swapActorRoles: false);

    // The subobject blocks of an ARC's search a client got: whole bunches of them, and those after the actor's in its death.
    private static IEnumerable<StableSubobjectContent> Blocks(Scene scene, ScriptedPlayer player)
    {
        foreach (ChannelBunch bunch in player.Sent.Where(bunch => bunch is { Opened: false, CloseReason: null, PackageExports: false, Sequence: not null } && bunch.Channel == scene.Channel(player)))
        {
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            List<StableSubobjectContent> blocks = [];
            try
            {
                while (reader.Remaining > 0)
                {
                    blocks.Add(StableSubobjectContent.Read(reader));
                }
            }
            catch (InvalidPacketException)
            {
                // The death, and parts that broke off, start with the actor's own block.
                reader = new BitReader(bunch.Payload, bunch.PayloadBits);
                ActorContentBlock.Read(reader);
                blocks = [];
                while (reader.Remaining > 0)
                {
                    blocks.Add(StableSubobjectContent.Read(reader));
                }
            }

            foreach (StableSubobjectContent block in blocks)
            {
                yield return block;
            }
        }
    }

    // The id of the open container as the client's blackboard has it.
    private static ulong OpenContainerId(RaidInventory inventory)
    {
        PendulumArrayValue containers = inventory.Blackboard.Values.OfType<PendulumArrayValue>().Single(value => value.Field == InventoryBlackboard.ContainersField);
        return containers.Elements[^1].Values.OfType<PendulumIntegerValue>().Single(value => value.Field == InventoryBlackboard.ContainerIdField).Value;
    }

    private static int Shown(RaidInventory inventory) => Enumerable.Range(0, inventory.LootItems.Count)
        .Count(slot => inventory.LootItems[slot] is not null && inventory.LootSearchStatuses?[slot] is null or ItemSearchStatus.Shown && inventory.LootItems[slot] is not null);

    private static ushort Free(RaidInventory inventory) =>
        (ushort)Enumerable.Range(0, inventory.Containers[inventory.Backpack].Items.Count).First(slot => inventory.Containers[inventory.Backpack].Items[slot] is null);

    private static bool Same(ChannelBunch bunch, ChannelBunch expected) =>
        !bunch.PackageExports && bunch.Channel == expected.Channel && bunch.PayloadBits == expected.PayloadBits
        && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);

    // A wide floor under a place that ARCs and their wrecks lie on.
    internal static MapCollision Floor(Vector3D at)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(10000, 10000, 10))])), cell,
            SyntheticMaps.At(at.X, at.Y, at.Z - 105),
            CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.PlayerPawn) | CollisionChannelMask.Of(CollisionChannel.Pawn));
        return builder.Build();
    }

    // Two players beside an ARC, by default one that was just destroyed; they stay with it or its wreck wherever that falls.
    private sealed class Scene
    {
        // The channel each client got the ARC on last.
        private readonly Dictionary<ScriptedPlayer, int> _channels = [];

        public Scene(ArcClass type, bool dies = true)
        {
            Vector3D at = new ScriptedPlayer().Member.Spawn.Location;
            First = new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), collision: Floor(at));
            Second = new ScriptedPlayer(First, 43);
            Players = [First, Second];
            Array.ForEach(Players, player => player.Possess());
            Now = 100;
            for (uint frame = 30; Now < 116; frame += 3)
            {
                Now += 0.3;
                foreach (ScriptedPlayer player in Players)
                {
                    player.Input(frame, frame + 3, position: at);
                    player.Service(Now);
                }
            }

            // Held at rest: a Pop would run at the players and blow itself up.
            Arc = Arcs.Spawn(type, at with { Z = at.Z + 200 }, default)!;
            Assert.Equal(AdminRefusal.None, First.Operator.ForceArcAlertness(Arc.Index, ArcAiState.Idle, null));
            Run(2);
            foreach (ScriptedPlayer player in Players)
            {
                Assert.True(player.Channels.HasArc(Arc.Index));
            }

            Assert.False(Arcs.WreckSearchable(Arc));
            Clear();
            if (!dies)
            {
                return;
            }

            Kill();
            Assert.True(Arcs.WreckSearchable(Arc));
        }

        public ScriptedPlayer First { get; }

        public ScriptedPlayer Second { get; }

        public ScriptedPlayer[] Players { get; private set; }

        public WorldArcs Arcs => First.Raid.Arcs;

        public ArcWreckLoot Loot => Arcs.WreckLoot!;

        public WorldArc Arc { get; }

        public double Now { get; private set; }

        public double DiedAt { get; private set; }

        // Where the players stand from the wreck.
        public Vector3D Offset { get; set; }

        // The searched part the players stand at instead.
        public int? Beside { get; set; }

        // The ARC dies, and its clients see it.
        public void Kill()
        {
            Assert.True(Arcs.Kill(Arc));
            DiedAt = Now;
            Clear();
            Run(1);
        }

        // Another player comes along who has none of it yet.
        public ScriptedPlayer Join()
        {
            ScriptedPlayer third = new(First, 44);
            third.Possess();
            for (uint frame = 30; frame < 180; frame += 3)
            {
                third.Input(frame, frame + 3, position: Arcs.WreckLocation(Arc));
                Run(Tick);
                third.Service(Now);
                Note(third);
            }

            Players = [.. Players, third];
            return third;
        }

        public void Clear()
        {
            Array.ForEach(Players, player => player.Sent.Clear());
        }

        public void Input(ScriptedPlayer player, ulong? press = null, int request = PendulumInput.PressRequest, InventoryCommand? inventory = null, sbyte? forward = null)
        {
            uint frame = player.Channels.InputFrame!.Value;
            Vector3D wreck = Beside is { } part ? Arcs.WreckLocation(Arc, part) : Arcs.WreckLocation(Arc);
            ulong? target = press ?? (request == PendulumInput.PressRequest ? null : 0UL);
            player.Input(frame, frame + 3, target, Arc.FrameInteraction, new Vector3D(wreck.X + Offset.X, wreck.Y + Offset.Y, wreck.Z + Offset.Z), inventory, forward: forward, request: request);
        }

        // Services one player a tick later, without another input.
        public void Serve(ScriptedPlayer player)
        {
            Now += Tick;
            player.Service(Now);
        }

        // Presses on the wreck anew (the button is let go first, or it counts as held) and returns when.
        public double Press(ScriptedPlayer player, ulong? interaction = null)
        {
            Input(player, 0, PendulumInput.LastInteractionSuccessfulFlag);
            Input(player, interaction ?? Arc.FrameInteraction);
            Serve(player);
            return Now;
        }

        public void Run(double seconds) => RunUntil(null, seconds);

        public void RunUntil(Func<bool>? done, double seconds)
        {
            for (int step = (int)Math.Round(seconds / Tick); step > 0; step--)
            {
                Now += Tick;
                foreach (ScriptedPlayer player in Players)
                {
                    Input(player);
                    player.Service(Now);
                    Note(player);
                }

                if (done?.Invoke() == true)
                {
                    return;
                }
            }

            Assert.True(done is null, "it did not happen in time");
        }

        public int Channel(ScriptedPlayer player) => _channels[player];

        // Remembers the channel of a bunch that opens one for the ARC.
        private void Note(ScriptedPlayer player)
        {
            foreach (ChannelBunch bunch in player.Sent.Where(bunch => bunch is { Opened: true, CloseReason: null, MustBeMapped: true }))
            {
                BitReader reader = new(bunch.Payload, bunch.PayloadBits);
                MustMapGuids.Read(reader);
                if (NetGuid.Read(reader) == Arc.Guid)
                {
                    _channels[player] = bunch.Channel;
                }
            }
        }
    }
}
