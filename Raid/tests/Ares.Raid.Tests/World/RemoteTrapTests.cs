using System.Numerics;
using Ares.Common.Game.Inventory;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.Tests.World;

/// <summary>What raiders put down and set off from afar: the remote in their hand, the empty stack that waits for it and what everybody then sees.</summary>
public sealed class RemoteTrapTests
{
    private const long Self = 42;
    private const long Other = 43;
    private const ulong Drawn = 36;

    private const ulong Up = (1UL << WeaponProtocol.AllowPrimaryBit) | (1UL << FirearmProtocol.AllowSecondaryBit);
    private const ulong Down = Up | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Pressed = Down | (1UL << WeaponProtocol.FirePressedBit);
    private const ulong Remote = Up | (1UL << WeaponProtocol.SecondaryDownBit);
    private const ulong RemoteHeld = Remote | (1UL << WeaponProtocol.SecondaryOldBit);

    [Fact]
    public void A_flare_goes_up_over_its_place_from_afar_and_everybody_sees_it()
    {
        ScriptedRaiders raid = PutDown(TrapKind.RemoteFlare, out ScriptedPlayer foe, out RaidTrap trap);
        ScriptedPlayer owner = raid.First;
        raid.StandAt(owner, owner.Member.Spawn.Location with { X = owner.Member.Spawn.Location.X + 3000 });
        Assert.Empty(owner.Raid.Flares.All);

        UseRemote(raid);
        raid.Run(RemoteFlares.Delay + 0.3);
        WorldFlare flare = Assert.Single(owner.Raid.Flares.All);
        Assert.Equal((0L, 0UL, RemoteFlares.TotalTime), (flare.Player, flare.Pawn, flare.TotalTime));
        Assert.Equal(trap.Location with { Z = trap.Location.Z + RemoteFlares.LauncherHeight }, flare.LauncherLocation);
        Assert.Equal((true, true), (owner.Channels.HasFlareLauncher(0), foe.Channels.HasFlareLauncher(0)));
        raid.Run(DownedFlares.FlareDelay + 0.5);
        Assert.Equal((true, true), (owner.Channels.HasFlare(0), foe.Channels.HasFlare(0)));
        Assert.Equal(TestGameData.Raid.DownedFlare.LifetimeSeconds + RemoteFlares.TotalTime - DownedFlares.TotalTime,
            owner.Raid.Flares.All[0].EndsAt - owner.Raid.Flares.All[0].LaunchedAt, 6);

        // The box it came from is gone, and so is its empty stack.
        Assert.Equal(TrapPhase.Gone, owner.Raid.Traps.All[trap.Index].Phase);
        Assert.Equal(TrapKind.Remains, owner.Raid.Traps.All[^1].Kind);
        Assert.Null(InBelt(owner));
    }

    [Fact]
    public void Two_raiders_see_the_same_fireworks_and_the_box_is_gone_afterwards()
    {
        ScriptedRaiders raid = PutDown(TrapKind.Fireworks, out ScriptedPlayer foe, out RaidTrap box);
        ScriptedPlayer owner = raid.First;
        WorldArc arc = owner.Raid.Arcs.Spawn(Arcs.Wasp, box.Location with { X = box.Location.X + 20000, Z = box.Location.Z + 300 }, default)!;
        UseRemote(raid);
        Assert.Null(InBelt(owner));
        raid.Run(FireworksBoxes.LongestStart + (FireworksBoxes.Rockets * FireworksBoxes.Interval) + 0.5);

        RaidTrap after = owner.Raid.Traps.All[box.Index];
        Assert.Equal((TrapPhase.Gone, FireworksBoxes.Rockets), (after.Phase, after.Calls.Count));
        Assert.True(after.Calls.Select(call => call.Values[PropertyNames.RandSeed]).Distinct().Count() > 1);
        int[] seen = [.. ((ScriptedPlayer[])[owner, foe]).Select(player => player.Sent.Count(bunch =>
            after.Calls.Any(call => PlayerTrapsTests.Alike(bunch, owner.Raid.TrapBunches.CallBunch(after, call, 0)))))];
        Assert.Equal([FireworksBoxes.Rockets, FireworksBoxes.Rockets], seen);
        Assert.Equal((1, 1), (PlayerTrapsTests.Destroyed(owner), PlayerTrapsTests.Destroyed(foe)));
        Assert.Equal(DeployedTraps.Remains[TrapKind.Fireworks], owner.Raid.Traps.All[^1].ActorClass);
        Assert.Contains(owner.Raid.Arcs.AlertnessEvents, entry => entry.Arc == arc.Index && entry.Change.Cause.Sense == ArcSense.WorldNoise);
    }

