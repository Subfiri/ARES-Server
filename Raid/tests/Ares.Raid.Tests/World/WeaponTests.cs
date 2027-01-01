using Ares.Common.Game.Inventory;
using Ares.Raid.World;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class WeaponTests
{
    private const ulong Fire = (1UL << WeaponProtocol.FireDownBit) | (1UL << WeaponProtocol.AllowPrimaryBit);
    private const ulong Reload = 1UL << WeaponProtocol.ReloadDownBit;

    [Theory]
    [InlineData(GameNames.Items.FerroI, 0xD0674436U)]
    [InlineData(GameNames.Items.Unarmed, 0xD0674436U)]
    [InlineData(GameNames.Items.RaiderTool, 0xB63AEA3CU)]
    [InlineData("DA_Item_AssaultRifle_Heavy_01", 0xD0674436U)]
    [InlineData("DA_Item_Shotgun_PumpAction_01", 0xD0674436U)]
    [InlineData("DA_Item_SniperRifle_BoltAction_Medium_01", 0xD0674436U)]
    public void Held_item_class_exports_carry_their_own_network_checksums(string item, uint expected)
    {
        ItemDefinition definition = TestGameData.Data.Items.ByTechnicalName[item];
        string itemClass = definition.ItemClass;
        // A firearm's class goes out with the character that carries it.
        ScriptedPlayer session = new(loadout: TestGameData.Items.Firearms.ContainsKey(checked((ushort)definition.UsableIndex)) ? WithWeapons(weapon: definition.AssetId) : WithWeapons());
        session.Flush("exports");
        ulong guid = session.Raid.Imports.Classes[itemClass];
        StaticObjectExport exported = Assert.Single(session.Sent.Where(bunch => bunch.PackageExports)
            .SelectMany(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values)
            .OfType<StaticObjectExport>(), export => export.Guid == guid);
        Assert.Equal(expected, exported.Checksum);
    }

    [Fact]
    public void Populated_containers_precede_item_creation_registration_and_simulation_references()
    {
        ScriptedPlayer session = new(loadout: WithWeapons());
        session.Possess();
        ContainerItem gun = session.Member.Inventory.Containers[session.Member.Inventory.Loadout].Items[0]!;
        ulong itemGuid = session.Player.HeldItems[gun.Id];
        Assert.DoesNotContain(session.ItemObjectBlocks(), block => block.Item.Guid == itemGuid);
        session.Sent.Clear();
        session.Input(30, 33, position: session.Member.Spawn.Location);
        session.Service(100);
        Dictionary<int, PendulumSlot> initial = session.PawnFrame(session.SpawnState);
        Assert.Equal((ulong)WeaponProtocol.FirstWeaponSlot, Inventory(initial, WeaponProtocol.InventoryCurrentField));
        Assert.Equal(0UL, ItemReference(initial, WeaponProtocol.FirstWeaponSlot));
        session.Input(33, 36, position: session.Member.Spawn.Location);
        session.Sent.Clear();
        session.Service(100.1);
        Dictionary<int, PendulumSlot> populated = session.PawnFrame(initial);
        Assert.Equal(0UL, ItemReference(populated, WeaponProtocol.FirstWeaponSlot));
        Assert.Empty(session.ItemObjectBlocks());

        // All the held items' objects go in one bunch on the controller's channel, owned by the character.
        session.Sent.Clear();
        session.Service(100.2);
        List<(ChannelBunch Bunch, DynamicSubobjectContent Item)> created = session.ItemObjectBlocks();
        Assert.Equal(session.Player.HeldItems.Values, created.Select(block => block.Item.Guid));
        Assert.Single(created.Select(block => block.Bunch).Distinct());
        DynamicSubobjectContent item = Assert.Single(created, block => block.Item.Guid == itemGuid).Item;
        Assert.Equal(session.Raid.Imports.Classes[TestGameData.Items.FerroI.ItemClass], item.ClassGuid);
        Dictionary<ulong, string> objects = session.Raid.State.Objects([]);
        foreach (ulong guid in session.Player.HeldItems.Values)
        {
            objects[guid] = ClassPaths.ItemBase;
        }
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole], objects));
        Dictionary<string, object?> values = codec.Decode(new PropertyLayout(GameReplication.Catalog, ClassPaths.ItemBase), item.Content);
        string expected = gun.Id.ToString("N");
        Assert.Equal(expected, string.Concat(((string[])[PropertyNames.A, PropertyNames.B, PropertyNames.C, PropertyNames.D])
            .Select(name => unchecked((uint)Assert.IsType<int>(values[$"{PropertyNames.Id}.{name}"])).ToString("x8", System.Globalization.CultureInfo.InvariantCulture))));
        Assert.Equal(gun.Durability, values[PropertyNames.DurabilityVal]);
        Assert.Equal(gun.ModContainerId, values.GetValueOrDefault($"{PropertyNames.SubItemContainer}.{PropertyNames.Id}") as int?);
        Assert.Equal(0, values[PropertyNames.QualityLevel]);
        Assert.DoesNotContain(session.Sent, IsReference);
        session.Sent.Clear();
        session.Service(100.3);
        ChannelBunch references = Assert.Single(session.Sent, IsReference);
        StableSubobjectContent known = StableSubobjectContent.Read(new BitReader(references.Payload, references.PayloadBits));
        Assert.Equal(session.Player.HeldItems.Values.Select(guid => (object?)guid), Assert.IsType<IReadOnlyList<object?>>(codec.Decode(
            new PropertyLayout(GameReplication.Catalog, ClassPaths.InventoryComponent), known.Content)[PropertyNames.KnownReplicatedItems], exactMatch: false));
        session.Input(36, 39, position: session.Member.Spawn.Location);
        session.Sent.Clear();
        session.Service(100.4);
        Dictionary<int, PendulumSlot> linked = session.PawnFrame(populated);
        Assert.Equal(itemGuid, ItemReference(linked, WeaponProtocol.FirstWeaponSlot));
        foreach ((int slot, int handle, int field) in ((int, int, int)[])
            [(InventoryBlackboard.MeleeSlot, HandItemFields.RaiderToolHandle, HandItemFields.RaiderToolItemInstanceField),
                (InventoryBlackboard.UnarmedSlot, WeaponProtocol.UnarmedHandle, HandItemFields.UnarmedItemInstanceField)])
        {
            ContainerItem hand = session.Member.Inventory.Containers[session.Member.Inventory.Loadout].Items[slot]!;
            PendulumSlot node = linked[handle];
            Assert.Equal(session.Player.HeldItems[hand.Id], PendulumCodec.Integer(
                PendulumRegistry.Descriptors[Assert.NotNull(node.DescriptorId)].Fields[field], node.Value));
        }
        Assert.True(session.Member.Inventory.Apply(Swap(session.Member.Inventory.Loadout, 0, session.Member.Inventory.Loadout, 1)));
        session.Input(39, 42, position: session.Member.Spawn.Location);
        session.Sent.Clear();
        session.Service(100.5);
        Dictionary<int, PendulumSlot> moved = session.PawnFrame(linked);
        Assert.Equal(itemGuid, ItemReference(moved, WeaponProtocol.FirstWeaponSlot + 1));
        return;

        static ulong Inventory(Dictionary<int, PendulumSlot> frame, int field) => PendulumCodec.Integer(
            PendulumRegistry.Descriptors[WeaponProtocol.InventoryDescriptor].Fields[field], frame[WeaponProtocol.InventorySlot].Value);

        static ulong ItemReference(Dictionary<int, PendulumSlot> frame, int slot) => PendulumCodec.Integer(
            PendulumRegistry.Descriptors[WeaponProtocol.WeaponDescriptor].Fields[WeaponProtocol.WeaponItemInstanceField], frame[slot].Value);

        bool IsReference(ChannelBunch bunch)
        {
            if (bunch.Channel != 6 || Subobject(bunch) != session.Player.Inventory)
            {
                return false;
            }

            StableSubobjectContent content = StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits));
            return codec.Decode(new PropertyLayout(GameReplication.Catalog, ClassPaths.InventoryComponent), content.Content)
                .ContainsKey(PropertyNames.KnownReplicatedItems);
        }

        static ulong Subobject(ChannelBunch bunch)
        {
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            reader.ReadBit();
            return reader.ReadBit() ? 0 : NetGuid.Read(reader);
        }
    }

    // A weapon that leaves its hand slot ends its variable in the character's next frame, its slot staying laid out. The
    // movement nodes that later take that slot find it empty: no frame lays a slot out anew while the client still holds
    // a weapon in it (the client would read a weapon out of the bits that follow).
    [Fact]
    public void A_dropped_weapons_variable_ends_before_movement_nodes_take_its_slot()
    {
        const int Secondary = WeaponProtocol.FirstWeaponSlot + 1;
        ScriptedPlayer session = new(loadout: WithWeapons(secondary: TestGameData.Items.FerroI.AssetId));
        session.Possess();
        Vector3D spawn = session.Member.Spawn.Location;
        Dictionary<int, PendulumSlot> seen = session.SpawnState;
        (uint frame, double at) = (30, 100);
        for (int step = 0; step < 10 && session.Channels.BlackboardFrames < ScriptedPlayer.SettledFrames; step++)
        {
            Step(3);
        }

        Assert.Equal(WeaponProtocol.WeaponDescriptor, seen[Secondary].DescriptorId);

        // Dropped: the variable ends and the slot keeps its place.
        Step(3, InventoryTests.Drop(session.Member.Inventory.Loadout, InventoryBlackboard.Firearm2Slot));
        NextFrame();
        Assert.Equal((WeaponProtocol.FirstWeaponPosition + 1, 1, null), (seen[Secondary].Position, seen[Secondary].Size, seen[Secondary].DescriptorId));

        // A dodge roll lays out movement node slots from the dropped weapon's slot on.
        uint pressed = frame + 5;
        for (int step = 0; step < 70; step++)
        {
            Step(1, forward: 100, buttons: frame + 1 == pressed ? MovementButtons.DodgeRoll : MovementButtons.None);
        }

        // The next frame (dropped ammunition) leaves the slot empty in its place and has the ground node past it.
        Step(3, InventoryTests.Drop(session.Member.Inventory.Backpack, 5));
        NextFrame();
        Assert.Equal((WeaponProtocol.FirstWeaponPosition + 1, 1, null), (seen[Secondary].Position, seen[Secondary].Size, seen[Secondary].DescriptorId));
        Assert.True(Assert.Single(seen.Values, slot => slot.DescriptorId == PawnGroundNodeState.DescriptorId).Slot > Secondary);
        return;

        // Input frames at the spawn, a service, and the character's frame when one went out (decoded as the client does).
        void Step(uint ticks, InventoryCommand? inventory = null, sbyte? forward = null, MovementButtons buttons = MovementButtons.None)
        {
            session.Sent.Clear();
            session.Input(frame, frame + ticks, position: spawn, inventory: inventory, forward: forward, buttons: buttons);
            frame += ticks;
            session.Service(at += 0.1);
            if (session.Sent.Any(bunch => bunch.Channel == 6 && (bunch.Payload[0] & 3) == 2))
            {
                seen = session.PawnFrame(seen);
            }
        }

        // Standing inputs until the character's next frame went out.
        void NextFrame()
        {
            int sent = session.Channels.BlackboardFrames;
            for (int step = 0; step < 10 && session.Channels.BlackboardFrames == sent; step++)
            {
                Step(3);
            }

            Assert.True(session.Channels.BlackboardFrames > sent);
        }
    }

    /// <summary>The client gets a list of its items' objects, which holds 128: what the raider no longer carries makes room in it.</summary>
    [Fact]
    public void Hundreds_of_items_carried_one_after_the_other_all_get_their_object()
    {
        const int Items = 300;
        ScriptedPlayer session = new(loadout: WithWeapons());
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        RaidInventory inventory = session.Member.Inventory;
        List<ulong> created = [];
        IReadOnlyList<object?> known = [];
        for (int count = 0; count < Items; count++)
        {
            ContainerItem hook = new(TestGameData.Items.SnapHookIndex, Guid.NewGuid(), 1, 1);
            Assert.Equal(1, inventory.PickUp(hook));
            session.Sent.Clear();
            for (int step = 0; step < 5; step++)
            {
                session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
                session.Service(at);
                (frame, at) = (frame + 3, at + 0.1);
            }

            created.Add(Assert.Single(session.ItemObjectBlocks()).Item.Guid);
            known = Known(Assert.Single(session.Sent, bunch => bunch.Channel == ChannelLayout.Pawn && (bunch.Payload[0] & 2) == 0
                && StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Guid == session.Player.Inventory));
            Assert.Contains(created[^1], known);
            Assert.All(session.Player.HeldItems.Values, item => Assert.Contains(item, known));
            (int container, int slot) = inventory.Carried.SelectMany(carried => carried.Items.Select((item, index) => (carried.Id, index, item)))
                .Where(entry => entry.item?.Id == hook.Id).Select(entry => (entry.Id, entry.index)).Single();
            Assert.True(inventory.Apply(InventoryTests.Drop(container, checked((ushort)slot))));
        }

        Assert.Equal(Items, created.Distinct().Count());
        Assert.InRange(known.Count, 1, PropertyCodec.MaxArrayElements);
        return;

        IReadOnlyList<object?> Known(ChannelBunch bunch)
        {
            Dictionary<string, object?> values = Codec().Decode(new PropertyLayout(GameReplication.Catalog, ClassPaths.InventoryComponent),
                StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Content);
            return Assert.IsType<IReadOnlyList<object?>>(values[PropertyNames.KnownReplicatedItems], exactMatch: false);
        }

        PropertyCodec Codec()
        {
            Dictionary<ulong, string> objects = session.Raid.State.Objects([]);
            foreach (ulong guid in session.Player.HeldItems.Values.Concat(created))
            {
                objects[guid] = ClassPaths.ItemBase;
            }

            return new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole], objects));
        }
    }

    [Fact]
    public void A_held_item_picked_up_in_the_raid_gets_its_object_after_the_frame_that_shows_it()
    {
        ScriptedPlayer session = new(loadout: WithWeapons());
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        ulong hookClass = session.Raid.Imports.Classes[TestGameData.Items.SnapHook.ItemClass];
        ContainerItem hook = new(TestGameData.Items.SnapHookIndex, Guid.NewGuid(), 1, 1);
        session.Sent.Clear();
        Assert.Equal(1, session.Member.Inventory.PickUp(hook));
        for (int step = 0; step < 5; step++)
        {
            session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
            session.Service(at);
            (frame, at) = (frame + 3, at + 0.1);
        }

        // The frame showing the hook, the export of its class, its object on the controller's channel owned by the character,
        // then the inventory's known items with it, in that order.
        ChannelBunch shown = session.Sent.First(bunch => bunch.Channel == 6 && (bunch.Payload[0] & 3) == 2);
        ChannelBunch exported = Assert.Single(session.Sent, bunch => bunch.PackageExports && ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits))
            .Exports.Records.Values.OfType<StaticObjectExport>().Any(record => record.Guid == hookClass));
        (ChannelBunch createdIn, DynamicSubobjectContent created) = Assert.Single(session.ItemObjectBlocks());
        Assert.Equal(hookClass, created.ClassGuid);
        Assert.DoesNotContain(created.Guid, session.Player.HeldItems.Values);
        Dictionary<ulong, string> objects = session.Raid.State.Objects([]);
        foreach (ulong guid in session.Player.HeldItems.Values.Append(created.Guid))
        {
            objects[guid] = ClassPaths.ItemBase;
        }

        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole], objects));
        ChannelBunch named = Assert.Single(session.Sent, bunch => bunch.Channel == 6 && (bunch.Payload[0] & 2) == 0
            && StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Guid == session.Player.Inventory);
        Assert.Equal(session.Player.HeldItems.Values.Append(created.Guid).Select(guid => (object?)guid), Assert.IsType<IReadOnlyList<object?>>(codec.Decode(
            new PropertyLayout(GameReplication.Catalog, ClassPaths.InventoryComponent), StableSubobjectContent.Read(new BitReader(named.Payload, named.PayloadBits)).Content)
            [PropertyNames.KnownReplicatedItems], exactMatch: false));
        Assert.True(session.Sent.IndexOf(shown) < session.Sent.IndexOf(exported));
        Assert.True(session.Sent.IndexOf(exported) < session.Sent.IndexOf(createdIn));
        Assert.True(session.Sent.IndexOf(createdIn) < session.Sent.IndexOf(named));
    }

    [Fact]
    public void Weapon_replication_uses_simulation_time_units_and_the_items_default_model()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        Empty(inventory);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        weapons.Apply(new WeaponInput(30, 0, 0, 0));
        Assert.Equal(780UL, Read(WeaponProtocol.WeaponEquipTimeField, 30));
        Assert.Equal(420UL, Read(WeaponProtocol.WeaponUnequipTimeField, 30));
        Assert.Equal(600UL, Read(WeaponProtocol.WeaponZoomTimeField, 30));
        Assert.Equal(0x7FFFFFFFUL, Read(WeaponProtocol.WeaponVisualIndexField, 30));
        Assert.Equal(42597UL, Read(WeaponProtocol.WeaponDurabilityField, 30));
        Assert.Equal((ulong)TestGameData.Items.FerroModSlotCount, Read(WeaponProtocol.WeaponModSlotCountField, 30));
        Assert.All(ModSlotStates(30), state => Assert.Equal(WeaponProtocol.EmptyModSlot, state));

        weapons.Apply(new WeaponInput(100, Reload, 0, 0));
        Assert.Equal(1725UL, Read(WeaponProtocol.WeaponReloadTimeField, 100));
        // Like the client, the press tick already counts down one tick of the 1725 units.
        Assert.Equal(0x80000000UL + 1705, Read(WeaponProtocol.WeaponReadyTimeField, 100));
        Assert.Equal(0x80000000UL + 1685, Read(WeaponProtocol.WeaponReadyTimeField, 101));
        Assert.Equal((ulong)WeaponProtocol.NoReloadStep, Read(WeaponProtocol.WeaponReloadStepField, 100));
        weapons.Apply(new WeaponInput(186, 0, 0, 0));
        Assert.Equal(0x80000000UL, Read(WeaponProtocol.WeaponReadyTimeField, 186));
        return;

        ulong Read(int field, uint frame)
        {
            PendulumVariable node = weapons.Variables(frame).Single(item => item.Slot == WeaponProtocol.FirstWeaponSlot);
            byte[] bytes = PendulumCodec.Default.Value(node.DescriptorId, node.Values);
            return PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[field], bytes);
        }

        byte[] ModSlotStates(uint frame)
        {
            PendulumVariable node = weapons.Variables(frame).Single(item => item.Slot == WeaponProtocol.FirstWeaponSlot);
            byte[] bytes = PendulumCodec.Default.Value(node.DescriptorId, node.Values);
            int offset = PendulumRegistry.Descriptors[node.DescriptorId].Fields[WeaponProtocol.WeaponModSlotStatesField].Offset;
            return bytes[offset..(offset + TestGameData.Items.FerroModSlotCount)];
        }
    }

    [Fact]
    public void Equip_requests_draw_the_named_ferro_keep_it_for_other_targets_and_report_the_handled_count()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        ContainerItem gun = inventory.Containers[inventory.Loadout].Items[0]!;
        Dictionary<Guid, ulong> objects = new() { [gun.Id] = 30 };
        weapons.Apply(new WeaponInput(30, 0, 0, 0), objects);
        Assert.Equal((ulong)WeaponProtocol.FirstWeaponSlot, Read(WeaponProtocol.InventoryCurrentField));
        Assert.Equal(0UL, Read(WeaponProtocol.InventoryEquipChangeField));

        // A target that is not a carried Ferro keeps the gun drawn but is still reported as handled.
        weapons.Apply(new WeaponInput(40, 0, 99, 1), objects);
        Assert.Equal((ulong)WeaponProtocol.FirstWeaponSlot, Read(WeaponProtocol.InventoryCurrentField));
        Assert.Equal(1UL, Read(WeaponProtocol.InventoryEquipChangeField));

        uint version = weapons.Version;
        weapons.Apply(new WeaponInput(40, 0, 30, 2), objects);
        Assert.Equal(version, weapons.Version);

        weapons.Apply(new WeaponInput(50, 0, 30, 2), objects);
        Assert.Equal((ulong)WeaponProtocol.FirstWeaponSlot, Read(WeaponProtocol.InventoryCurrentField));
        Assert.Equal(2UL, Read(WeaponProtocol.InventoryEquipChangeField));
        return;

        ulong Read(int field)
        {
            PendulumVariable node = weapons.Variables(50).Single(item => item.Slot == WeaponProtocol.InventorySlot);
            byte[] bytes = PendulumCodec.Default.Value(node.DescriptorId, node.Values);
            return PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[field], bytes);
        }
    }

    [Fact]
    public void Reload_transfers_one_round_once_and_firing_consumes_it_without_duplicating_replayed_inputs()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        Empty(inventory);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        weapons.Apply(new WeaponInput(30, 0, 0, 0));
        weapons.Apply(new WeaponInput(100, Reload, 0, 0));
        Assert.Equal(59, inventory.HeavyAmmo);
        weapons.Apply(new WeaponInput(185, 0, 0, 0));
        Assert.Equal(59, inventory.HeavyAmmo);
        weapons.Apply(new WeaponInput(186, 0, 0, 0));
        Assert.Equal(58, inventory.HeavyAmmo);
        Assert.Equal(1, inventory.Containers[inventory.Loadout].Items[0]!.AmmoInClip);
        Assert.Equal(12.15, inventory.Weight, precision: 6);
        weapons.Apply(new WeaponInput(188, Fire, 0, 0));
        weapons.Apply(new WeaponInput(188, Fire, 0, 0));
        Assert.Equal(1, weapons.ShotsFired);
        Assert.Equal(1, weapons.ReloadsCompleted);
        Assert.Equal(0, inventory.Containers[inventory.Loadout].Items[0]!.AmmoInClip);
        Assert.Equal(12.1, inventory.Weight, precision: 6);
        // A trigger pull on the empty gun dry fires; the reload starts the tick after and lasts the whole 87 ticks.
        weapons.Apply(new WeaponInput(189, 0, 0, 0));
        weapons.Apply(new WeaponInput(223, 0, 0, 0));
        weapons.Apply(new WeaponInput(224, Fire, 0, 0));
        weapons.Apply(new WeaponInput(225, 0, 0, 0));
        weapons.Apply(new WeaponInput(311, 0, 0, 0));
        Assert.Equal(1, weapons.ReloadsCompleted);
        weapons.Apply(new WeaponInput(312, 0, 0, 0));
        Assert.Equal(2, weapons.ReloadsCompleted);
        Assert.Equal(1, weapons.ShotsFired);
        weapons.Apply(new WeaponInput(312, 0, 0, 0));
        weapons.Apply(new WeaponInput(313, Fire, 0, 0));
        Assert.Equal(2, weapons.ShotsFired);
        Assert.Equal(57, inventory.HeavyAmmo);
    }

    [Fact]
    public void The_gun_in_hand_at_spawn_fires_at_once_but_blocked_fire_cannot_consume_a_chambered_round()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        Guid gun = inventory.Containers[inventory.Loadout].Items[0]!.Id;
        Assert.Equal(1, inventory.Containers[inventory.Loadout].Items[0]!.AmmoInClip);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        weapons.Apply(new WeaponInput(30, Fire | (1UL << WeaponProtocol.FireBlockedBit), 0, 0));
        Assert.True(weapons.Armed);
        Assert.Equal(0, weapons.ShotsFired);
        Assert.False(inventory.SetChamber(gun, 2));
        Assert.Equal(59, inventory.HeavyAmmo);
        weapons.Apply(new WeaponInput(31, 0, 0, 0));
        weapons.Apply(new WeaponInput(32, Fire, 0, 0));
        Assert.Equal(1, weapons.ShotsFired);
    }

    [Fact]
    public void A_broken_ferro_cannot_fire_and_empty_reserves_cannot_complete_a_reload()
    {
        PlayerLoadout loadout = WithWeapons();
        loadout = loadout with { Items = [.. loadout.Items.Select(item => item.GameAssetId == TestGameData.Items.FerroI.AssetId ? item with { Durability = 0 } : item)] };
        RaidInventory inventory = new(TestGameData.Items, loadout);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        weapons.Apply(new WeaponInput(30, 0, 0, 0));
        weapons.Apply(new WeaponInput(100, Fire, 0, 0));
        Assert.Equal(0, weapons.ShotsFired);
        Assert.Equal(1, inventory.Containers[inventory.Loadout].Items[0]!.AmmoInClip);

        string ammo = loadout.Items.Single(item => item.GameAssetId == TestGameData.Items.HeavyAmmo.AssetId).InstanceId;
        loadout = loadout with { Items = [.. loadout.Items.Where(item => item.InstanceId != ammo).Select(item => item.Slots.Contains(ammo) ? item with { Slots = [] } : item)] };
        inventory = new RaidInventory(TestGameData.Items, loadout);
        weapons = new RaidWeapons(inventory, TestGameData.Data);
        weapons.Apply(new WeaponInput(30, 0, 0, 0));
        weapons.Apply(new WeaponInput(100, Reload, 0, 0));
        weapons.Apply(new WeaponInput(400, 0, 0, 0));
        Assert.Equal(0, inventory.HeavyAmmo);
        Assert.Equal(0, weapons.ReloadsCompleted);
        Assert.Equal(0, inventory.Containers[inventory.Loadout].Items[0]!.AmmoInClip);
    }

    [Fact]
    public void A_raid_loads_any_loadout_gun_with_its_own_ammunition_up_to_its_own_magazine()
    {
        ItemDefinition medium = TestGameData.Data.Items.ByTechnicalName["DA_Item_MediumAmmo"];
        ItemDefinition rifle = TestGameData.Items.Definitions.CarriedItems.First(item =>
            TestGameData.Data.Items.FirearmsByClass.GetValueOrDefault(item.ItemClass) is { AmmoType: "DA_Item_MediumAmmo", ClipSize: > 1 });
        int clip = checked((int)TestGameData.Data.Items.FirearmsByClass[rifle.ItemClass].ClipSize);
        int stack = TestGameData.Items.MaxAmount(checked((ushort)medium.UsableIndex));
        PlayerLoadout loadout = WithWeapons(weapon: rifle.AssetId);
        loadout = loadout with { Items = [.. loadout.Items.Select(item => item.GameAssetId == TestGameData.Items.HeavyAmmo.AssetId ? item with { GameAssetId = medium.AssetId, Amount = stack } : item)] };
        RaidInventory inventory = new(TestGameData.Items, loadout);
        ContainerItem gun = inventory.Containers[inventory.Loadout].Items[0]!;
        Assert.Equal((clip, clip, stack - clip), (inventory.Firearm(gun)!.ClipSize, gun.AmmoInClip, inventory.Reserve(gun)));
        Assert.False(inventory.SetChamber(gun.Id, clip + 1));
        // A chambered round weighs as much as one of its ammunition stack.
        double loaded = inventory.Weight;
        Assert.True(inventory.SetChamber(gun.Id, clip - 1));
        Assert.Equal(loaded - medium.Weight, inventory.Weight, precision: 9);
        Assert.Null(inventory.Firearm(inventory.Containers[inventory.Backpack].Items[5]!));
    }

    [Fact]
    public void A_raid_starts_with_the_gun_loaded_from_carried_ammo_and_an_emptied_stack_leaves_its_slot()
    {
        PlayerLoadout loadout = WithWeapons();
        loadout = loadout with { Items = [.. loadout.Items.Select(item => item.GameAssetId == TestGameData.Items.HeavyAmmo.AssetId ? item with { Amount = TestGameData.Items.FerroClipSize } : item)] };
        RaidInventory inventory = new(TestGameData.Items, loadout);
        Assert.Equal(TestGameData.Items.FerroClipSize, inventory.Containers[inventory.Loadout].Items[0]!.AmmoInClip);
        Assert.Equal(0, inventory.HeavyAmmo);
        Assert.Null(inventory.Containers[inventory.Backpack].Items[5]);
    }

    [Fact]
    public void Removing_a_gun_during_reload_cancels_the_transfer_and_keeps_its_reserve()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        Empty(inventory);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        weapons.Apply(new WeaponInput(30, 0, 0, 0));
        weapons.Apply(new WeaponInput(100, Reload, 0, 0));
        Assert.True(inventory.Apply(Swap(inventory.Loadout, 0, inventory.Backpack, 4)));
        weapons.Apply(new WeaponInput(101, 0, 0, 0));
        weapons.Apply(new WeaponInput(400, 0, 0, 0));
        Assert.Equal(0, weapons.ReloadsCompleted);
        Assert.Equal(59, inventory.HeavyAmmo);
        Assert.Equal(0, inventory.Containers[inventory.Backpack].Items[4]!.AmmoInClip);
    }

    [Fact]
    public void Native_input_packets_drive_reload_and_shot_counters_after_the_initial_container_frames()
    {
        ScriptedPlayer session = new(loadout: WithWeapons());
        session.Possess();
        Empty(session.Member.Inventory);
        session.Input(30, 33, position: session.Member.Spawn.Location);
        session.Service(100);
        session.Input(33, 36, position: session.Member.Spawn.Location);
        session.Service(100.1);
        session.Input(36, 100, position: session.Member.Spawn.Location, weaponFlags: Reload);
        session.Input(100, 103, position: session.Member.Spawn.Location);
        session.Input(103, 245, position: session.Member.Spawn.Location);
        Assert.Equal(1, session.Channels.ReloadsCompleted);
        session.Input(245, 246, position: session.Member.Spawn.Location, weaponFlags: Fire);
        session.Input(246, 249, position: session.Member.Spawn.Location);
        Assert.Equal(1, session.Channels.ShotsFired);
        Assert.Equal(0, session.Channels.InputDecodeFailures);
        Assert.Equal(58, session.Member.Inventory.HeavyAmmo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(GameNames.Items.CombatMk1)]
    [InlineData(GameNames.Items.LootingMk1)]
    [InlineData(GameNames.Items.TacticalMk1)]
    public void Ferro_and_heavy_ammo_prepare_and_join_with_their_identity_condition_amount_and_weight(string? augmentName)
    {
        long? augment = TestGameData.AssetId(augmentName);
        PlayerLoadout loadout = WithWeapons(augment);
        ScriptedPlayer session = new(loadout: loadout);
        session.Possess();
        RaidInventory inventory = session.Member.Inventory;
        InventoryItem gun = loadout.Items.Single(item => item.GameAssetId == TestGameData.Items.FerroI.AssetId);
        InventoryItem ammo = loadout.Items.Single(item => item.GameAssetId == TestGameData.Items.HeavyAmmo.AssetId);
        Assert.Equal(new ContainerItem(TestGameData.Items.FerroIIndex, Guid.Parse(gun.InstanceId), 1, .65) { AmmoInClip = 1, ModContainerId = 5 }, inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]);
        Assert.Equal(new ContainerItem(TestGameData.Items.HeavyAmmoIndex, Guid.Parse(ammo.InstanceId), 59, 1), inventory.Containers[inventory.Backpack].Items[5]);
        Assert.Equal(12.2, inventory.Weight, precision: 6);

        session.Sent.Clear();
        session.Input(30, 33, position: session.Member.Spawn.Location);
        session.Service(100);
        Dictionary<int, PendulumSlot> first = session.PawnFrame(session.SpawnState);
        Assert.Equal(ushort.MaxValue, AssetIndex(first, InventoryBlackboard.Firearm1Slot));
        session.Input(33, 36, position: session.Member.Spawn.Location);
        session.Sent.Clear();
        session.Service(100.1);
        Dictionary<int, PendulumSlot> second = session.PawnFrame(first);
        Assert.Equal(TestGameData.Items.FerroIIndex, AssetIndex(second, InventoryBlackboard.Firearm1Slot));
        Assert.Equal(TestGameData.Items.HeavyAmmoIndex, AssetIndex(second, InventoryBlackboard.LoadoutSlotCount + 5));
        IReadOnlyList<PendulumField> weaponFields = PendulumRegistry.Descriptors[WeaponProtocol.WeaponDescriptor].Fields;
        Assert.Equal(TestGameData.Items.FerroIIndex, PendulumCodec.Integer(weaponFields[WeaponProtocol.WeaponAssetField], second[WeaponProtocol.FirstWeaponSlot].Value));
    }

    [Fact]
    public void A_ferro_has_its_own_empty_mod_container_which_follows_it_and_takes_no_other_items()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        ContainerItem gun = inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        ItemContainerState mods = inventory.Containers[Assert.IsType<int>(gun.ModContainerId)];
        Assert.Equal(TestGameData.Items.FerroModSlotCount, mods.Items.Count);
        Assert.All(mods.Items, Assert.Null);
        Assert.All(inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>()
            .Where(item => item.AssetIndex != TestGameData.Items.FerroIIndex), item => Assert.Null(item.ModContainerId));
        Assert.True(inventory.Apply(Swap(inventory.Loadout, InventoryBlackboard.Firearm1Slot, inventory.Loadout, InventoryBlackboard.Firearm2Slot)));
        Assert.Equal(mods.Id, inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm2Slot]!.ModContainerId);
        Assert.False(inventory.Apply(Swap(inventory.Loadout, InventoryBlackboard.Firearm2Slot, mods.Id, 0)));
        Assert.False(inventory.Apply(Swap(inventory.Backpack, 5, mods.Id, 0)));
    }

    [Fact]
    public void Carried_weapons_can_move_between_backpack_and_both_weapon_slots_and_ammo_stays_in_compatible_slots()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        ContainerItem gun = inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        ContainerItem ammo = inventory.Containers[inventory.Backpack].Items[5]!;
        Assert.True(inventory.Apply(Swap(inventory.Loadout, InventoryBlackboard.Firearm1Slot, inventory.Loadout, InventoryBlackboard.Firearm2Slot)));
        Assert.True(inventory.Apply(Swap(inventory.Loadout, InventoryBlackboard.Firearm2Slot, inventory.Backpack, 4)));
        Assert.Equal(gun, inventory.Containers[inventory.Backpack].Items[4]);
        Assert.False(inventory.Apply(Swap(inventory.Backpack, 4, inventory.Belt, 0)));
        Assert.False(inventory.Apply(Swap(inventory.Backpack, 4, inventory.Loadout, InventoryBlackboard.ArmorSlot)));
        Assert.False(inventory.Apply(Swap(inventory.Backpack, 5, inventory.Loadout, InventoryBlackboard.Firearm1Slot)));
        Assert.False(inventory.Apply(Swap(inventory.Backpack, 5, inventory.Belt, 0)));
        Assert.True(inventory.Apply(Swap(inventory.Backpack, 5, inventory.SafePouch, 0)));
        Assert.Equal(ammo, inventory.Containers[inventory.SafePouch].Items[0]);
        Assert.True(inventory.Apply(Swap(inventory.Backpack, 4, inventory.Loadout, InventoryBlackboard.Firearm1Slot)));
        Assert.Equal(gun, inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]);
        Assert.Equal(12.2, inventory.Weight, precision: 6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public void Invalid_ammunition_stacks_are_rejected_before_world_preparation(long amount)
    {
        PlayerLoadout loadout = WithWeapons();
        loadout = loadout with { Items = [.. loadout.Items.Select(item => item.GameAssetId == TestGameData.Items.HeavyAmmo.AssetId ? item with { Amount = amount } : item)] };
        Assert.Throws<WorldPreparationException>(() => new RaidInventory(TestGameData.Items, loadout));
    }

    [Fact]
    public void Ferro_mod_slots_must_be_present_in_order_and_carry_their_installed_mod()
    {
        PlayerLoadout loadout = WithWeapons();
        InventoryItem gun = loadout.Items.Single(item => item.GameAssetId == TestGameData.Items.FerroI.AssetId);
        Assert.Equal(StructuralSlots(TestGameData.Items.FerroI.AssetId), [.. gun.Slots.Select(id => loadout.Items.Single(item => item.InstanceId == id).GameAssetId)]);
        RaidInventory inventory = new(TestGameData.Items, loadout);
        Assert.NotNull(inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]);

        PlayerLoadout missing = loadout with { Items = [.. loadout.Items.Where(item => !gun.Slots.Contains(item.InstanceId)).Select(item => item == gun ? item with { Slots = [] } : item)] };
        Assert.Throws<WorldPreparationException>(() => new RaidInventory(TestGameData.Items, missing));
        PlayerLoadout reordered = loadout with { Items = [.. loadout.Items.Select(item => item == gun ? item with { Slots = [.. gun.Slots.Reverse()] } : item)] };
        Assert.Throws<WorldPreparationException>(() => new RaidInventory(TestGameData.Items, reordered));
        InventoryItem mod = new(Guid.NewGuid().ToString("D"), ((SingleItemSlot)TestGameData.Items.Definitions.ByAsset[TestGameData.Data.Names.MuzzleModSlotAssetId].SlotConfig!).AllowedSlotAssetIds[0],
            1, [], 1, 1, "", "weapon-test", 0);
        PlayerLoadout filled = loadout with { Items = [.. loadout.Items.Select(item => item.InstanceId == gun.Slots[0] ? item with { Slots = [mod.InstanceId] } : item), mod] };
        // An installed mod is carried into the raid in its weapon's mod container, in the slot it was installed in.
        RaidInventory modded = new(TestGameData.Items, filled);
        ContainerItem carried = modded.Containers[modded.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        ContainerItem installed = Assert.IsType<ContainerItem>(modded.Containers[carried.ModContainerId!.Value].Items[0]);
        Assert.Equal(Guid.Parse(mod.InstanceId), installed.Id);
        return;

        static IReadOnlyList<long> StructuralSlots(long asset) => ((StructuralItemSlots)TestGameData.Items.Definitions.ByAsset[asset].SlotConfig!).SlotAssetIds;
    }

    [Fact]
    public void Without_a_firearm_ammo_still_stages_and_what_can_be_held_is_registered()
    {
        PlayerLoadout loadout = WithWeapons();
        InventoryItem gun = loadout.Items.Single(item => item.GameAssetId == TestGameData.Items.FerroI.AssetId);
        loadout = loadout with
        {
            Items = [.. loadout.Items.Where(item => item != gun && !gun.Slots.Contains(item.InstanceId))
                .Select(item => item.Slots.Contains(gun.InstanceId) ? item with { Slots = [] } : item)],
        };
        ScriptedPlayer session = new(loadout: loadout);
        RaidInventory inventory = session.Member.Inventory;
        Assert.NotNull(inventory.InitialBlackboard);
        Assert.Equal(4.2, inventory.Weight, precision: 6);
        // The Raider Tool, empty hands and the rubber duck, which can be thrown.
        Assert.Equal([TestGameData.Items.RaiderToolIndex, TestGameData.Items.UnarmedIndex, TestGameData.RubberDuck.UsableIndex],
            inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>().Where(item => session.Player.HeldItems.ContainsKey(item.Id)).Select(item => (int)item.AssetIndex));
        session.Possess();
        session.Settle(30, 100);
        Assert.Equal(0, session.Channels.InputDecodeFailures);
    }

    [Fact]
    public void The_raider_tool_and_empty_hands_can_be_equipped_and_cannot_be_moved_out_of_the_loadout()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        Dictionary<Guid, ulong> objects = new()
        {
            [slots[InventoryBlackboard.Firearm1Slot]!.Id] = 30,
            [slots[InventoryBlackboard.MeleeSlot]!.Id] = 32,
            [slots[InventoryBlackboard.UnarmedSlot]!.Id] = 34,
        };
        // A raid starts with the equipped weapon drawn, before any weapon input arrives.
        Assert.True(weapons.Armed);
        weapons.Apply(new WeaponInput(30, 0, 0, 0), objects);
        Assert.True(weapons.Armed);
        Equip(40, 32, 1, HandItemFields.RaiderToolHandle);
        Equip(200, 34, 2, WeaponProtocol.UnarmedHandle);
        Equip(400, 30, 3, WeaponProtocol.FirstWeaponSlot);
        Assert.True(weapons.Armed);
        Assert.False(inventory.Apply(Swap(inventory.Loadout, InventoryBlackboard.MeleeSlot, inventory.Backpack, 4)));
        Assert.False(inventory.Apply(Swap(inventory.Loadout, InventoryBlackboard.UnarmedSlot, inventory.Backpack, 4)));
        Assert.Equal(slots, inventory.Containers[inventory.Loadout].Items);
        Assert.Equal(12.2, inventory.Weight, precision: 6);
        return;

        void Equip(uint frame, ulong target, byte change, int handle)
        {
            weapons.Apply(new WeaponInput(frame, 0, target, change), objects);
            frame += 100;
            weapons.Apply(new WeaponInput(frame, 0, target, change), objects);
            PendulumVariable node = weapons.Variables(frame, objects).Single(item => item.Slot == WeaponProtocol.InventorySlot);
            byte[] value = PendulumCodec.Default.Value(node.DescriptorId, node.Values);
            IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[node.DescriptorId].Fields;
            Assert.Equal((ulong)handle, PendulumCodec.Integer(fields[WeaponProtocol.InventoryCurrentField], value));
            Assert.Equal((ulong)WeaponProtocol.NoItemHandle, PendulumCodec.Integer(fields[WeaponProtocol.InventoryTargetField], value));
            Assert.Equal(change, PendulumCodec.Integer(fields[WeaponProtocol.InventoryEquipChangeField], value));
            // Only empty hands move at unarmed speeds; the Raider Tool moves like a weapon.
            Assert.Equal(handle != WeaponProtocol.UnarmedHandle, weapons.Armed);
        }
    }

    [Fact]
    public void An_equip_request_waits_while_movement_blocks_equipping_then_goes_through()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        Dictionary<Guid, ulong> objects = new()
        {
            [slots[InventoryBlackboard.Firearm1Slot]!.Id] = 30,
            [slots[InventoryBlackboard.UnarmedSlot]!.Id] = 34,
        };
        weapons.Apply(new WeaponInput(30, 0, 0, 0), objects);
        uint version = weapons.Version;

        // On a ladder the request is neither handled nor reported as handled: the Ferro stays in hand.
        weapons.Apply(new WeaponInput(40, 0, 34, 1), objects, equipBlocked: true);
        weapons.Apply(new WeaponInput(50, 0, 34, 1), objects, equipBlocked: true);
        Expect(50, WeaponProtocol.EquipPhaseIdle, WeaponProtocol.FirstWeaponSlot, WeaponProtocol.NoItemHandle, 0);
        Assert.Equal(version, weapons.Version);
        Assert.True(weapons.Armed);

        // The first frame without the block handles the still-pending request.
        weapons.Apply(new WeaponInput(51, 0, 34, 1), objects);
        Expect(51, WeaponProtocol.EquipPhaseUnequipping, WeaponProtocol.FirstWeaponSlot, WeaponProtocol.UnarmedHandle, 1);
        Assert.NotEqual(version, weapons.Version);
        return;

        void Expect(uint frame, int phase, int current, int target, ulong change)
        {
            PendulumVariable node = weapons.Variables(frame, objects).Single(item => item.Slot == WeaponProtocol.InventorySlot);
            byte[] value = PendulumCodec.Default.Value(node.DescriptorId, node.Values);
            IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[node.DescriptorId].Fields;
            Assert.Equal((ulong)phase, PendulumCodec.Integer(fields[WeaponProtocol.InventoryEquipPhaseField], value));
            Assert.Equal((ulong)current, PendulumCodec.Integer(fields[WeaponProtocol.InventoryCurrentField], value));
            Assert.Equal((ulong)target, PendulumCodec.Integer(fields[WeaponProtocol.InventoryTargetField], value));
            Assert.Equal(change, PendulumCodec.Integer(fields[WeaponProtocol.InventoryEquipChangeField], value));
        }
    }

    [Fact]
    public void Switching_puts_the_held_item_away_then_draws_the_next()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        Dictionary<Guid, ulong> objects = new()
        {
            [slots[InventoryBlackboard.Firearm1Slot]!.Id] = 30,
            [slots[InventoryBlackboard.UnarmedSlot]!.Id] = 34,
        };
        const int Ferro = WeaponProtocol.FirstWeaponSlot;
        const int Hands = WeaponProtocol.UnarmedHandle;
        weapons.Apply(new WeaponInput(30, 0, 0, 0), objects);
        Expect(30, WeaponProtocol.EquipPhaseIdle, Ferro, WeaponProtocol.NoItemHandle, 0);

        // The Ferro counts down 420 units (0.7 s at 600 units a second).
        weapons.Apply(new WeaponInput(40, 0, 34, 1), objects);
        Expect(40, WeaponProtocol.EquipPhaseUnequipping, Ferro, Hands, 420);
        Assert.True(weapons.Armed);
        Expect(60, WeaponProtocol.EquipPhaseUnequipping, Ferro, Hands, 20);

        // Empty hands are drawn at once over 120 units; the Ferro stays as the item put away.
        Expect(61, WeaponProtocol.EquipPhaseEquipping, Hands, WeaponProtocol.NoItemHandle, 120);
        Assert.False(weapons.Armed);
        Expect(66, WeaponProtocol.EquipPhaseEquipping, Hands, WeaponProtocol.NoItemHandle, 20);
        Expect(67, WeaponProtocol.EquipPhaseIdle, Hands, WeaponProtocol.NoItemHandle, 0);

        // The target stays set from the request to the last put-away frame: the frames after it carry the action
        // state's equip-pending flag.
        Assert.False(weapons.EquipTargetSet(39));
        Assert.All(Enumerable.Range(40, 21), frame => Assert.True(weapons.EquipTargetSet((uint)frame)));
        Assert.False(weapons.EquipTargetSet(61));
        return;

        void Expect(uint frame, int phase, int current, int target, int units)
        {
            weapons.Apply(new WeaponInput(frame, 0, 34, 1), objects);
            PendulumVariable node = weapons.Variables(frame, objects).Single(item => item.Slot == WeaponProtocol.InventorySlot);
            byte[] value = PendulumCodec.Default.Value(node.DescriptorId, node.Values);
            IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[node.DescriptorId].Fields;
            Assert.Equal((ulong)phase, PendulumCodec.Integer(fields[WeaponProtocol.InventoryEquipPhaseField], value));
            Assert.Equal((ulong)current, PendulumCodec.Integer(fields[WeaponProtocol.InventoryCurrentField], value));
            Assert.Equal((ulong)target, PendulumCodec.Integer(fields[WeaponProtocol.InventoryTargetField], value));
            Assert.Equal((ulong)Ferro, PendulumCodec.Integer(fields[WeaponProtocol.InventoryUnequipFromField], value));
            Assert.Equal((ulong)Ferro, PendulumCodec.Integer(fields[WeaponProtocol.InventoryLastWantedField], value));
            Assert.Equal((ulong)WeaponProtocol.NoItemHandle, PendulumCodec.Integer(fields[WeaponProtocol.InventoryOffhandField], value));
            Assert.Equal((uint)units ^ 0x80000000U, PendulumCodec.Integer(fields[WeaponProtocol.InventoryEquipTimerField], value));
        }
    }

    [Fact]
    public void A_gun_cannot_fire_while_it_is_being_put_away()
    {
        RaidInventory inventory = new(TestGameData.Items, WithWeapons());
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        Dictionary<Guid, ulong> objects = new() { [slots[InventoryBlackboard.Firearm1Slot]!.Id] = 30, [slots[InventoryBlackboard.UnarmedSlot]!.Id] = 34 };
        weapons.Apply(new WeaponInput(30, 0, 0, 0), objects);
        weapons.Apply(new WeaponInput(40, 0, 34, 1), objects);
        weapons.Apply(new WeaponInput(41, Fire, 34, 1), objects);
        Assert.Equal(0, weapons.ShotsFired);
    }

    internal static PlayerLoadout WithWeapons(long? augment = null, long? weapon = null, long? secondary = null)
    {
        PlayerLoadout loadout = InventoryTests.StandardLoadout(augment);
        loadout = Add(loadout, TestGameData.Loadout.Branches.MainWeapon, 0, weapon ?? TestGameData.Items.FerroI.AssetId, 1, .65);
        loadout = secondary is { } second ? Add(loadout, TestGameData.Loadout.Branches.SecondaryWeapon, 0, second, 1, .65) : loadout;
        return Add(loadout, TestGameData.Loadout.Branches.Backpack, 5, TestGameData.Items.HeavyAmmo.AssetId, 60, 1);

        static PlayerLoadout Add(PlayerLoadout source, long branchAsset, int index, long asset, long amount, double condition)
        {
            InventoryItem branch = source.Items.Single(item => TestGameData.Items.Definitions.StandardBranch(item.GameAssetId) == branchAsset);
            InventoryItem container = source.Items.Single(item => item.InstanceId == branch.Slots[0]);
            string slot = container.Slots[index];
            // Like the menu inventory, a weapon carries one empty node per mod slot.
            InventoryItem[] modSlots = TestGameData.Items.Definitions.ByAsset[asset].SlotConfig is StructuralItemSlots slots
                ? [.. slots.SlotAssetIds.Select(slotAsset => new InventoryItem(Guid.NewGuid().ToString("D"), slotAsset, 1, [], 1, 1, "", "weapon-test", 0))]
                : [];
            InventoryItem owned = new(Guid.NewGuid().ToString("D"), asset, amount, [.. modSlots.Select(modSlot => modSlot.InstanceId)], condition, 1, "", "weapon-test", 0);
            return source with { Items = [.. source.Items.Select(item => item.InstanceId == slot ? item with { Slots = [owned.InstanceId] } : item), owned, .. modSlots] };
        }
    }

    /// <summary>Spends the round a raid starts with, so a test can reload from an empty gun.</summary>
    internal static void Empty(RaidInventory inventory) =>
        Assert.True(inventory.SetChamber(inventory.Containers[inventory.Loadout].Items[0]!.Id, 0));

    private static InventoryCommand Swap(int from, int fromSlot, int to, int toSlot) => new(InventoryCommandType.SwapItems,
        new ItemContainerSlot(new ItemContainerHandle(from, 0), checked((ushort)fromSlot)),
        new ItemContainerSlot(new ItemContainerHandle(to, 0), checked((ushort)toSlot)), 0, new ItemContainerHandle(-1, ushort.MaxValue));

    private static int AssetIndex(Dictionary<int, PendulumSlot> frame, int slot)
    {
        PendulumArrayField items = (PendulumArrayField)PendulumRegistry.Descriptors[InventoryBlackboard.Descriptor].Fields[InventoryBlackboard.SlotsField];
        byte[] item = [.. frame[InventoryBlackboard.Slot].Value.AsSpan(items.Offset + (slot * items.Stride), items.Stride)];
        return checked((int)PendulumCodec.Integer(items.ElementFields[InventoryBlackboard.AssetIndexField], item));
    }
}
