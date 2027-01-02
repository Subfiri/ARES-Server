using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.Tests.World;

/// <summary>The Storm Huts of Snowblind on Pendola Pass, through the connections of its raiders.</summary>
public sealed class StormHutTests
{
    private const string Code = "DA_Item_Salvage_BlizzardKeyItem";
    private const string Box = "BP_StackingBox_Dynamic_Blizzard";

    // How far from a hut's door anything inside it is at most, in centimetres.
    private const double Inside = 1000;

    [Fact]
    public void A_code_from_the_ground_opens_a_hut_whose_loot_can_be_searched_then()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        RaidWorld world = player.Raid;
        LootContainer buried = world.Loot.Containers.First(container => container.Buried is not null && world.LootStates.Items(container.Index).OfType<ContainerItem>().Any(IsCode));
        raid.StandAt(player, buried.Location with { X = buried.Location.X - 100 });
        raid.Run(1);
        world.Buried.Find(buried.Index, player.Member.Id);
        raid.Run(0.5);
        raid.Press(player, buried.DigInteraction);
        raid.Run(buried.Buried!.Dig.AlignmentSeconds + buried.Buried.Dig.HoldSeconds + 1);
        WorldPickup code = Assert.Single(world.Pickups.All, pickup => IsCode(pickup.Item));
        raid.Press(player, code.Interaction);
        raid.Run(2);
        Assert.Equal(1, Codes(player));

