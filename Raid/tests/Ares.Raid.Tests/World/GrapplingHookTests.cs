using Ares.Common.Game.Inventory;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The Grappling Hook as an item: drawing it, starting its use, its wear and what other players get of it.</summary>
public sealed class GrapplingHookTests
{
    private const ulong Hook = 36;
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong AllowedSecondary = 1UL << FirearmProtocol.AllowSecondaryBit;
    private const ulong Fire = 1UL << WeaponProtocol.FireDownBit;
    private const ulong Pressed = Fire | (1UL << WeaponProtocol.FirePressedBit);

    [Fact]
    public void The_grappling_hook_is_drawn_with_its_own_item_node_and_starts_a_use_with_a_press()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Apply(weapons, objects, 30, 39, Allowed, 0);
        Apply(weapons, objects, 40, 70, Allowed, 1);
        Assert.Equal(1, weapons.QuickItemRequests);
        PendulumVariable node = weapons.Variables(70, objects).Single(variable => variable.DescriptorId == GrapplingHookNodeFields.Descriptor);
        Assert.InRange(PendulumRegistry.Descriptors[node.DescriptorId].Size, 1, GrapplingHookNodeFields.Pages * 256);
        Assert.Equal(TestGameData.Items.GrapplingHookIndex, node.Values.OfType<PendulumIntegerValue>().Single(value => value.Field == GrapplingHookNodeFields.AssetField).Value);
        Assert.Equal(Hook, node.Values.OfType<PendulumIntegerValue>().Single(value => value.Field == GrapplingHookNodeFields.ItemInstanceField).Value);
        Assert.Equal(new GrapplingHookInHand(true, false), weapons.TakeHeldItem().GrapplingHook);

