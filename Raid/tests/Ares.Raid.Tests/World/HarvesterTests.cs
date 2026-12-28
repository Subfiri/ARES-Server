using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players at the doors and lockers of the Harvester, on a map that has one and through their connections.</summary>
public sealed class HarvesterTests
{
    private const string Condition = "Harvester";

    private static readonly Lazy<RaidGameData?> s_raid = new(() => RealGameData.Data.Maps.FirstOrDefault(candidate => !candidate.Harvesters.IsEmpty) is { } map
        ? new RaidGameData(RealGameData.Data, map, ShippedContent.Value)
        : null, LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void A_raid_without_the_condition_has_neither()
    {
        ScriptedPlayer player = Player(condition: false);
        Assert.Null(player.Raid.Lockers);
        Assert.Equal((0, ""), (player.Raid.Channels.Lockers.Count, player.Channels.Lockers));
        Assert.All(HeldDoors(player.Raid), door => Assert.False(player.Raid.DoorStates.Present(door)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_player_holds_a_door_open_from_either_side_and_it_closes_by_itself(int side)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        DoorStates doors = player.Raid.DoorStates;
        (int door, ulong button) = AtDoor(raid, player, side);
        HeldDoor held = doors.Held(door)!;
        double seconds = (side == 0 ? held.Exterior : held.Interior).EndsAt(0);
        raid.Press(player, button);
        raid.Run(seconds - 0.2);
        Assert.True(doors.Holding(door));
        raid.Run(0.5);
        Assert.Equal((false, DoorOpenState.Opening), (doors.Holding(door), doors.Get(door).State.Open));
        Assert.Equal(1, player.Channels.DoorsHeldOpen);
        raid.Run(player.Raid.GameData.Map.Doors[door].OpeningSeconds!.Value);
        Assert.Equal((true, DoorOpenState.Open), (doors.IsOpen(door), doors.Get(door).State.Open));
        raid.Run(held.OpenSeconds + 10);
        Assert.Equal(DoorOpenState.Closed, doors.Get(door).State.Open);
    }

    [Theory]
    [InlineData("disconnects")]
    [InlineData("moves")]
    [InlineData("downed")]
    public void Who_stops_holding_a_door_leaves_it_to_the_others(string what)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        DoorStates doors = player.Raid.DoorStates;
        (int door, ulong button) = AtDoor(raid, player);
        AtDoor(raid, other);
        raid.Press(player, button);
        raid.Run(1);
        Assert.True(doors.Holding(door));
        Stop(raid, player, what);
        raid.Run(0.3);
        Assert.Equal((false, DoorOpenState.Closed), (doors.Holding(door), doors.Get(door).State.Open));

        raid.Press(other, button);
        raid.Run(doors.Held(door)!.Exterior.EndsAt(0) + 0.5);
        Assert.Equal(DoorOpenState.Opening, doors.Get(door).State.Open);
        Assert.Equal((0, 1), (player.Channels.DoorsHeldOpen, other.Channels.DoorsHeldOpen));
    }

    [Fact]
    public void Who_held_a_door_before_does_not_stop_the_next_player_with_a_late_step()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        DoorStates doors = player.Raid.DoorStates;
        (int door, ulong button) = AtDoor(raid, player);
        AtDoor(raid, other);
        HeldDoor held = doors.Held(door)!;
        double seconds = held.Exterior.EndsAt(0);
        raid.Press(player, button);
        raid.Run(seconds - 0.2);
        Assert.True(doors.HeldBy(door, player.Member.Id));

        // Nothing arrives from the first one while the door opens, closes again and somebody else holds it.
        raid.RunWithoutInput(player, player.Raid.GameData.Map.Doors[door].OpeningSeconds!.Value + held.OpenSeconds + 10);
        Assert.Equal((DoorOpenState.Closed, 0), (doors.Get(door).State.Open, player.Channels.DoorsHeldOpen));
        raid.Press(other, button);
        raid.RunWithoutInput(player, 1);
        Assert.True(doors.HeldBy(door, other.Member.Id));

        raid.Move(player);
        Assert.True(doors.HeldBy(door, other.Member.Id));
        raid.Run(seconds);
        Assert.Equal(DoorOpenState.Opening, doors.Get(door).State.Open);
        Assert.Equal((1, 1), (player.Channels.DoorsHeldOpen, other.Channels.DoorsHeldOpen));
    }

    [Fact]
    public void A_locker_is_breached_once_and_searched_by_one_player_after_the_other()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        HarvesterLockerStates lockers = player.Raid.Lockers!;
        AtLocker(raid, player);
        Assert.Equal($"ready={lockers.Count} open=0 breached=0 cancelled=0", player.Channels.Lockers);

        // Closed, it can't be searched.
        raid.Press(player, Use(player, LockerUse.Search));
        raid.Run(1);
        Assert.Null(player.Member.Inventory.OpenLoot);

        Breach(raid, player);
        Assert.Equal($"ready={lockers.Count} open=1 breached=1 cancelled=0", player.Channels.Lockers);
        Assert.Null(player.Member.Inventory.OpenLoot);
        raid.Press(player, Use(player, LockerUse.Search));
        raid.Run(1);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        Assert.Contains(player.Member.Inventory.LootItems, item => item is not null);
        Assert.Equal(LootActivityState.LootOpened, lockers.Get(0).Loot);

        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        AtLocker(raid, other);
        raid.Press(other, Use(other, LockerUse.Search));
        raid.Run(1);
        Assert.Null(other.Member.Inventory.OpenLoot);
        raid.CloseMenu(player);
        raid.Run(0.5);
        Assert.Null(player.Member.Inventory.OpenLoot);
        raid.Press(other, Use(other, LockerUse.Search));
        raid.Run(1);
        Assert.NotNull(other.Member.Inventory.OpenLoot);
    }

