using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>
/// The extracted onboarding raid (<see cref="RealGameData.DirectoryVariable"/>). Places are compared in the coordinates of its
/// level, to the centimetre.
/// </summary>
public sealed class OnboardingRaidDataTests
{
    private const string NoOnboardingRaid = "The game data was extracted without the onboarding raid.";
    private const string Level = "/Game/Pioneer/Maps/Onboarding/LI_Onboarding_01";

    [RealDataFact]
    public void Its_map_is_two_level_copies_at_the_first_player_s_place()
    {
        MapData map = Load(out _);

        Vector3D place = LevelCopies.Location(LevelCopies.FirstOnboardingPlace, LevelCopies.OnboardingPlaces);
        Assert.Equal(
            [
                new LevelCopy($"{Level}_Static", "LI_Onboarding_01_Static", "Instance_48", place),
                new LevelCopy($"{Level}_Dynamic", "LI_Onboarding_01_Dynamic", "Instance_49", place),
            ],
            map.LevelCopies);
        Assert.Contains($"{Level}_Static_Art_01", map.PlacedLevels.Keys);
        Assert.Empty(map.StreamingCells);
        Assert.Equal(("/Script/Angelscript.PioneerGameStateOnboarding", "GameMode.Location.Onboarding"), (map.GameMode.GameState.Class, map.GameMode.LocationTag));
        Assert.Equal(5100, Assert.Single(map.Rounds).MaxSessionLength);
    }

    /// <summary>Its map is in the same folder as the raid maps, but only a server that asks for it hears of it.</summary>
    [RealDataFact]
    public void It_is_no_raid_map()
    {
        _ = Load(out GameDataSet data);
        GameDataSet all = RealGameData.Data;

        Assert.DoesNotContain(data.RaidMaps, map => map.World == GameNames.Maps.Onboarding);
        Assert.Null(all.FindMap(GameNames.Maps.Onboarding));
        Assert.DoesNotContain(GameNames.Maps.Onboarding, all.OtherMaps);
        Assert.DoesNotContain(GameNames.Maps.Onboarding, all.LeftOutMaps);
        Assert.All(all.Maps, map => Assert.Empty(map.LevelCopies));
        Assert.All(all.Maps, map => Assert.Null(map.Onboarding));
    }

    [RealDataFact]
    public void A_player_starts_with_a_pistol_its_ammo_and_bandages()
    {
        OnboardingRaid raid = Raid(out MapData map, out GameDataSet data);

        Assert.Equal(new Vector3D(900, 9029, 381), At(map, Assert.Single(map.PlayerStarts).RootLocation));
        Assert.Equal(["DA_Item_Pistol_01 x1 0.99", "DA_Item_LightAmmo x87 1", "DA_Item_HealingHoT_Small x2 1"],
            raid.StartingItems.Select(item => FormattableString.Invariant($"{Name(item.DataAsset)} x{item.Amount} {item.Durability}")));
        Assert.All(raid.StartingItems, item => Assert.Contains(data.Items.All, known => known.DataAsset == item.DataAsset));
        Assert.Equal((7, 2, 1), (raid.Look.Skin.Length, raid.Look.BackpackFrame.Length, raid.Look.BackpackContainer.Length));
    }

    [RealDataFact]
    public void Four_checkpoints_bring_the_player_back()
    {
        OnboardingRaid raid = Raid(out MapData map, out _);

        Assert.Equal(3.5, raid.RespawnSeconds);
        Assert.Equal(
            [
                (new Vector3D(3313, -6808, 1040), new Vector3D(4149, -5895, 1207), -110),
                (new Vector3D(5786, -9172, 1407), new Vector3D(5710, -9121, 1350), -45),
                (new Vector3D(6158, -13166, -395), new Vector3D(5693, -13407, -657), -130),
                (new Vector3D(6227, -20016, 391), new Vector3D(3957, -16230, -347), -75),
            ],
            raid.Checkpoints.OrderByDescending(point => point.Box.Center.Y).Select(point => (At(map, point.Box.Center), At(map, point.RespawnLocation), Math.Round(point.RespawnRotation.Yaw))));
        Assert.All(raid.Checkpoints, point => Assert.True(point.FirstTimeOnly));
        Assert.Equal(15, Assert.Single(map.PlayableAreas).Points.Length);
    }