    [Fact]
    public void A_shot_fireworks_box_blows_up_once_and_launches_no_more()
    {
        ScriptedRaiders raid = PutDown(TrapKind.Fireworks, out ScriptedPlayer foe, out RaidTrap box);
        raid.StandAt(foe, box.Location with { X = box.Location.X + 100 });
        UseRemote(raid);
        raid.Run(1);
        int launched = raid.First.Raid.Traps.All[box.Index].Calls.Count;
        Assert.True(raid.First.Raid.Traps.Hit(box.Index, 1000, Other, raid.World));
        raid.Run(FireworksBoxes.LongestBreakDelay + 1);

        RaidTrap after = raid.First.Raid.Traps.All[box.Index];
        Assert.Equal((TrapPhase.Gone, launched + 1, FunctionNames.MulticastOnDestroyedByHealthDepleted), (after.Phase, after.Calls.Count, after.Calls[^1].Function));
        Assert.False(foe.Member.Vitals is { IsFullHealth: true, ShieldIsFull: true });
    }

    [Theory]
    [InlineData(TrapKind.RemoteFlare)]
    [InlineData(TrapKind.Fireworks)]
    public void The_empty_stack_stays_in_hand_until_nothing_waits_for_its_remote(TrapKind kind)
    {
        ScriptedRaiders raid = PutDown(kind, out _, out RaidTrap trap);
        ScriptedPlayer owner = raid.First;
        raid.Run(5);
        Assert.Equal(0, InBelt(owner)?.Amount);
        Assert.True(owner.Raid.Traps.Waits(Self, trap.Trap.TechnicalName));

        // Somebody shoots what it was for.
        Assert.True(owner.Raid.Traps.Hit(trap.Index, 1000, Other, raid.World));
        raid.Run(0.5);
        Assert.False(owner.Raid.Traps.Waits(Self, trap.Trap.TechnicalName));
        Assert.Null(InBelt(owner));
    }