        // One press starts one use, and only on its own tick.
        Apply(weapons, objects, 71, 71, Allowed | Pressed, 1);
        Assert.Equal(new GrapplingHookInHand(true, true), weapons.TakeHeldItem().GrapplingHook);
        Assert.Equal(new GrapplingHookInHand(true, false), weapons.TakeHeldItem().GrapplingHook);
        Apply(weapons, objects, 72, 80, Allowed | AllowedSecondary | Fire, 1);
        Assert.Equal(new GrapplingHookInHand(true, false), weapons.TakeHeldItem().GrapplingHook);
        // It has nothing of the Snap Hook's power.
        Assert.Equal((0, SnapHookParameters.PowerMaximum), (weapons.HookThrows, weapons.GadgetPower));
        Assert.False(weapons.HeldItem.SnapHookReady);
    }

    [Fact]
    public void A_worn_grappling_hook_keeps_its_wear_and_stops_working_at_none()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        // Nothing was in hand yet.
        weapons.WearGrapplingHook(0.1);
        Assert.Equal(0.5, Durability());
        Apply(weapons, objects, 30, 39, Allowed, 0);
        Apply(weapons, objects, 40, 70, Allowed, 1);
        (uint shown, uint version) = (weapons.Version, inventory.Version);
        weapons.WearGrapplingHook(0.1);
        Assert.Equal(0.4, Durability(), precision: 6);
        Assert.NotEqual((shown, version), (weapons.Version, inventory.Version));
        weapons.WearGrapplingHook(0);
        Assert.Equal(0.4, Durability(), precision: 6);

        weapons.WearGrapplingHook(1);
        Assert.Equal(0, Durability());
        Assert.Equal(new GrapplingHookInHand(false, false), weapons.TakeHeldItem().GrapplingHook);
        CarriedItem home = Assert.Single(inventory.CarriedHome(RaidOutcomes.Extracted, out _), item => item.Item.GameAssetId == Asset);
        Assert.Equal(0, home.Item.Durability);
        return;

        double Durability() => inventory.Containers[inventory.Belt].Items[0]!.Durability;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Other_players_see_the_hook_fly_and_hold_on_while_the_throwers_own_frames_are_held(bool opensBackpack)
    {
        // A floor just under each player's start and a wall ahead of the second.
        PlayerLoadout hooked = GadgetTests.AddGadget(WeaponTests.WithWeapons() with { UserId = 43 }, Asset, 0);
        ScriptedPlayer probe = new();
        Vector3D own = probe.Member.Spawn.Location;
        Vector3D start = new ScriptedPlayer(probe, 43, hooked).Member.Spawn.Location;
        ScriptedPlayer first = new(collision: ScriptedClient.Map(
            (own with { Z = own.Z - 11 }, new System.Numerics.Vector3(3000, 3000, 10)),
            (start with { Z = start.Z - 11 }, new System.Numerics.Vector3(3000, 3000, 10)),
            (start with { X = start.X + 600 }, new System.Numerics.Vector3(50, 2000, 2000))));
        ScriptedPlayer second = new(first, 43, hooked);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101, first.Member.Spawn.Location);
        (uint frame, at) = second.Settle(30, at, start);
        at += 20;
        for (int step = 0; step < 5; step++)
        {
            second.Input(frame, ++frame, position: start);
            first.Service(at += 0.1);
        }

        for (int step = 0; step < 1000 && (first.Channels.LootWaiting > 0 || first.Channels.LootChannelsInUse > 0); step++)
        {
            first.Service(at += 0.1);
        }

        ChannelBunch pawn = Assert.Single(first.Sent, bunch => MultiplayerTests.OpenedActor(bunch) == second.Player.Pawn);
        first.Sent.Clear();
        second.Input(frame, ++frame, position: start);
        first.Service(at += 0.1);
        PlayerMotion opened = second.Member.Motion!;
        Dictionary<int, PendulumSlot> seen = new(PawnBlackboardFrames.State(TestGameData.Data, opened.Tick, opened.Motion, 0, weapons: opened.Weapons, timeOffset: opened.TimeOffset));
        seen = first.PawnFrame(seen, pawn.Channel, PendulumCodec.Others);

        RaidInventory inventory = second.Member.Inventory;
        second.Equip(frame + 1, second.Player.HeldItems[inventory.Containers[inventory.Belt].Items[0]!.Id], 1);
        uint press = frame + 60;
        uint release = press + 6;
        const int Holding = 30;
        uint? attached = null;
        uint? stowed = null;
        int framesBefore = 0;
        List<(uint Tick, Dictionary<int, PendulumSlot> State, GrapplingHookUse Use)> shown = [];
        for (int step = 0; step < 200 && (stowed is null || frame < stowed + 12); step++)
        {
            GrapplingHookUse use = second.Member.Motion?.Motion.Character?.GrapplingHook ?? GrapplingHookUse.None;
            attached ??= use.Hook.Attached ? frame : null;
            stowed ??= attached is not null && !use.Hook.Thrown ? frame : null;
            uint next = frame + 1;
            // The secondary use calls the hook back.
            bool called = attached is not null && next >= attached + Holding;
            // With the hook back, the thrower sees what changes in the backpack, also while it is open and keeps the item from use.
            bool menuOpen = opensBackpack && next < stowed + 8;
            if (next == stowed + 1)
            {
                Assert.Equal(1, inventory.PickUp(new ContainerItem(InventoryBlackboard.RubberDuckIndex, Guid.NewGuid(), 1, 1)));
            }
            else if (next == stowed + 6)
            {
                Assert.True(second.Channels.BlackboardFrames > framesBefore);
            }

            ulong flags = menuOpen ? 0
                : next < press || stowed is not null ? Allowed
                : next == press ? Allowed | Pressed
                : next < release ? Allowed | AllowedSecondary | Fire
                : next == release ? Allowed | AllowedSecondary
                : attached is null ? AllowedSecondary
                : !called ? Allowed | AllowedSecondary
                : next == attached + Holding ? Allowed | AllowedSecondary | (1UL << WeaponProtocol.SecondaryDownBit)
                : 0;
            framesBefore = next == press + 3 ? second.Channels.BlackboardFrames : framesBefore;
            if (next > press + 3 && stowed is null)
            {
                Assert.Equal(framesBefore, second.Channels.BlackboardFrames);
            }

            second.Input(frame, next, position: start, weaponFlags: flags);
            frame = next;
            second.Service(at += 0.06);
            first.Sent.Clear();
            first.Service(at);
            if (!first.Sent.Any(bunch => bunch.Channel == pawn.Channel && (bunch.Payload[0] & 3) == 2))
            {
                continue;
            }

            seen = first.PawnFrame(seen, pawn.Channel, PendulumCodec.Others);
            shown.Add((first.LastFrameNumbers.Latest, seen, second.Member.Motion!.Motion.Character!.Value.GrapplingHook));
        }

        Assert.NotNull(stowed);
        // The watching client got a frame for every tick, with the hook's state in its node.
        Assert.All(shown.Zip(shown.Skip(1)), pair => Assert.Equal(pair.First.Tick + 1, pair.Second.Tick));
        IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[GrapplingHookNodeFields.Descriptor].Fields;
        foreach ((_, Dictionary<int, PendulumSlot> state, GrapplingHookUse use) in shown)
        {
            PendulumSlot? node = state.Values.SingleOrDefault(slot => slot.DescriptorId == GrapplingHookNodeFields.Descriptor);
            ulong bits = node is null ? 0 : Field(node, GrapplingHookNodeFields.BitsField);
            Assert.Equal((use.Used, use.Hook.Thrown, use.Hook.Attached),
                ((bits & (1UL << GrapplingHookNodeFields.ItemBeingUsedBit)) != 0, (bits & (1UL << GrapplingHookNodeFields.HookThrownBit)) != 0,
                    (bits & (1UL << GrapplingHookNodeFields.HookAttachedBit)) != 0));
            if (use.Hook.Thrown)
            {
                Assert.Equal(GrapplingHookNodeFields.Number(use.Hook.Position.X), Field(node!, GrapplingHookNodeFields.HookPositionXField));
            }
        }

        Assert.Contains(shown, entry => entry.Use is { Used: true, Hook.Thrown: false });
        Assert.Contains(shown, entry => entry.Use.Hook is { Thrown: true, Attached: false, Retracting: false });
        Assert.InRange(shown.Count(entry => entry.Use.Hook.Attached), Holding - 3, Holding + 3);
        Assert.Contains(shown, entry => entry.Use.Hook.Retracting);
        GrapplingHookUse held = shown.First(entry => entry.Use.Hook.Attached).Use;
        Assert.Equal(start.X + 550, held.Hook.Position.X, 5.0);

        // The hook that held on cost the item its share, once; the thrower gets frames again.
        Assert.Equal(0.5 - TestGameData.Raid.GrapplingHook.DurabilityPerHook, inventory.Containers[inventory.Belt].Items[0]!.Durability, precision: 6);
        Assert.True(second.Channels.BlackboardFrames > framesBefore);
        Assert.Equal((0, 0), (second.Channels.QuickItemHolds, second.Channels.InputDecodeFailures));
        return;

        ulong Field(PendulumSlot node, int field) => PendulumCodec.Integer(fields[field], node.Value);
    }

    private static long Asset => TestGameData.AssetId(GameNames.Items.GrapplingHook)!.Value;

    private static (RaidInventory Inventory, RaidWeapons Weapons, Dictionary<Guid, ulong> Objects) Prepare()
    {
        RaidInventory inventory = new(TestGameData.Items, GadgetTests.AddGadget(WeaponTests.WithWeapons(), Asset, 0));
        Dictionary<Guid, ulong> objects = new() { [inventory.Containers[inventory.Belt].Items[0]!.Id] = Hook };
        return (inventory, new RaidWeapons(inventory, TestGameData.Data), objects);
    }

    private static void Apply(RaidWeapons weapons, Dictionary<Guid, ulong> objects, uint from, uint to, ulong flags, byte change)
    {
        for (uint frame = from; frame <= to; frame++)
        {
            weapons.Apply(new WeaponInput(frame, flags, change == 0 ? 0 : Hook, change), objects);
        }
    }
}
