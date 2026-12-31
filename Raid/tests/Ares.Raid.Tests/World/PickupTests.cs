using System.Globalization;
using System.Numerics;
using Ares.Common.Control;
using Ares.Common.Control.Server;
using Ares.Common.Game.Inventory;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class PickupTests
{
    private static readonly Lazy<ushort> s_duck = new(() => checked((ushort)TestGameData.Items.Definitions.UsableIndex(TestGameData.RubberDuck.AssetId)));
    private static readonly Lazy<int> s_maxDucks = new(() => TestGameData.Items.MaxAmount(s_duck.Value));

    [Fact]
    public void Every_item_a_player_can_drop_has_a_data_asset_and_hand_items_stay_in_the_inventory()
    {
        Assert.All(TestGameData.Items.Definitions.All.Where(item => TestGameData.Items.Definitions.SupportsCarriedItem(item.GameAssetId)), item =>
        {
            ushort index = checked((ushort)TestGameData.Items.Definitions.UsableIndex(item.GameAssetId));
            Assert.True(TestGameData.Items.Carried.ContainsKey(index));
            Assert.True(TestGameData.Items.MaxAmount(index) > 0);
        });

        RaidInventory inventory = new(TestGameData.Items, new PlayerLoadout(43, 0, []));
        Assert.False(inventory.Apply(Drop(inventory.Loadout, InventoryBlackboard.UnarmedSlot), out string? rejection));
        Assert.Equal("not droppable", rejection);
        Assert.False(inventory.TryTakeDropped(out _));
    }

    [Fact]
    public void A_dropped_stack_leaves_the_inventory_and_appears_ahead_of_the_character_for_its_client()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        ContainerItem ducks = Give(session, Ducks(4));
        int frames = session.Channels.BlackboardFrames;
        session.Sent.Clear();

        session.Input(frame, frame + 3, position: at, inventory: Drop(session.Member.Inventory.Backpack, Slot(session, ducks)));
        Assert.Null(session.Member.Inventory.Containers[session.Member.Inventory.Backpack].Items[0]);
        WorldPickup pickup = Assert.Single(session.Raid.Pickups.All);
        Assert.Equal(ducks, pickup.Item);
        Vector3D reported = Assert.IsType<Vector3D>(session.Channels.InputPosition);
        // The reported position is at the feet: the item appears ahead along the facing, at the capsule centre's height.
        double heading = pickup.Rotation.Yaw * Math.PI / 180;
        Vector3D ahead = new(
            Math.Round(reported.X + (Pickups.DropDistance * Math.Cos(heading))),
            Math.Round(reported.Y + (Pickups.DropDistance * Math.Sin(heading))),
            Math.Round(reported.Z + PlayerStartCapsule.Group.HalfHeight));
        Assert.Equal(ahead, pickup.Location);
        Assert.Equal((session.Principal.UserId, 0, 0.0, 0.0), (pickup.DroppedBy, pickup.DroppingPlayerId, pickup.Rotation.Pitch, pickup.Rotation.Roll));
        Assert.Equal(session.Raid.WorldSeconds(time - 0.3), pickup.DroppedAt, 6);
        Assert.Equal(1, session.Channels.ItemsDropped);
        Assert.StartsWith("drop #0 item ", Assert.Single(session.Channels.PickupEvents), StringComparison.Ordinal);

        Stand(session, frame + 3, time, at, 2, step: 0.1);

        // The client's inventory loses the item, so it does not come back.
        Assert.True(session.Channels.BlackboardFrames > frames);
        Assert.True(session.Channels.HasPickup(pickup.Index));
        Assert.Equal(0, session.Channels.PickupChannelsInUse);

        // Class default and data asset exported, spawned with its properties, components named, interaction idle, dormant.
        ChannelBunch exports = Assert.Single(session.Sent, bunch => bunch.PackageExports && ExportRoots(bunch).Contains(pickup.DataAsset));
        Assert.Equal([session.Raid.Pickups.Archetype, pickup.DataAsset], ExportRoots(exports));
        ChannelBunch open = Assert.Single(session.Sent, bunch => Spawns(bunch, pickup));
        PickupProperties properties = OpenProperties(session, open, pickup);
        RepMovement falling = Assert.IsType<RepMovement>(properties.Movement);
        Assert.True(falling is { RepPhysics: true, SimulatedPhysicSleep: false });
        Assert.Equal(new PickupProperties
        {
            Role = NetRole.Authority,
            RemoteRole = NetRole.SimulatedProxy,
            Movement = falling,
            DataAsset = pickup.DataAsset,
            Item = new PickupItem { DataAssetIndex = s_duck.Value, Quality = 0, Amount = 4, AmmoInClip = 0, Guid = ducks.Id },
            DropServerWorldTime = pickup.DroppedAt,
            DroppingPlayerId = 0,
        }, properties);
        Assert.Contains(session.Sent, bunch => bunch.PackageExports && ExportRoots(bunch).SequenceEqual([pickup.Interaction, pickup.RootCollider]));
        ChannelBunch[] later = [.. session.Sent.Where(bunch => bunch.Channel == open.Channel && bunch is { Opened: false, CloseReason: null, PackageExports: false })];
        Assert.Equal((ulong)CurrentInteractionState.Idle, Interaction(later[0], pickup)[PropertyNames.CurrentInteractionState]);

        // While it falls its movement goes unreliably; the place it rests at goes reliably, before the channel goes dormant.
        WorldPickup rest = session.Raid.Pickups.All[pickup.Index];
        Assert.False(rest.Falling);
        Assert.InRange(rest.Location.Z, reported.Z - 1, reported.Z + 25);
        Assert.NotEmpty(later[1..^1]);
        Assert.All(later[1..^1], bunch => Assert.Null(bunch.Sequence));
        Assert.NotNull(later[^1].Sequence);
        PickupProperties resting = Properties(session, ActorContentBlock.Read(new BitReader(later[^1].Payload, later[^1].PayloadBits)), pickup);
        AssertRests(rest, resting.Movement);
        Assert.Equal(Bunches.Dormancy, session.Sent.Last(bunch => bunch.Channel == open.Channel).CloseReason);

        // The client only sends channel bookkeeping there.
        session.Channels.Receive(session.Io, new ChannelBunch(open.Channel, [], 0) { Name = ChannelName.Actor });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_dropped_weapon_shows_the_skin_it_wears_on_the_ground(bool skinned)
    {
        long ferro = TestGameData.Items.FerroI.AssetId;
        long skin = TestGameData.Data.ItemSkins.SlotOf(ferro)!.Skins[^1];
        byte index = TestGameData.Data.ItemSkins.IndexOf(ferro, skin);
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        RaidInventory inventory = session.Member.Inventory;
        Give(session, new ContainerItem(TestGameData.Items.FerroIIndex, Guid.NewGuid(), 1, 0.5) { Skin = skinned ? new ContainerItemSkin(Guid.NewGuid(), skin, index) : null });
        session.Sent.Clear();

        session.Input(frame, frame + 3, position: at, inventory: Drop(inventory.Loadout, InventoryBlackboard.Firearm1Slot));
        WorldPickup pickup = Assert.Single(session.Raid.Pickups.All);
        Stand(session, frame + 3, time, at, 2, step: 0.1);

        PickupProperties properties = OpenProperties(session, Assert.Single(session.Sent, bunch => Spawns(bunch, pickup)), pickup);
        Assert.Equal(skinned ? index : null, properties.Item!.SkinReplicationIndex);
    }

    [Fact]
    public void A_request_that_fails_is_not_repeated_by_the_next_packet()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        // No inventory can show an item with this identity.
        WorldPickup pickup = session.Raid.Pickups.Place(Ducks(1) with { Id = Guid.Parse("7fffffff-0000-4000-8000-000000000000") }, at, default);
        (frame, _) = Stand(session, frame, time, at, 3);
        Assert.True(session.Channels.HasPickup(pickup.Index));
        Assert.Throws<InvalidPacketException>(() => session.Input(frame, frame + 3, pickup.Interaction, pickup.Interaction, at));
        string request = Assert.Single(session.Channels.PickupRequests);

        session.Input(frame + 3, frame + 6, position: at);

        Assert.Equal([request], session.Channels.PickupRequests);
    }

    [Fact]
    public void Part_of_a_stack_drops_as_a_new_item_and_the_rest_stays()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, _) = Ready(session, at);
        ContainerItem ducks = Give(session, Ducks(5));

        session.Input(frame, frame + 3, position: at, inventory: Drop(session.Member.Inventory.Backpack, Slot(session, ducks), 2));
        Assert.Equal(ducks with { Amount = 3 }, session.Member.Inventory.Containers[session.Member.Inventory.Backpack].Items[Slot(session, ducks)]);
        WorldPickup pickup = Assert.Single(session.Raid.Pickups.All);
        Assert.Equal((s_duck.Value, 2), (pickup.Item.AssetIndex, pickup.Item.Amount));
        Assert.NotEqual(ducks.Id, pickup.Item.Id);
    }

    [Fact]
    public void A_drop_merges_into_the_same_players_nearby_stack_and_the_client_gets_the_new_amount()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        ContainerItem ducks = Give(session, Ducks(5));
        int slot = Slot(session, ducks);
        session.Input(frame, frame + 3, position: at, inventory: Drop(session.Member.Inventory.Backpack, slot, 2));
        (frame, time) = Stand(session, frame + 3, time, at, 2);
        WorldPickup first = Assert.Single(session.Raid.Pickups.All);
        Assert.True(session.Channels.HasPickup(first.Index));
        session.Sent.Clear();

        Vector3D near = first.Location with { X = first.Location.X + 200, Z = at.Z };
        session.Input(frame, frame + 3, position: near, inventory: Drop(session.Member.Inventory.Backpack, slot, 3));
        WorldPickup merged = Assert.Single(session.Raid.Pickups.All);
        Assert.Equal((5, first.Revision + 1, first.Location, first.Item.Id), (merged.Item.Amount, merged.Revision, merged.Location, merged.Item.Id));
        Assert.Null(session.Member.Inventory.Containers[session.Member.Inventory.Backpack].Items[slot]);
        Assert.StartsWith("merge #0 ", session.Channels.PickupEvents[^1], StringComparison.Ordinal);

        // The dormant pickup opens again with its whole state and goes dormant once more.
        Stand(session, frame + 3, time, near, 2);
        ChannelBunch reopen = Assert.Single(session.Sent, bunch => Spawns(bunch, merged));
        PickupProperties reopened = OpenProperties(session, reopen, merged);
        Assert.Equal(5, reopened.Item!.Amount);
        AssertRests(merged, reopened.Movement);
        Assert.Equal(Bunches.Dormancy, session.Sent.Last(bunch => bunch.Channel == reopen.Channel).CloseReason);
    }

    [Fact]
    public void Drops_out_of_range_of_another_player_or_of_items_that_hardly_stack_do_not_merge()
    {
        ScriptedPlayer session = new();
        WorldPickups pickups = session.Raid.Pickups;
        Vector3D at = session.Member.Spawn.Location;
        WorldPickup first = pickups.Drop(1, 0, Ducks(2), At(at), 1);

        // What counts is how far the pickup is from the player's own place.
        Vector3D aside = first.Location with { Z = at.Z };
        Assert.Same(pickups.Drop(1, 0, Ducks(2), At(aside with { Y = aside.Y + Pickups.MergeDistance - 1 }), 2), pickups.All[first.Index]);
        Assert.Equal(4, pickups.All[first.Index].Item.Amount);

        Assert.NotEqual(first.Index, pickups.Drop(1, 0, Ducks(2), At(aside with { Y = aside.Y + Pickups.MergeDistance + 1 }), 3).Index);
        Assert.NotEqual(first.Index, pickups.Drop(2, 1, Ducks(2), At(at), 4).Index);
        Assert.NotEqual(first.Index, pickups.Drop(1, 0, Ducks(s_maxDucks.Value - 3), At(at), 5).Index);

        ushort ferro = TestGameData.Items.FerroIIndex;
        Assert.True(TestGameData.Items.MaxAmount(ferro) <= Pickups.MergeStackSizeThreshold);
        WorldPickup rifle = pickups.Drop(1, 0, new ContainerItem(ferro, Guid.NewGuid(), 1, 0.5), At(at), 6);
        Assert.NotEqual(rifle.Index, pickups.Drop(1, 0, new ContainerItem(ferro, Guid.NewGuid(), 1, 1), At(at), 7).Index);
        Assert.Equal(6, pickups.All.Count);
        Assert.Equal(6, pickups.All.Select(pickup => pickup.Guid).Distinct().Count());
        Assert.All(pickups.All, pickup => Assert.Same(pickup, pickups.ByTarget(pickup.Interaction)));
        Assert.Null(pickups.ByTarget(first.RootCollider));
    }

    [Fact]
    public void Picking_up_a_whole_stack_fills_the_inventory_floats_it_to_the_picker_and_destroys_it_a_second_later()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        ContainerItem ducks = Give(session, Ducks(4));
        session.Input(frame, frame + 3, position: at, inventory: Drop(session.Member.Inventory.Backpack, Slot(session, ducks)));
        (frame, time) = Stand(session, frame + 3, time, at, 2);
        WorldPickup pickup = Assert.Single(session.Raid.Pickups.All);
        session.Sent.Clear();

        session.Input(frame, frame + 3, pickup.Interaction, pickup.Interaction, at);
        Assert.Equal(ducks, session.Member.Inventory.Containers[session.Member.Inventory.Backpack].Items[0]);
        WorldPickup taken = session.Raid.Pickups.All[pickup.Index];
        Assert.Equal((0, session.Player.Pawn, false), (taken.Item.Amount, taken.PickedUpBy, taken.Destroyed));
        Assert.Equal(1, session.Channels.PickupsTaken);

        // Woken with the picker, no amount, no movement, and the interaction succeeded; then dormant again.
        (frame, time) = Stand(session, frame + 3, time, at, 0.6);
        ChannelBunch wake = Assert.Single(session.Sent, bunch => Spawns(bunch, taken));
        PickupProperties properties = OpenProperties(session, wake, taken);
        Assert.Equal((false, 0, session.Player.Pawn), (properties.ReplicateMovement, properties.Item!.Amount, properties.PickedUpBy));
        Assert.Equal((ulong)CurrentInteractionState.SuccessDisabled,
            Interaction(LastOn(session, wake.Channel, bunch => bunch.CloseReason is null && !bunch.Opened), taken)[PropertyNames.CurrentInteractionState]);
        Assert.True(session.Channels.HasPickup(pickup.Index));
        session.Sent.Clear();

        // A second later the actor is destroyed: the client's dormant channel opens and closes naming only the actor.
        Stand(session, frame, time, at, 1);
        Assert.True(session.Raid.Pickups.All[pickup.Index].Destroyed);
        Assert.StartsWith("destroy #0 ", session.Channels.PickupEvents[^1], StringComparison.Ordinal);
        ChannelBunch destroy = Assert.Single(session.Sent, bunch => bunch.CloseReason == Bunches.Destroyed);
        Assert.True(destroy.Opened);
        BitReader reader = new(destroy.Payload, destroy.PayloadBits);
        Assert.Equal(pickup.Guid, NetGuid.Read(reader));
        Assert.Equal(0, reader.Remaining);
        Assert.False(session.Channels.HasPickup(pickup.Index));
    }

    [Fact]
    public void With_a_full_backpack_only_what_fits_is_picked_up_and_the_rest_stays()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        while (session.Member.Inventory.PickUp(Ducks(s_maxDucks.Value)) == s_maxDucks.Value)
        {
        }

        int backpack = session.Member.Inventory.Backpack;
        session.Input(frame, frame + 3, position: at, inventory: Drop(backpack, 0, 3));
        session.Input(frame + 3, frame + 6, position: at, inventory: Drop(backpack, 1, 2));
        WorldPickup pickup = Assert.Single(session.Raid.Pickups.All);
        Assert.Equal(5, pickup.Item.Amount);
        Assert.Equal(3, session.Member.Inventory.PickUp(Ducks(3)));
        (frame, time) = Stand(session, frame + 6, time, at, 3);
        session.Sent.Clear();

        // A merge, the landing and the partial pickup changed it.
        session.Input(frame, frame + 3, pickup.Interaction, pickup.Interaction, at);
        WorldPickup rest = session.Raid.Pickups.All[pickup.Index];
        Assert.Equal((3, (ulong?)null, 3), (rest.Item.Amount, rest.PickedUpBy, rest.Revision));
        Assert.Equal(s_maxDucks.Value, session.Member.Inventory.Containers[backpack].Items[1]!.Amount);
        Assert.EndsWith("2 of item " + s_duck.Value + " x5 by 42, 3 left", session.Channels.PickupEvents[^1], StringComparison.Ordinal);

        Stand(session, frame + 3, time, at, 3);
        Assert.False(session.Raid.Pickups.All[pickup.Index].Destroyed);
        Assert.Equal(3, OpenProperties(session, Assert.Single(session.Sent, bunch => Spawns(bunch, rest)), rest).Item!.Amount);
        Assert.True(session.Channels.HasPickup(pickup.Index));
    }

    /// <summary>The client lets the gun fly to its character as soon as it fits anywhere, so a refusal would show a pickup that comes back.</summary>
    [Fact]
    public void With_a_full_backpack_a_gun_goes_into_a_free_weapon_slot()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        RaidInventory inventory = session.Member.Inventory;
        Assert.Null(inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]);
        (uint frame, double time) = Ready(session, at);
        for (int pick = 0; pick < 200 && inventory.PickUp(Ducks(s_maxDucks.Value)) > 0; pick++)
        {
        }

        Assert.DoesNotContain(null, inventory.Containers[inventory.Backpack].Items);
        ContainerItem gun = new(TestGameData.Items.FerroIIndex, Guid.NewGuid(), 1, 0.5);
        WorldPickup pickup = session.Raid.Pickups.Drop(1, 0, gun, At(at), 1);
        (frame, time) = Stand(session, frame, time, at, 3);
        Assert.True(session.Channels.HasPickup(pickup.Index));

        session.Input(frame, frame + 3, pickup.Interaction, pickup.Interaction, at);
        Assert.Equal(1, session.Channels.PickupsTaken);
        Assert.Equal(session.Player.Pawn, session.Raid.Pickups.All[pickup.Index].PickedUpBy);
        Assert.Equal(gun.Id, inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!.Id);
        // Its client gets the gun's object, to draw it with.
        Stand(session, frame + 3, time, at, 3);
        Assert.Single(session.ItemObjectBlocks(), block => block.Item.ClassGuid == session.Raid.Imports.Classes[TestGameData.Items.FerroI.ItemClass]);
    }

    /// <summary>The client sees the durability in steps, or nothing for full; the raid keeps it exactly.</summary>
    [Theory]
    [InlineData(0, -128)]
    [InlineData(0.123456789, -97)]
    [InlineData(1, null)]
    public void A_worn_gun_on_the_ground_shows_its_durability_and_keeps_it_when_picked_up(double durability, int? shown)
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        RaidInventory inventory = session.Member.Inventory;
        (uint frame, double time) = Ready(session, at);
        session.Sent.Clear();
        ContainerItem gun = new(TestGameData.Items.FerroIIndex, Guid.NewGuid(), 1, durability);
        WorldPickup pickup = session.Raid.Pickups.Drop(1, 0, gun, At(at), 1);
        (frame, _) = Stand(session, frame, time, at, 3);
        PickupProperties opened = OpenProperties(session, session.Sent.First(bunch => Spawns(bunch, pickup)), pickup);
        Assert.Equal(shown, opened.Item!.QuantizedDurability);

        session.Input(frame, frame + 3, pickup.Interaction, pickup.Interaction, at);
        ContainerItem taken = Assert.Single(inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>(), item => item.Id == gun.Id);
        Assert.Equal(durability, taken.Durability);
    }

    [Fact]
    public void The_first_of_two_players_grabbing_a_pickup_gets_it_and_the_other_sees_it_destroyed()
    {
        // One party, so the two start side by side.
        ScriptedPlayer first = new(party: [42, 43]);
        ScriptedPlayer second = new(first, 43, reserved: true);
        Vector3D at = first.Member.Spawn.Location;
        Vector3D other = second.Member.Spawn.Location;
        (uint frame, double time) = Ready(first, at);
        (uint otherFrame, time) = Ready(second, other, time);
        ContainerItem ducks = Give(first, Ducks(4));
        first.Input(frame, frame + 3, position: at, inventory: Drop(first.Member.Inventory.Backpack, Slot(first, ducks)));
        WorldPickup pickup = Assert.Single(first.Raid.Pickups.All);
        frame += 3;
        // Until both clients have it and it went dormant for the other.
        for (int step = 0; step < 20 && !(first.Channels.HasPickup(pickup.Index) && second.Channels.HasPickup(pickup.Index) && second.Channels.PickupChannelsInUse == 0); step++)
        {
            first.Input(frame, frame + 3, position: at);
            first.Service(time);
            second.Input(otherFrame, otherFrame + 3, position: other);
            second.Service(time);
            (frame, otherFrame, time) = (frame + 3, otherFrame + 3, time + 0.3);
        }

        Assert.True(first.Channels.HasPickup(pickup.Index));
        Assert.True(second.Channels.HasPickup(pickup.Index));
        uint version = second.Member.Inventory.Version;

        first.Input(frame, frame + 3, pickup.Interaction, pickup.Interaction, at);
        second.Input(otherFrame, otherFrame + 3, pickup.Interaction, pickup.Interaction, other);
        Assert.Equal(first.Player.Pawn, first.Raid.Pickups.All[pickup.Index].PickedUpBy);
        Assert.Equal((1, 0), (first.Channels.PickupsTaken, second.Channels.PickupsTaken));
        Assert.Equal(version, second.Member.Inventory.Version);
        Assert.EndsWith("by 43 ignored: already taken", first.Channels.PickupEvents[^1], StringComparison.Ordinal);

        // The other client gets the pickup state, then the destroy.
        second.Sent.Clear();
        for (int step = 0; step < 8; step++)
        {
            (otherFrame, time) = (otherFrame + 3, time + 0.3);
            second.Input(otherFrame, otherFrame + 3, position: other);
            second.Service(time);
        }

        Assert.Equal(0, second.Channels.InputDecodeFailures);
        Assert.Equal(first.Player.Pawn, OpenProperties(second, Assert.Single(second.Sent, bunch => Spawns(bunch, pickup)), pickup).PickedUpBy);
        Assert.Contains(second.Sent, bunch => bunch.CloseReason == Bunches.Destroyed);
        Assert.False(second.Channels.HasPickup(pickup.Index));
    }

    [Fact]
    public void A_pickup_is_relevant_within_its_net_cull_distance_until_it_is_picked_up()
    {
        ScriptedPlayer session = new();
        WorldPickups pickups = session.Raid.Pickups;
        Vector3D at = session.Member.Spawn.Location;
        WorldPickup pickup = pickups.Drop(1, 0, Ducks(2), At(at), 1);
        Vector3D lies = pickup.Location;
        Assert.Same(pickup, Assert.Single(pickups.Relevant(lies with { X = lies.X + Pickups.NetCullDistance })));
        Assert.Empty(pickups.Relevant(lies with { X = lies.X + Pickups.NetCullDistance + 1 }));

        Assert.Equal(2, pickups.PickUp(pickup.Index, 1, session.Member.Inventory, session.Player.Pawn, 10));
        Assert.Empty(pickups.Relevant(at));
        pickups.Expire(10 + WorldPickups.DestroySeconds - 0.01);
        Assert.False(pickups.All[pickup.Index].Destroyed);
        pickups.Expire(10 + WorldPickups.DestroySeconds);
        Assert.True(pickups.All[pickup.Index].Destroyed);
    }

    [Fact]
    public void A_player_who_comes_later_gets_a_resting_drop_asleep_where_it_lies()
    {
        ScriptedPlayer first = new(party: [42, 43]);
        Vector3D at = first.Member.Spawn.Location;
        (uint frame, double time) = Ready(first, at);
        ContainerItem ducks = Give(first, Ducks(4));
        first.Input(frame, frame + 3, position: at, inventory: Drop(first.Member.Inventory.Backpack, Slot(first, ducks)));
        (_, time) = Stand(first, frame + 3, time, at, 3);
        WorldPickup rest = Assert.Single(first.Raid.Pickups.All);
        Assert.False(rest.Falling);

        ScriptedPlayer second = new(first, 43, reserved: true);
        (_, time) = Ready(second, second.Member.Spawn.Location, time);

        Assert.True(second.Channels.HasPickup(rest.Index));
        AssertRests(rest, OpenProperties(second, Assert.Single(second.Sent, bunch => Spawns(bunch, rest)), rest).Movement);

        // Nothing moves any more: the raid keeps the very same pickup.
        first.Raid.Pickups.Advance(first.Raid.WorldSeconds(time + 60));
        Assert.Same(rest, first.Raid.Pickups.All[rest.Index]);
    }

    [Fact]
    public void Next_to_a_hatch_a_player_lets_go_of_items_at_their_own_place()
    {
        ScriptedPlayer session = new();
        Vector3D hatch = session.Raid.Hatches.Hatches[0].Placement.Location;

        PickupRelease toward = session.Raid.Release(session.Member, hatch with { X = hatch.X - 250 }, 0);
        PickupRelease away = session.Raid.Release(session.Member, hatch with { X = hatch.X - 250 }, 180);
        PickupRelease far = session.Raid.Release(session.Member, hatch with { X = hatch.X - 5000 }, 0);

        Assert.Equal((true, true), (toward.Blocked, toward.OnRaidActor));
        Assert.Equal((false, true), (away.Blocked, away.OnRaidActor));
        Assert.Equal((false, false), (far.Blocked, far.OnRaidActor));
    }

    [Fact]
    public void A_pickup_taken_while_it_falls_stops_falling()
    {
        ScriptedPlayer session = new();
        WorldPickups pickups = session.Raid.Pickups;
        WorldPickup pickup = pickups.Drop(1, 0, Ducks(4), At(session.Member.Spawn.Location), 1);
        pickups.Advance(1.2);
        Vector3D reached = pickups.All[pickup.Index].Location;
        Assert.InRange(pickup.Location.Z - reached.Z, 17, 22);

        Assert.Equal(4, pickups.PickUp(pickup.Index, 1, session.Member.Inventory, session.Player.Pawn, 10));
        pickups.Advance(1.4);

        Assert.Equal((reached, false), (pickups.All[pickup.Index].Location, pickups.All[pickup.Index].Falling));
    }

    [Fact]
    public void An_open_pickup_channel_gets_only_what_changed()
    {
        ScriptedPlayer session = new();
        WorldPickups pickups = session.Raid.Pickups;
        WorldPickup pickup = pickups.Drop(1, 0, Ducks(2), At(session.Member.Spawn.Location), 1);
        pickups.PickUp(pickup.Index, 1, session.Member.Inventory, session.Player.Pawn, 10);
        WorldPickup taken = pickups.All[pickup.Index];

        ChannelBunch update = pickups.UpdateBunch(taken, 300);
        BitReader reader = new(update.Payload, update.PayloadBits);
        ActorContentBlock actor = ActorContentBlock.Read(reader);
        Dictionary<ulong, string> objects = new() { [session.Player.Pawn] = PlayerClasses.Pawn.Class };
        PickupProperties properties = PickupProperties.FromValues(new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole], objects))
            .Decode(new PropertyLayout(GameReplication.Catalog, Pickups.ActorClass), actor, swapActorRoles: false));
        Assert.Equal(new PickupProperties { ReplicateMovement = false, Item = new PickupItem { Amount = 0 }, PickedUpBy = session.Player.Pawn }, properties);
        StableSubobjectContent interaction = StableSubobjectContent.Read(reader);
        Assert.Equal(pickup.Interaction, interaction.Guid);
        Assert.Equal(new Dictionary<string, object?> { [PropertyNames.CurrentInteractionState] = (ulong)CurrentInteractionState.SuccessDisabled },
            new PropertyCodec(new ValueCodec(GameReplication.Catalog, [DoorClasses.InteractionState])).Decode(new PropertyLayout(GameReplication.Catalog, Pickups.InteractionClass), interaction.Content));
        Assert.Equal(0, reader.Remaining);
    }

    [Fact]
    public async Task An_operator_spawned_stack_falls_to_the_ground_ahead_of_the_player_and_their_client_picks_it_up()
    {
        Vector3D at = new ScriptedPlayer().Member.Spawn.Location;
        double floor = at.Z - 30;
        ScriptedPlayer session = new(collision: Floor(at with { Z = floor }));
        session.Possess();
        (uint frame, double time) = Stand(session, 30, 100, at, 16);
        RaidAdmin admin = AdminCommands.For(session);
        ushort ammo = TestGameData.Items.HeavyAmmoIndex;
        int stack = TestGameData.Items.MaxAmount(ammo);
        HashSet<ushort> ammoIndexes = [ammo];
        int carried = session.Member.Inventory.Carrying(ammoIndexes);
        session.Sent.Clear();

        AdminResult result = await AdminCommands.Run(admin, AdminApi.SpawnItem, "42", ItemTechnicalNames.HeavyAmmo, stack.ToString(CultureInfo.InvariantCulture));
        WorldPickup pickup = session.Raid.Pickups.All[^1];
        Assert.Equal(200, result.StatusCode);
        Assert.Equal((ammo, stack, true, 0L), (pickup.Item.AssetIndex, pickup.Item.Amount, pickup.FromRaid, pickup.DroppedBy));
        string location = string.Create(CultureInfo.InvariantCulture, $"({pickup.Location.X:0}, {pickup.Location.Y:0}, {pickup.Location.Z:0})");
        Assert.Equal($"Spawned pickup #{pickup.Index} ({ItemTechnicalNames.HeavyAmmo} x{stack}) id 0x{pickup.Guid:x} at {location}, falling to the ground in front of 42.",
            Assert.Single(result.Reply.Lines));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"spawn #{pickup.Index} item {ammo} x{stack} for 42 at ({pickup.Location.X:0},{pickup.Location.Y:0},{pickup.Location.Z:0}) guid 0x{pickup.Guid:x}"),
            session.Channels.PickupEvents[^1]);

        // It leaves the character as a drop does, a metre ahead along the facing, and falls to the floor below the feet.
        double heading = pickup.Rotation.Yaw * Math.PI / 180;
        Assert.InRange(((pickup.Location.X - at.X) * Math.Cos(heading)) + ((pickup.Location.Y - at.Y) * Math.Sin(heading)), 99, 101);

        // The client gets it as a drop of no player, then picks it up into the inventory.
        (frame, time) = Stand(session, frame, time, at, 3);
        WorldPickup rest = session.Raid.Pickups.All[pickup.Index];
        Assert.False(rest.Falling);
        Assert.InRange(rest.Location.Z, floor - 1, floor + 20);
        Assert.StartsWith($"rest #{pickup.Index} at (", session.Channels.PickupEvents[^1], StringComparison.Ordinal);
        Assert.True(session.Channels.HasPickup(pickup.Index));
        PickupProperties properties = OpenProperties(session, Assert.Single(session.Sent, bunch => Spawns(bunch, pickup)), pickup);
        Assert.Equal((pickup.DroppedAt, null, stack), (properties.DropServerWorldTime, properties.DroppingPlayerId, properties.Item!.Amount));

        session.Input(frame, frame + 3, pickup.Interaction, pickup.Interaction, at);
        Assert.Equal(carried + stack, session.Member.Inventory.Carrying(ammoIndexes));
        Assert.Equal(session.Player.Pawn, session.Raid.Pickups.All[pickup.Index].PickedUpBy);
        Stand(session, frame + 3, time, at, 1.5);
        Assert.True(session.Raid.Pickups.All[pickup.Index].Destroyed);
    }

    [Fact]
    public async Task A_spawned_door_key_lands_level_with_the_feet_without_collision_and_once_picked_up_is_what_its_door_asks_for()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        DoorKey key = session.Raid.Doors.Doors.First(door => door.Keys.Count > 0).Keys[0];
        ItemDefinition item = TestGameData.Data.Items.All.First(item => key.AssetIndexes.Contains(checked((ushort)item.UsableIndex)));
        RaidAdmin admin = AdminCommands.For(session);

        AdminResult two = await AdminCommands.Run(admin, AdminApi.SpawnItem, "42", item.TechnicalName, "2");
        AdminResult result = await AdminCommands.Run(admin, AdminApi.SpawnItem, "42", item.TechnicalName);
        WorldPickup pickup = session.Raid.Pickups.All[^1];

        Assert.Equal((400, "invalid_quantity", $"{item.TechnicalName} does not stack: the quantity must be 1."), (two.StatusCode, two.Reply.Error, Assert.Single(two.Reply.Lines)));
        Assert.Equal(200, result.StatusCode);
        Assert.Equal(0, session.Member.Inventory.Carrying(key.AssetIndexes));

        (frame, time) = Stand(session, frame, time, at, 3);
        Assert.InRange(session.Raid.Pickups.All[pickup.Index].Location.Z, at.Z - 1, at.Z + 20);
        session.Input(frame, frame + 3, pickup.Interaction, pickup.Interaction, at);
        Assert.True(session.Member.Inventory.Carrying(key.AssetIndexes) >= key.Amount);
        Stand(session, frame + 3, time, at, 1);
    }

    [Fact]
    public async Task Spawn_item_refuses_unknown_items_bad_quantities_unknown_players_and_full_pickup_channels()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        RaidAdmin admin = AdminCommands.For(session);
        int stack = TestGameData.Items.MaxAmount(TestGameData.Items.HeavyAmmoIndex);

        AdminResult unpossessed = await AdminCommands.Run(admin, AdminApi.SpawnItem, "42", ItemTechnicalNames.HeavyAmmo);
        (uint frame, double time) = Ready(session, at);
        AdminResult unknown = await AdminCommands.Run(admin, AdminApi.SpawnItem, "42", "DA_Item_NoSuchItem");
        AdminResult currency = await AdminCommands.Run(admin, AdminApi.SpawnItem, "42", ItemTechnicalNames.Coins);
        AdminResult tooMany = await AdminCommands.Run(admin, AdminApi.SpawnItem, "42", ItemTechnicalNames.HeavyAmmo, (stack + 1).ToString(CultureInfo.InvariantCulture));
        AdminResult none = await AdminCommands.Run(admin, AdminApi.SpawnItem, "42", ItemTechnicalNames.HeavyAmmo, "0");
        AdminResult stranger = await AdminCommands.Run(admin, AdminApi.SpawnItem, "43", ItemTechnicalNames.HeavyAmmo);

        Assert.Equal((409, "player_not_possessed"), (unpossessed.StatusCode, unpossessed.Reply.Error));
        Assert.Equal((404, "no_such_item", "No item has the technical name DA_Item_NoSuchItem."), (unknown.StatusCode, unknown.Reply.Error, Assert.Single(unknown.Reply.Lines)));
        Assert.Equal((409, "item_not_carried"), (currency.StatusCode, currency.Reply.Error));
        Assert.Equal((400, "invalid_quantity", $"{ItemTechnicalNames.HeavyAmmo} stacks up to {stack}: the quantity must be 1 to {stack}."),
            (tooMany.StatusCode, tooMany.Reply.Error, Assert.Single(tooMany.Reply.Lines)));
        Assert.Equal((400, AdminApi.InvalidCommand, "The quantity 0 is not a whole number of at least 1."), (none.StatusCode, none.Reply.Error, Assert.Single(none.Reply.Lines)));
        Assert.Equal((404, AdminApi.PlayerNotFound), (stranger.StatusCode, stranger.Reply.Error));
        Assert.DoesNotContain(session.Raid.Pickups.All, pickup => pickup.FromRaid);

        // Every pickup channel busy: more pickups around the player than channels, none delivered yet.
        session.HoldAcknowledgements = true;
        for (int index = 0; index < 2 * session.Raid.Channels.Pickups.Count; index++)
        {
            session.Raid.Pickups.Place(Ducks(1), at, default);
        }

        Stand(session, frame, time, at, 3);
        Assert.Equal(session.Raid.Channels.Pickups.Count, session.Channels.PickupChannelsInUse);
        AdminResult full = await AdminCommands.Run(admin, AdminApi.SpawnItem, "42", ItemTechnicalNames.HeavyAmmo);
        Assert.Equal((409, "no_pickup_channels"), (full.StatusCode, full.Reply.Error));
        Assert.DoesNotContain(session.Raid.Pickups.All, pickup => pickup.FromRaid);
    }

    // A wide floor whose top is at a height, blocking items, with a square
    // hole around a point so a character standing there is not on it: four slabs around the hole.
    private static MapCollision Floor(Vector3D top)
    {
        const double Hole = 40;
        const double Reach = 2000;
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        int slab = builder.AddBody(SyntheticMaps.Body("slab", boxes: [SyntheticMaps.Box(new Vector3((float)((Reach - Hole) / 2), (float)Reach, 10))]));
        int strip = builder.AddBody(SyntheticMaps.Body("strip", boxes: [SyntheticMaps.Box(new Vector3((float)Hole, (float)((Reach - Hole) / 2), 10))]));
        const double Middle = (Reach + Hole) / 2;
        foreach ((int body, double x, double y) in (ReadOnlySpan<(int, double, double)>)[(slab, Middle, 0), (slab, -Middle, 0), (strip, 0, Middle), (strip, 0, -Middle)])
        {
            builder.AddPlacement(body, cell, SyntheticMaps.At(top.X + x, top.Y + y, top.Z - 10), CollisionChannelMask.Of(CollisionChannel.WorldDynamic));
        }

        return builder.Build();
    }

    // A character standing at a place, facing along X.
    private static PickupRelease At(Vector3D feet) => new(feet, PlayerStartCapsule.Group.HalfHeight, 0);

    internal static ContainerItem Ducks(int amount) => new(s_duck.Value, Guid.NewGuid(), amount, 1);

    private static InventoryCommand Drop(int container, int slot, int amount = 0)
    {
        ItemContainerSlot from = new(new ItemContainerHandle(container, 0), checked((ushort)slot));
        return new InventoryCommand(amount == 0 ? InventoryCommandType.DropItem : InventoryCommandType.DropPartialItem, from, from, amount, new ItemContainerHandle(-1, ushort.MaxValue));
    }

    // Puts an item into the player's backpack, as a pickup would.
    private static ContainerItem Give(ScriptedPlayer session, ContainerItem item)
    {
        Assert.Equal(item.Amount, session.Member.Inventory.PickUp(item));
        return item;
    }

    private static int Slot(ScriptedPlayer session, ContainerItem item) =>
        session.Member.Inventory.Containers[session.Member.Inventory.Backpack].Items.ToList().FindIndex(slot => slot?.Id == item.Id);

    // Possession and settled frames at a place, then standing there until map actors may go to the client; returns
    // the next input frame and service time.
    private static (uint Frame, double At) Ready(ScriptedPlayer session, Vector3D at, double from = 100)
    {
        session.Possess();
        (uint frame, double time) = session.Settle(30, from, at);
        return Stand(session, frame, time, at, 16);
    }

    // Standing inputs at a place for some seconds, with a service every step.
    private static (uint Frame, double At) Stand(ScriptedPlayer session, uint frame, double at, Vector3D position, double seconds, double step = 0.3)
    {
        for (double end = at + seconds; at < end; at += step)
        {
            session.Input(frame, frame + 3, position: position);
            session.Service(at);
            frame += 3;
        }

        return (frame, at);
    }

    private static IReadOnlyList<ulong> ExportRoots(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Roots;

    // Whether a bunch opens a channel spawning (or naming again) the pickup.
    private static bool Spawns(ChannelBunch bunch, WorldPickup pickup)
    {
        if (!bunch.Opened || bunch.CloseReason is not null || !bunch.MustBeMapped)
        {
            return false;
        }

        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        MustMapGuids.Read(reader);
        return NetGuid.Read(reader) == pickup.Guid;
    }

    private static ChannelBunch LastOn(ScriptedPlayer session, int channel, Func<ChannelBunch, bool> match) =>
        session.Sent.Last(bunch => bunch.Channel == channel && match(bunch));

    // The pickup's properties in the bunch that opens its channel.
    private static PickupProperties OpenProperties(ScriptedPlayer session, ChannelBunch bunch, WorldPickup pickup)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        Assert.Equal([session.Raid.Pickups.Archetype, pickup.DataAsset], MustMapGuids.Read(reader).Guids);
        Assert.Equal((pickup.Guid, session.Raid.Pickups.Archetype, 0UL), (NetGuid.Read(reader), NetGuid.Read(reader), NetGuid.Read(reader)));

        // The spawn: a location in doubles, a rotation of up to three 16-bit axes, no scale and no velocity.
        Assert.Equal((true, false), (reader.ReadBit(), reader.ReadBit()));
        double[] spawned = [.. Enumerable.Range(0, 3).Select(_ => BitConverter.UInt64BitsToDouble(reader.ReadBits(64)))];
        if (reader.ReadBit())
        {
            for (int axis = 0; axis < 3; axis++)
            {
                _ = reader.ReadBit() ? reader.ReadBits(16) : 0;
            }
        }

        Assert.Equal((false, false), (reader.ReadBit(), reader.ReadBit()));
        ActorContentBlock block = ActorContentBlock.Read(reader);
        Assert.Equal(0, reader.Remaining);
        PickupProperties properties = Properties(session, block, pickup);

        // The actor spawns where its movement says it is.
        Vector3D at = Assert.IsType<RepMovement>(properties.Movement).Location;
        Assert.InRange(Math.Abs(at.X - spawned[0]) + Math.Abs(at.Y - spawned[1]) + Math.Abs(at.Z - spawned[2]), 0, 2);
        return properties;
    }

    // A pickup that rests: a sleeping body where the raid has it.
    private static void AssertRests(WorldPickup pickup, RepMovement? movement)
    {
        Assert.NotNull(movement);
        Assert.Equal((pickup.Location, default, default, true, true),
            (movement.Location, movement.LinearVelocity, movement.AngularVelocity, movement.RepPhysics, movement.SimulatedPhysicSleep));
    }

    private static PickupProperties Properties(ScriptedPlayer session, ActorContentBlock block, WorldPickup pickup)
    {
        Dictionary<ulong, string> objects = new() { [pickup.DataAsset] = Pickups.DataAssetClass, [session.Player.Pawn] = PlayerClasses.Pawn.Class };
        foreach (WorldPlayer player in session.Raid.Players.Select(member => session.Raid.State.FindPlayer(member.Id)).OfType<WorldPlayer>())
        {
            objects[player.Pawn] = PlayerClasses.Pawn.Class;
        }

        return PickupProperties.FromValues(new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole], objects))
            .Decode(new PropertyLayout(GameReplication.Catalog, Pickups.ActorClass), block, swapActorRoles: false));
    }

    // The pickup interaction's state in a bunch on its open channel.
    private static Dictionary<string, object?> Interaction(ChannelBunch bunch, WorldPickup pickup)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        StableSubobjectContent component = StableSubobjectContent.Read(reader);
        Assert.Equal(pickup.Interaction, component.Guid);
        Dictionary<ulong, string> components = new() { [pickup.RootCollider] = Pickups.RootColliderClass };
        return new PropertyCodec(new ValueCodec(GameReplication.Catalog, [DoorClasses.InteractionState], components))
            .Decode(new PropertyLayout(GameReplication.Catalog, Pickups.InteractionClass), component.Content);
    }
}