    [Fact]
    public void A_remote_works_the_moment_it_is_pressed_and_the_client_is_shown_its_use()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects, DeployableTrapDefinition trap) = Hold(1);
        ContainerItem item = inventory.Containers[inventory.Belt].Items[0]!;
        const ulong Always = 1UL << QuickItemNodes.RemoteTriggeredBit;
        Assert.True(inventory.TakeFrom(item.Id, 1, keepsEmpty: true));
        Run(weapons, objects, 30, 79, Up);
        Assert.Equal(Always, Use(79));
        Run(weapons, objects, 80, 80, Remote);
        Assert.Equal([trap.TechnicalName], weapons.TakeUsedRemotes());
        Assert.Equal(new ItemUseState(item.Id, false, null) { SecondaryBeingUsed = true, PutsDown = true }, weapons.UseState);
        Assert.Equal(Always | (1UL << QuickItemNodes.SecondaryBeingUsedBit), Use(80));
        PendulumVariable node = HealingItemUseTests.Node(weapons, 80, objects);
        Assert.Equal(HealingItemUseTests.Time(80), HealingItemUseTests.Field(node, QuickItemNodes.PlainItemNodeLastUseTimeField));
        Assert.Equal((ulong)LastItemUseState.SecondaryUse, HealingItemUseTests.Field(node, QuickItemNodes.PlainItemNodeLastUseStateField));

        // However long it is held, it is one use, and the next press is another.
        Run(weapons, objects, 81, 140, RemoteHeld);
        Assert.Empty(weapons.TakeUsedRemotes());
        Assert.True(weapons.UseState?.SecondaryBeingUsed);
        Run(weapons, objects, 141, 145, Up);
        Assert.Equal(Always, Use(145));
        Run(weapons, objects, 146, 146, Remote);
        Assert.Single(weapons.TakeUsedRemotes());
        return;

        ulong Use(uint frame) => HealingItemUseTests.Field(HealingItemUseTests.Node(weapons, frame, objects), QuickItemNodes.PlainItemNodeUseBitsField);
    }

    [Fact]
    public void An_empty_stack_is_no_item_to_keep_drop_or_stow()
    {
        (RaidInventory inventory, _, _, _) = Hold(2);
        ContainerItem item = inventory.Containers[inventory.Belt].Items[0]!;
        Assert.True(inventory.TakeFrom(item.Id, 1, keepsEmpty: true));
        Assert.False(inventory.HasEmptyStacks);
        Assert.True(inventory.TakeFrom(item.Id, 1, keepsEmpty: true));
        Assert.True(inventory.HasEmptyStacks);

        Assert.False(inventory.Apply(Command(InventoryCommandType.SwapItems, inventory.Backpack, 3)));
        Assert.True(inventory.Apply(Command(InventoryCommandType.SwapItems, inventory.Belt, 1)));
        Assert.Equal(0, inventory.Containers[inventory.Belt].Items[1]?.Amount);
        Assert.DoesNotContain(inventory.CarriedHome(RaidOutcomes.Extracted), home => home.Item.GameAssetId == TestGameData.Data.Items.All[item.AssetIndex].AssetId);
        Assert.DoesNotContain(inventory.DeathDrops(TestGameData.Data.PlayerDowned, TestGameData.Data.Items, keepSafePocket: false), drop => drop.AssetIndex == item.AssetIndex);

        Assert.False(inventory.Salvage(item.Id, _ => []));

        inventory.DropEmptyStacks(_ => true);
        Assert.True(inventory.HasEmptyStacks);
        inventory.DropEmptyStacks(_ => false);
        Assert.False(inventory.HasEmptyStacks);
        Assert.Null(inventory.Containers[inventory.Belt].Items[1]);
        return;

        InventoryCommand Command(InventoryCommandType type, int container, ushort slot) =>
            new(type, new ItemContainerSlot(new ItemContainerHandle(inventory.Belt, 0), 0), new ItemContainerSlot(new ItemContainerHandle(container, 0), slot), 1, default);
    }

    private static DeployableTrapDefinition Definition(TrapKind kind)
    {
        Assert.SkipWhen(TestGameData.Data.Items.DeployableTraps.All(trap => trap.Disarm is null), "The game data has no traps, or is older than how they are taken back.");
        return TestGameData.Data.Items.DeployableTraps.First(trap => DeployedTraps.KindOf(trap.ActorClass) == kind);
    }

    private static ContainerItem? InBelt(ScriptedPlayer player) => player.Member.Inventory.Containers[player.Member.Inventory.Belt].Items[0];

    // The flare's item in hand.
    private static (RaidInventory Inventory, RaidWeapons Weapons, Dictionary<Guid, ulong> Objects, DeployableTrapDefinition Trap) Hold(int amount)
    {
        DeployableTrapDefinition trap = Definition(TrapKind.RemoteFlare);
        RaidInventory inventory = new(TestGameData.Items,
            HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[trap.TechnicalName].AssetId, amount));
        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        Dictionary<Guid, ulong> objects = new()
        {
            [slots[InventoryBlackboard.Firearm1Slot]!.Id] = 30,
            [slots[InventoryBlackboard.UnarmedSlot]!.Id] = 34,
            [inventory.Containers[inventory.Belt].Items[0]!.Id] = Drawn,
        };
        return (inventory, new RaidWeapons(inventory, TestGameData.Data), objects, trap);
    }

    private static void Run(RaidWeapons weapons, Dictionary<Guid, ulong> objects, uint first, uint last, ulong flags)
    {
        for (uint frame = first; frame <= last; frame++)
        {
            weapons.Apply(new WeaponInput(frame, flags, Drawn, 1), objects);
        }
    }

    // Two raiders of different squads, the first of whom put down the only one they had with their controls.
    private static ScriptedRaiders PutDown(TrapKind kind, out ScriptedPlayer foe, out RaidTrap trap)
    {
        DeployableTrapDefinition definition = Definition(kind);
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        ScriptedRaiders raid = new(new ScriptedPlayer(
            loadout: HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[definition.TechnicalName].AssetId, 1),
            collision: ScriptedClient.Map((spawn with { Z = spawn.Z - 11 }, new Vector3(9000, 9000, 10))))
        { Camera = (160, Math.PI / 4) });
        foe = raid.Join(Other);
        raid.Equip(raid.First, InBelt(raid.First)!);
        Play(raid, 60, _ => Up);
        Play(raid, (int)(definition.HoldDuration / PawnBlackboard.TickSeconds) + 20, step => step == 0 ? Pressed : Down);
        Play(raid, 10, _ => Up);
        trap = Assert.Single(raid.First.Raid.Traps.All);
        Assert.Equal((kind, Self), (trap.Kind, trap.Owner.Id));
        Assert.True(ArcRoutes.Distance(trap.Location, spawn) < definition.Placement.Range);
        Assert.Equal(0, InBelt(raid.First)?.Amount);

        // The other one gets it too.
        raid.Run(0.5);
        return raid;
    }

    private static void UseRemote(ScriptedRaiders raid)
    {
        Play(raid, 10, _ => Up);
        Play(raid, 10, step => step == 0 ? Remote : RemoteHeld);
        Play(raid, 5, _ => Up);
    }

    // Frames of the first raider's controls.
    private static void Play(ScriptedRaiders raid, int steps, Func<int, ulong> controls)
    {
        for (int step = 0; step < steps; step++)
        {
            raid.Control(raid.First, controls(step));
            if (step % 3 == 2)
            {
                raid.ServeWithoutInput(raid.First);
            }
        }
    }
}