    [RealDataFact]
    public void Nine_containers_have_a_loot_type_and_a_class_with_their_times()
    {
        MapData map = Load(out _);
        ImmutableArray<LootContainerClass> classes =
            GameDataDirectory.Open(RealGameData.Directory!).ReadTable(GameTables.LootContainerClasses, GameDataJsonContext.Default.LootContainerClass);

        Assert.Equal(
            [
                (new Vector3D(635, 9489, 337), "TorchGinger", 2),
                (new Vector3D(2417, 1520, 458), "OnboardingTutorialContainer", 3.5),
                (new Vector3D(1670, 550, 873), "OnboardingBackpack.B", 0),
                (new Vector3D(4477, -2638, 957), "OnboardingBackpack.A", 0),
                (new Vector3D(7997, -10293, 1123), "OnboardingMedicalBag", 0),
                (new Vector3D(1014, -10495, 110), "OnboardingBackpack.C", 0),
                (new Vector3D(4965, -13860, -770), "OnboardingDownedRaider", 0),
                (new Vector3D(4780, -17961, 318), "OnboardingBackpack.E", 0),
                (new Vector3D(9264, -23108, 267), "OnboardingBackpack.D", 0),
            ],
            map.PlacedLoot.OrderByDescending(container => container.Location.Y)
                .Select(container => (At(map, container.Location), container.LootType!["Loot.Container.".Length..], Class(container).HoldSeconds)));
        Assert.All(map.PlacedLoot, container => Assert.Equal(135, Class(container).PromptDistance));
        return;

        LootContainerClass Class(PlacedLootContainer container) => classes.Single(type => type.Container.Class == container.Class);
    }

    [RealDataFact]
    public void Two_items_lie_around()
    {
        OnboardingRaid raid = Raid(out MapData map, out GameDataSet data);

        Assert.Equal(
            [
                (new Vector3D(5676, -7775, 1341), "DA_Item_Salvage_Trinket_RubberDuck_Standard", 1),
                (new Vector3D(7932, -10291, 1137), "DA_Item_HealthPack_01", 1),
            ],
            raid.Pickups.Select(item => (At(map, item.Location), Name(item.DataAsset), item.Amount)));
        Assert.All(raid.Pickups, item => Assert.Contains(data.Items.All, known => known.DataAsset == item.DataAsset));
    }

    [RealDataFact]
    public void The_breached_door_goes_and_what_blocks_the_way_moves_up()
    {
        OnboardingRaid raid = Raid(out MapData map, out _);
        AmbushDoor ambush = raid.Ambush;

        DoorPlacement door = Assert.Single(map.Doors);
        Assert.Equal((door.Cell, door.Actor), (ambush.Cell, ambush.Actor));
        Assert.True(door.StartAsSealed);
        Assert.Equal((5, 1, 14, 800, false), (ambush.Breach.HoldSeconds, ambush.Breach.AlignmentSeconds, ambush.Seconds, ambush.Rise, ambush.KeepsHoldProgress));
        Assert.EndsWith("DA_Onboarding_InteractionAnimation_DoorBreach_01", ambush.Breach.AnimationContainer, StringComparison.Ordinal);
        Assert.Equal((new Vector3D(3825, -8912, 450), 90), (At(map, ambush.BlockerLocation), ambush.BlockerRotation.Yaw));
    }

    [RealDataFact]
    public void The_elevator_has_a_lever_and_two_switches_in_its_zone()
    {
        MapData map = Load(out _);

        ExtractionPointPlacement point = Assert.Single(map.ExtractionPoints);
        Assert.Equal((ExtractionPointKind.OnboardingElevator, new Vector3D(7881, -22056, 72)), (point.Kind, At(map, point.Location)));
        ExtractionPointModel model = map.ExtractionModels[ExtractionPointKind.OnboardingElevator];
        Assert.Equal((new Vector3D(530, 415, 160), new Vector3D(0, 0, 60)), (model.ZoneHalfExtent, model.ZoneLocation));
        Assert.Equal([0, 5, 5], model.Buttons.Take(3).Select(button => button.HoldSeconds));
        Assert.Equal(["ElevatorSummonInteraction", "DescendInteraction_A", "DescendInteraction_B"], model.Buttons.Take(3).Select(button => button.Component));
    }

