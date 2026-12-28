using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.Tests.World;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.Quests;

/// <summary>Unlocking a keyed door counts the quest interactions its class lists for its unlock button.</summary>
public sealed class DoorUnlockQuestTests
{
    private const string Cell = "/Game/Synthetic/Cells/ArmoredTruck";
    private const string DoorClass = "/Game/Pioneer/Interactables/Doors/BP_InteractiveDoor_PatrolCar_01.BP_InteractiveDoor_PatrolCar_01_C";
    private const string ArmoredTruckAsset = "DA_InteractionQuest_BG_ArmoredTruck";
    private const long ArmoredTruckTarget = -1096866704;
    private const int QuestId = 332431490;
    private const int UnlockGoalId = 929107940;

    private static readonly Lazy<RaidGameData> s_raid = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void Unlocking_a_patrol_car_door_with_its_key_counts_the_quest_goal()
    {
        PlayerLoadout loadout = DoorUnlockTests.WithBackpackItem(InventoryTests.StandardLoadout(), TestGameData.RubberDuck.AssetId) with
        {
            Quests = [new AcceptedQuest(QuestId, [])],
        };
        ScriptedPlayer session = new(gameData: s_raid.Value, loadout: loadout);
        Door door = OpenDoor(session);

        session.Input(30, 33, door.Unlock!.Value);
        session.Service(123.5);

        Assert.Equal((1, 0), (session.Channels.DoorUnlocks, session.Channels.MissingDoorKeys));
        Assert.Equal((1, 1), session.Member.Quests.Amount(UnlockGoalId));
    }

    [Fact]
    public void Unlocking_a_patrol_car_door_without_its_key_does_not_count_the_quest_goal()
    {
        PlayerLoadout loadout = InventoryTests.StandardLoadout() with
        {
            Quests = [new AcceptedQuest(QuestId, [])],
        };
        // Use a key item that the standard loadout does not carry (amount 100 of rubber ducks exceeds the 4 carried).
        DoorPlacement placement = new(Cell, "PatrolCarDoor")
        {
            Class = DoorClass,
            StartAsLocked = true,
            UnlockItems = [new DoorUnlockItem(TestGameData.RubberDuck.ItemClass, 100, true)],
            ButtonPlaces = new DoorButtonPlaces(Exterior: new Vector3D(0, 0, 0), Interior: new Vector3D(0, 0, 0), Unlock: new Vector3D(0, 0, 0)),
        };
        ScriptedPlayer session = new(gameData: Create(placement), loadout: loadout);
        Door door = OpenDoor(session);

        session.Input(30, 33, door.Unlock!.Value);
        session.Service(123.5);

        Assert.Equal((0, 1), (session.Channels.DoorUnlocks, session.Channels.MissingDoorKeys));
        Assert.Equal((0, 0), session.Member.Quests.Amount(UnlockGoalId));
    }

    private static Door OpenDoor(ScriptedPlayer session)
    {
        Door door = Assert.Single(session.Raid.Doors.Doors);
        session.Flush("start");
        session.Call(FunctionNames.ServerNotifyHasLoadedInitialLevels, []);
        session.Flush("initial levels loaded");
        session.Call(FunctionNames.ServerAcknowledgePossession, new Dictionary<string, object?> { [PropertyNames.P] = session.Player.Pawn });
        session.ReportVisible((session.Raid.GameData.Map.MapPackage, true, true), (door.Cell, true, false));
        session.Flush("possession and visibility");
        session.Input(0, 30);
        foreach (double at in (double[])[100.0, 106.0, 121.0, 121.5, 122.0, 122.5, 123.0])
        {
            session.Service(at);
        }

        return door;
    }

    private static RaidGameData Create() => Create(new DoorPlacement(Cell, "PatrolCarDoor")
    {
        Class = DoorClass,
        StartAsLocked = true,
        UnlockItems = [new DoorUnlockItem(TestGameData.RubberDuck.ItemClass, 1, true)],
        ButtonPlaces = new DoorButtonPlaces(Exterior: new Vector3D(0, 0, 0), Interior: new Vector3D(0, 0, 0), Unlock: new Vector3D(0, 0, 0)),
    });

    private static RaidGameData Create(DoorPlacement door)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"ares-door-unlock-quest-{Guid.NewGuid():N}");
        try
        {
            ShippedContent.CopyTo(directory);
            TestQuests.Write(directory,
                TestQuests.Quest(QuestId, [],
                    TestQuests.Goal(UnlockGoalId, QuestActionTypes.Interact, 1, (QuestGoals.Target, ArmoredTruckTarget.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
            AresContent content = AresContent.Load(directory);
            QuestTargets targets = new SyntheticGameData().With(data => data with
            {
                QuestTargets = [new QuestTarget(ArmoredTruckTarget, ArmoredTruckAsset, QuestTargetKind.Interaction)],
                QuestClasses =
                [
                    new QuestClass(DoorClass,
                    [
                        new QuestInteraction(DoorClasses.UnlockInteractionComponent, [ArmoredTruckAsset], Limited: false),
                    ]),
                ],
            }).Build().QuestTargets;
            return SyntheticHarvester.EmptyMap(Cell, map => map with { Doors = [door] }, content, targets);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