    [Fact]
    public void A_player_who_comes_later_gets_the_lockers_as_they_are()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        RaidWorld world = player.Raid;
        AtLocker(raid, player);
        Breach(raid, player);
        ScriptedPlayer late = raid.Join(43);
        AtLocker(raid, late);
        for (int locker = 0; locker < world.Lockers!.Count; locker++)
        {
            int channel = world.Channels.Lockers.Channel(locker);
            ChannelBunch open = Assert.Single(late.Sent, bunch => bunch.Channel == channel && bunch.Opened);
            Assert.Equal(world.LockerCatalog!.OpenBunch(locker, channel, open.Sequence!.Value, new HarvesterLockerView(world.Lockers.Get(locker))).Payload, open.Payload);
        }
    }

    [Theory]
    [InlineData("disconnects")]
    [InlineData("moves")]
    [InlineData("downed")]
    public void Who_stops_breaching_a_locker_leaves_it_to_the_others_with_what_is_done(string what)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        HarvesterLockerStates lockers = player.Raid.Lockers!;
        AtLocker(raid, player);
        AtLocker(raid, other);
        raid.Press(player, Use(player, LockerUse.Breach));
        raid.Run(2);
        Assert.Equal(player.Member.Id, lockers.Get(0).Hold?.Player);
        Stop(raid, player, what);
        raid.Run(0.3);
        HarvesterLockerState state = lockers.Get(0);
        Assert.Equal((LootActivityState.Idle, null), (state.Loot, state.Hold));
        Assert.InRange(state.KeptSeconds, 1, 2.5);
        Breach(raid, other, state.KeptSeconds);
        Assert.True(lockers.Get(0).Breached);
    }

    [Theory]
    [InlineData("disconnects")]
    [InlineData("dead")]
    public void Who_disconnects_or_dies_at_an_open_locker_leaves_only_what_they_did_not_take(string what)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        HarvesterLockerStates lockers = player.Raid.Lockers!;
        AtLocker(raid, player);
        Breach(raid, player);
        raid.Press(player, Use(player, LockerUse.Search));
        raid.Run(15);
        RaidInventory inventory = player.Member.Inventory;
        ContainerItem?[] items = [.. inventory.LootItems];
        int taken = Array.FindIndex(items, item => item is not null);
        int free = inventory.Containers[inventory.Backpack].Items.Index().First(slot => slot.Item is null).Index;
        Assert.True(inventory.Apply(RaidEndTests.Move(inventory.OpenLoot!.Value, (ushort)taken, inventory.Backpack, (ushort)free), out string? rejection), rejection);

        Stop(raid, player, what);
        raid.Run(1);
        Assert.Null(lockers.Get(0).Hold);
        Assert.Null(inventory.OpenLoot);
        Assert.Equal(items.Select((item, slot) => slot == taken ? null : item?.Id), lockers.Items(0).Select(item => item?.Id));
    }

    [Fact]
    public void A_player_with_full_hands_neither_holds_a_door_open_nor_breaches_a_locker()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        (int door, ulong button) = AtDoor(raid, player);
        WorldCarryable? crate = player.Raid.Carryables.Place(RealGameData.Data.Carryables[0].Class, player.Member.Spawn.Location, default, default, raid.World);
        Assert.NotNull(crate);
        Assert.True(player.Raid.Carryables.PickUp(crate.Index, player.Member.Id));
        raid.Press(player, button);
        raid.Run(0.5);
        Assert.False(player.Raid.DoorStates.Holding(door));

        AtLocker(raid, player);
        raid.Press(player, Use(player, LockerUse.Breach));
        raid.Run(0.5);
        Assert.Null(player.Raid.Lockers!.Get(0).Hold);
        Assert.Equal(2, player.Channels.RefusedInteractionRequests.Count(request => request.StartsWith("Carrying", StringComparison.Ordinal)));
    }

    // A player who has not possessed their character yet, and whom ARCs leave alone.
    internal static ScriptedPlayer Player(bool condition = true)
    {
        RealGameData.Require();
        Assert.SkipWhen(s_raid.Value is null, "the game data has no map with a Harvester");
        return new ScriptedPlayer(loadout: WeaponTests.WithWeapons(), gameData: s_raid.Value, condition: condition ? RealGameData.Data.MapConditions[Condition] : null)
        {
            Member = { Vanished = true },
        };
    }

    private static int[] HeldDoors(RaidWorld world) => [.. world.Doors.Doors.Select(door => door.Index).Where(door => world.DoorStates.Held(door) is not null)];

    // Puts a player at the outer button of the Harvester's first door; the door and the button.
    private static (int Door, ulong Button) AtDoor(ScriptedRaiders raid, ScriptedPlayer player, int button = 0)
    {
        Door door = player.Raid.Doors.Doors[HeldDoors(player.Raid)[0]];
        raid.StandAt(player, player.Raid.Doors.PlaceOf(door.Buttons[button])!.Value);
        player.ReportVisible((door.Cell, true, false));
        raid.Run(1);
        return (door.Index, door.Buttons[button]);
    }

    // Puts a player at the first locker, with its level.
    private static void AtLocker(ScriptedRaiders raid, ScriptedPlayer player)
    {
        raid.StandAt(player, player.Raid.Lockers!.Design(0).SearchLocation);
        player.ReportVisible((player.Raid.LockerCatalog!.Cell(0), true, false));
        raid.Run(1);
    }

    private static ulong Use(ScriptedPlayer player, LockerUse use) => player.Raid.LockerCatalog!.Interaction(0, use);

    // A player breaches the first locker, of which some seconds are done.
    private static void Breach(ScriptedRaiders raid, ScriptedPlayer player, double done = 0)
    {
        BunkerInteraction breach = player.Raid.Lockers!.Design(0).Breach;
        raid.Press(player, Use(player, LockerUse.Breach));
        raid.Run(breach.AlignmentSeconds + breach.HoldSeconds - done + 0.3);
        Assert.True(player.Raid.Lockers.Get(0).Breached);
        raid.Run(PlayerChannels.BreachEndingSeconds);
    }

    // What ends a player's use of something: a disconnect, a step, or what happens to the character.
    internal static void Stop(ScriptedRaiders raid, ScriptedPlayer player, string what)
    {
        switch (what)
        {
            case "disconnects":
                raid.Disconnect(player);
                break;
            case "moves":
                raid.Move(player);
                break;
            default:
                player.Suffer(what);
                break;
        }
    }
}