    [RealDataFact]
    public void A_wasp_comes_in_the_mire_and_a_snitch_after_the_elevator_is_called()
    {
        OnboardingRaid raid = Raid(out MapData map, out GameDataSet data);
        Assert.Equal(2, raid.Spawners.Length);
        OnboardingSpawner mire = raid.Spawners.Single(spawner => spawner.Actor != map.ExtractionPoints[0].Actor);
        OnboardingSpawner elevator = raid.Spawners.Single(spawner => spawner != mire);

        Assert.Equal((new Vector3D(6531, -17965, -655), 0, null), (At(map, mire.Location), mire.DelaySeconds, mire.ReinforcementTable));
        Assert.Equal([1480, 1280, 640], mire.Triggers.Select(box => Math.Round(box.HalfExtent.X)));
        Assert.Equal("DA_EnemyType_LightDrone_02", Only(mire.EnemyTable));

        Assert.Equal((new Vector3D(12931, -21874, -592), 12), (At(map, elevator.Location), elevator.DelaySeconds));
        Assert.Empty(elevator.Triggers);
        Assert.Equal("DA_EnemyType_SnitchDrone_Onboarding", Only(elevator.EnemyTable));
        Assert.Equal("DA_EnemyType_LightDrone_02", Only(elevator.ReinforcementTable!));

        Assert.Equal([26, 12], raid.Spawners.OrderBy(spawner => spawner == elevator)
            .Select(spawner => map.SplinePaths.Single(path => path.Name == spawner.Path).Points.Length));
        return;

        string Only(string table) => Assert.Single(Assert.Single(data.EnemyTables[table].Groups).Kinds).EnemyType;
    }

    [RealDataFact]
    public void A_raider_waits_on_the_roof()
    {
        RooftopRaider raider = Raid(out MapData map, out _).Raider;

        Assert.Equal((new Vector3D(3994, -7414, 1886), 85, 50), (At(map, raider.Location), raider.Rotation.Yaw, raider.Health));
        Assert.Equal([new Vector3D(2638, -4296, 855), new Vector3D(4022, -4012, 855)], raider.Triggers.Select(box => At(map, box.Center)));
        Assert.Equal(("DA_Item_BattleRifle_LeverAction_01", 15, 0.85, 3), (Name(raider.Weapon), raider.WeaponDamage, raider.Accuracy, raider.MostHits));
        Assert.Equal((3.2, 12, 3.3, 66), (raider.FirstShotSeconds, raider.HelpSeconds, raider.DeathSeconds, raider.MuzzleHeight));
    }

    /// <summary>Whatever a table holds a place of has moved with its level.</summary>
    [RealDataFact]
    public void Everything_is_near_the_first_player_s_place()
    {
        MapData map = Load(out _);
        Vector3D place = map.LevelCopies[0].Location;

        IEnumerable<Vector3D> places =
        [
            .. map.PlayerStarts.Select(start => start.RootLocation), .. map.LootSockets.Select(socket => socket.Location),
            .. map.LooseItemSockets.Select(socket => socket.Location), .. map.PlacedLoot.Select(container => container.Location),
            .. map.PlayableAreas.SelectMany(area => area.Points), .. map.SplinePaths.SelectMany(path => path.Points),
            .. map.Ladders.Select(ladder => ladder.Location), .. map.AirNavigation.Octrees.Select(octree => octree.Origin),
            .. map.VisibilityBlockers.Blockers.Select(blocker => new Vector3D(blocker.Location.X, blocker.Location.Y, blocker.Location.Z)),
        ];

        Assert.All(places, at => Assert.True(Math.Abs(at.X - place.X) < 60000 && Math.Abs(at.Y - place.Y) < 60000 && Math.Abs(at.Z - place.Z) < 20000, $"{at}"));
        Assert.Equal(2, map.AirNavigation.Octrees.Length);
        Assert.NotEmpty(map.VisibilityBlockers.Blockers);
        Assert.Empty(map.GroundNavigation.Meshes);
    }

    private static OnboardingRaid Raid(out MapData map, out GameDataSet data)
    {
        map = Load(out data);
        return map.Onboarding ?? throw new InvalidOperationException("The map has no onboarding table.");
    }

    private static MapData Load(out GameDataSet data)
    {
        Assert.SkipUnless(File.Exists(Path.Combine(RealGameData.Directory!, MapTables.LevelCopies(GameNames.Maps.Onboarding))), NoOnboardingRaid);
        data = GameDataSet.Load(RealGameData.Directory!, MapSelection.Only(GameNames.Maps.Onboarding));
        return Assert.Single(data.Maps);
    }

    // Where a place in the world is in the copied level.
    private static Vector3D At(MapData map, Vector3D world)
    {
        Vector3D origin = map.LevelCopies[0].Location;
        return new Vector3D(Math.Round(world.X - origin.X), Math.Round(world.Y - origin.Y), Math.Round(world.Z - origin.Z));
    }

    private static string Name(string dataAsset) => dataAsset[(dataAsset.LastIndexOf('.') + 1)..];
}