        Door hut = Huts(world)[0];
        Unlock(raid, player, hut);
        Assert.Equal((0, DoorOpenState.Open), (Codes(player), world.DoorStates.Get(hut.Index).State.Open));
        LootContainer weapons = Assert.Single(Weapons(world, hut));
        raid.StandAt(player, weapons.Location with { X = weapons.Location.X - 80 });
        raid.Run(1);
        raid.Press(player, weapons.Interaction);
        raid.Run(5);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        Assert.Contains(player.Member.Inventory.LootItems, item => item is not null);
    }

    [Fact]
    public void Everyone_gets_the_open_door_and_its_alarm_who_joins_late_too()
    {
        ScriptedRaiders raid = new(Player(code: true));
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        RaidWorld world = player.Raid;
        Door hut = Huts(world)[0];
        int lamp = world.Channels.StormHutLamps.Channel(0);
        other.ReportVisible((hut.Cell, true, false));
        raid.Run(1);
        Assert.Equal(Lamp(other, alarm: false), Opened(other, lamp).Payload);
        int sent = other.Sent.Count;

        Unlock(raid, player, hut);
        Assert.Contains(other.Sent.Skip(sent), bunch => bunch.Channel == world.Channels.Doors.Channel(hut.Index));
        Assert.Equal(world.StormHutCatalog!.UpdateBunch(0, lamp, false, true).Payload, Assert.Single(other.Sent.Skip(sent), bunch => bunch.Channel == lamp).Payload);
        Assert.Equal([true, .. Enumerable.Repeat(false, world.StormHuts!.Count - 1)], Enumerable.Range(0, world.StormHuts.Count).Select(world.StormHuts.Alarm));

        ScriptedPlayer late = raid.Join(44);
        late.ReportVisible((hut.Cell, true, false));
        raid.Run(1);
        Assert.Equal(Lamp(late, alarm: true), Opened(late, lamp).Payload);
        ChannelBunch door = Opened(late, world.Channels.Doors.Channel(hut.Index));
        DoorState open = world.DoorStates.Get(hut.Index).State;
        Assert.Equal((DoorLockState.Unlocked, DoorOpenState.Open), (open.Lock, open.Open));
        Assert.Equal(world.Doors.OpenBunch(hut, door.Channel, door.Sequence!.Value, world.DoorStates.Buttons(hut.Index), open).Payload, door.Payload);
        return;

        ReadOnlyMemory<byte> Lamp(ScriptedPlayer client, bool alarm) => world.StormHutCatalog!.OpenBunch(0, lamp, Opened(client, lamp).Sequence!.Value, alarm).Payload;
    }

    [Fact]
    public void Without_a_code_a_hut_stays_shut()
    {
        ScriptedRaiders raid = new(Player());
        Door hut = Huts(raid.First.Raid)[0];
        Unlock(raid, raid.First, hut);
        Assert.Equal((DoorLockState.Locked, DoorOpenState.Closed), (raid.First.Raid.DoorStates.Get(hut.Index).State.Lock, raid.First.Raid.DoorStates.Get(hut.Index).State.Open));
        Assert.False(raid.First.Raid.StormHuts!.Alarm(0));
    }

    [Fact]
    public void Each_hut_holds_loot_and_the_ground_more_codes_than_there_are_huts()
    {
        RaidWorld world = Player().Raid;
        Assert.All(Huts(world), hut => Assert.Single(Weapons(world, hut)));

        // Boxes the other raids don't have.
        Assert.Contains(world.Loot.Containers, container => container.Socket?.Actor.StartsWith(Box, StringComparison.Ordinal) == true);
        int codes = world.Loot.Containers.Count(container => world.LootStates.Items(container.Index).OfType<ContainerItem>().Any(IsCode));
        Assert.True(codes > Huts(world).Length, $"{codes} codes");
    }

    [Fact]
    public void Only_an_unlocked_hut_lets_a_raider_through_its_doorway()
    {
        RaidGameData data = Data();
        MapData map = data.Map;
        string[] layers = [.. map.Doors.Where(door => door.Hut is not null).Select(door => door.DataLayer!).Distinct(StringComparer.Ordinal)];
        DoorStates states = new(map.Doors, layers);
        StormHutStates huts = StormHutStates.Of(map.Doors, states)!;
        CollisionWorld world = new(RealMaps.Trees(GameNames.Maps.PendolaPass), layers) { Doors = new DoorCollision(RealMaps.Collision(GameNames.Maps.PendolaPass), map.Doors, states) };
        (int Door, Vector3D Way)[] ways = [.. map.Doors.Index().Where(door => door.Item.Hut is not null).Select(door => (door.Index, door.Item.StopsClosing!.Box.Center))];
        Assert.Equal(huts.Count, ways.Length);
        Assert.All(ways, way => Assert.True(Blocked(way.Way)));

        Assert.All(ways, way => Assert.True(states.Unlock(way.Door)));
        states.Advance(0);
        states.Advance(10);
        Assert.All(ways, way => Assert.False(Blocked(way.Way)));
        return;

        bool Blocked(Vector3D way) => world.OverlapCapsule(way, Quaternion.Identity, 20, 60, PlacementFlags.BlocksPawn);
    }

    [Fact]
    public void Other_raids_have_the_shelters_doors_and_neither_huts_nor_codes()
    {
        ScriptedPlayer player = Player(condition: false);
        RaidWorld world = player.Raid;
        Assert.Null(world.StormHuts);
        Assert.Equal(0, world.Channels.StormHutLamps.Count);
        Assert.DoesNotContain(Huts(world), hut => world.DoorStates.Present(hut.Index));
        Assert.All(Huts(world), hut => Assert.True(world.DoorStates.Present(Shelter(world, hut))));
        Assert.DoesNotContain(world.Loot.Containers, container => world.LootStates.Items(container.Index).OfType<ContainerItem>().Any(IsCode));
        RaidWorld snowblind = Player().Raid;
        Assert.All(Huts(snowblind), hut => Assert.Equal((true, false), (snowblind.DoorStates.Present(hut.Index), snowblind.DoorStates.Present(Shelter(snowblind, hut)))));
    }

    [Fact]
    public void Game_data_older_than_the_huts_says_so_for_the_raids_that_have_them()
    {
        RaidGameData data = Data();
        RoundConfiguration snowblind = data.Data.MapConditions["Blizzard"];
        Assert.False(data.LacksStormHuts(snowblind));
        RaidGameData older = SyntheticHarvester.EmptyMap("/Game/Synthetic/Cells/StormHuts", content => content with
        {
            DataLayers = data.Map.DataLayers,
            Doors = [.. data.Map.Doors.Where(door => door.Hut is not null).Select(door => door with { Hut = null })],
        });
        Assert.True(older.LacksStormHuts(snowblind));
        Assert.False(older.LacksStormHuts(data.Data.MapConditions["Frigate"]));
        Assert.False(older.LacksStormHuts(null));
    }

    [Fact]
    public void The_hatch_on_a_shelter_opens_from_inside_only()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        RaidWorld world = player.Raid;
        Door hatch = world.Doors.Doors.First(door => door.Off is not null && world.GameData.Map.Doors[door.Index].Actor.Contains("Hatch", StringComparison.Ordinal));
        foreach (ulong button in hatch.Buttons)
        {
            raid.StandAt(player, world.Doors.PlaceOf(button)!.Value);
            player.ReportVisible((hatch.Cell, true, false));
            raid.Run(1);
            raid.Press(player, button);
            raid.Run(5);
            Assert.Equal(button != hatch.Off, world.DoorStates.IsOpen(hatch.Index));
        }

        Assert.Equal(hatch.Buttons[0], hatch.Off);
    }

    private static RaidGameData Data()
    {
        RaidGameData data = RealMaps.Game(GameNames.Maps.PendolaPass);
        Assert.SkipUnless(data.Map.Doors.Any(door => door.Hut is not null), "the game data is older than the Storm Huts");
        return data;
    }

    // A player whom ARCs leave alone, under Snowblind when asked, with a code in the backpack when asked.
    private static ScriptedPlayer Player(bool condition = true, bool code = false)
    {
        RaidGameData data = Data();
        RoundConfiguration? snowblind = condition ? data.Data.MapConditions["Blizzard"] : null;
        PlayerLoadout standard = InventoryTests.StandardLoadout();
        PlayerLoadout loadout = code ? DoorUnlockTests.WithBackpackItem(standard, data.Data.Items.ByTechnicalName[Code].AssetId) : standard;
        LootSpawnRules rules = LootSpawnRules.Of(data.Map, data.LootSpawn.Under(snowblind));
        return new ScriptedPlayer(loadout: loadout, lootRules: rules, gameData: data, condition: snowblind) { Member = { Vanished = true } };
    }

    private static Door[] Huts(RaidWorld world) => [.. world.Doors.Doors.Where(door => world.GameData.Map.Doors[door.Index].Hut is not null)];

    // The weapon cases in a hut.
    private static IEnumerable<LootContainer> Weapons(RaidWorld world, Door hut) => world.Loot.Containers.Where(container =>
        container.ClassName.Contains("WeaponCase", StringComparison.Ordinal) && Distance(container.Location, world.GameData.Map.Doors[hut.Index].ButtonPlaces!.Interior) < Inside);

    private static int Shelter(RaidWorld world, Door hut)
    {
        StormHut placed = world.GameData.Map.Doors[hut.Index].Hut!;
        return world.GameData.Map.Doors.ToList().FindIndex(door => door.Cell == placed.ShelterCell && door.Actor == placed.Shelter);
    }

    // Has a player use the keypad of a hut and wait until its door has opened.
    private static void Unlock(ScriptedRaiders raid, ScriptedPlayer player, Door hut)
    {
        raid.StandAt(player, player.Raid.Doors.PlaceOf(hut.Unlock!.Value)!.Value);
        player.ReportVisible((hut.Cell, true, false));
        raid.Run(1);
        raid.Press(player, hut.Unlock.Value);
        raid.Run(5);
    }

    private static ChannelBunch Opened(ScriptedPlayer player, int channel) => Assert.Single(player.Sent, bunch => bunch.Channel == channel && bunch.Opened);

    private static bool IsCode(ContainerItem item) => item.AssetIndex == RealGameData.Data.Items.ByTechnicalName[Code].UsableIndex;

    private static int Codes(ScriptedPlayer player) => player.Member.Inventory.Carrying(new HashSet<ushort> { (ushort)RealGameData.Data.Items.ByTechnicalName[Code].UsableIndex });

    private static double Distance(Vector3D from, Vector3D to) => Math.Sqrt(Math.Pow(from.X - to.X, 2) + Math.Pow(from.Y - to.Y, 2) + Math.Pow(from.Z - to.Z, 2));
}
