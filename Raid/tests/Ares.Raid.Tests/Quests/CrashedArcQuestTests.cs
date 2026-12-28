using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.Tests.World;
using Ares.Raid.World;
using Ares.Raid.World.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.Quests;

/// <summary>Quest-only interactions on crashed ARC Couriers and Probes for Apollo — To The Skies.</summary>
public sealed class CrashedArcQuestTests
{
    private const string Cell = "/Game/Synthetic/Cells/CrashedArcQuests";
    private const string ProbeQuestAsset = "DA_InteractionQuest_Skybucket_ScanCrashedARC_Probe";
    private const string CourierQuestAsset = "DA_InteractionQuest_Skybucket_ScanCrashedARC_Courier";
    private const string ScanComponent = "ScanFlightData";
    private const string AnimationAsset = "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_InteractionAnimation_Quest_Sample";

    private const int QuestId = 214188785;
    private const int ProbeGoalId = 302501732;
    private const int CourierGoalId = 630628537;
    private const long ProbeTargetId = 1458132863;
    private const long CourierTargetId = -1706680108;

    private const int CourierWreck = 0;
    private const int ProbeWreck = 1;
    private const long Stranger = 50;

    private static readonly BunkerInteraction s_scan = new(StandardInteractionType.Hold, 3, 0.5, AnimationAsset);
    private static readonly Lazy<RaidGameData> s_raid = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void Probe_and_courier_scans_are_offered_only_to_players_with_open_goals_and_require_full_hold()
    {
        ScriptedRaiders raid = Raid(out ScriptedPlayer player, out ScriptedPlayer stranger);
        ulong probeScan = ScanId(player, ProbeTargetId);
        ulong courierScan = ScanId(player, CourierTargetId);

        // Move both players near both wrecks so both clients spawn them.
        At(raid, player, CourierWreck);
        At(raid, stranger, CourierWreck);
        At(raid, player, ProbeWreck);
        At(raid, stranger, ProbeWreck);

        Assert.Equal([courierScan, probeScan], [.. Offered(player).Order()]);
        Assert.Empty(Offered(stranger));

        // Player without the quest cannot trigger the scan.
        raid.Press(stranger, probeScan);
        raid.Run(4);
        Assert.Equal((0, 0), player.Member.Quests.Amount(ProbeGoalId));

        // Interrupting before 3s does not count progress.
        raid.Press(player, probeScan);
        raid.Run(1);
        raid.Move(player);
        raid.Run(3);
        Assert.Equal((0, 0), player.Member.Quests.Amount(ProbeGoalId));

        // Completing the full 3s hold on the Probe counts goal 302501732.
        At(raid, player, ProbeWreck);
        raid.Press(player, probeScan);
        raid.Run(2);
        Assert.Equal((0, 0), player.Member.Quests.Amount(ProbeGoalId));
        raid.Run(2);
        Assert.Equal((1, 1), player.Member.Quests.Amount(ProbeGoalId));
        Assert.Equal([courierScan], Offered(player));

        // Completing the full 3s hold on the Courier counts goal 630628537.
        At(raid, player, CourierWreck);
        raid.Press(player, courierScan);
        raid.Run(2);
        Assert.Equal((0, 0), player.Member.Quests.Amount(CourierGoalId));
        raid.Run(2);
        Assert.Equal((1, 1), player.Member.Quests.Amount(CourierGoalId));
        Assert.Empty(Offered(player));
    }

    private static ScriptedRaiders Raid(out ScriptedPlayer player, out ScriptedPlayer stranger)
    {
        Assert.SkipWhen(RealGameData.Require().CrashedArcs.Count == 0, "the game data is older than the crashed ARCs");
        RaidGameData data = s_raid.Value;
        PlayerLoadout loadout = InventoryTests.StandardLoadout() with { Quests = [new AcceptedQuest(QuestId, [])] };
        player = new ScriptedPlayer(loadout: loadout, gameData: data) { Member = { Vanished = true } };
        ScriptedRaiders raid = new(player);
        stranger = raid.Join(Stranger);
        stranger.Member.Vanished = true;
        return raid;
    }

    private static RaidGameData Create()
    {
        string courierClass = ClassOf(CrashedArcClasses.Courier);
        string probeClass = ClassOf(CrashedArcClasses.Probe);
        QuestTargets targets = new SyntheticGameData().With(content => content with
        {
            QuestTargets =
            [
                new QuestTarget(ProbeTargetId, ProbeQuestAsset, QuestTargetKind.Interaction),
                new QuestTarget(CourierTargetId, CourierQuestAsset, QuestTargetKind.Interaction),
            ],
            QuestClasses =
            [
                new QuestClass(probeClass, [new QuestInteraction(ScanComponent, [ProbeQuestAsset], Limited: true, Interaction: s_scan)]),
                new QuestClass(courierClass, [new QuestInteraction(ScanComponent, [CourierQuestAsset], Limited: true, Interaction: s_scan)]),
            ],
        }).Build().QuestTargets;

        string directory = Path.Combine(Path.GetTempPath(), "ares-crashed-quests-" + Guid.NewGuid().ToString("N"));
        try
        {
            ShippedContent.CopyTo(directory);
            TestQuests.Write(directory,
                TestQuests.Quest(QuestId, [],
                    TestQuests.Group(485522059, QuestObjectiveNodeKinds.AllOf, ProbeGoalId, CourierGoalId),
                    TestQuests.Goal(ProbeGoalId, QuestActionTypes.Interact, 1, (QuestGoals.Target, ProbeTargetId.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                    TestQuests.Goal(CourierGoalId, QuestActionTypes.Interact, 1, (QuestGoals.Target, CourierTargetId.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
            AresContent content = AresContent.Load(directory);
            return SyntheticHarvester.EmptyMap(Cell, map => map with
            {
                CrashedArcSpawners = [Spawner(CrashedArcClasses.Courier, 500), Spawner(CrashedArcClasses.Probe, 1200)],
            }, content, targets);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string ClassOf(string package) =>
        Assert.Single(RealGameData.Data.CrashedArcs.Keys, type => type.StartsWith($"{package}.", StringComparison.Ordinal));

    private static DynamicLootSpawner Spawner(string package, double x)
    {
        Vector3D start = SyntheticHarvester.Start;
        return new DynamicLootSpawner(Cell, $"Spawner_{x}", null, [new DynamicLootClass(ClassOf(package), 1)],
            [new DynamicLootPoint(start with { X = start.X + x }, new Rotator(0, 0, 0), 1)],
            null, RandomRotation: false, RunsAtStart: true);
    }

    private static void At(ScriptedRaiders raid, ScriptedPlayer player, int wreck)
    {
        raid.StandAt(player, player.Raid.CrashedArcs!.States.Design(wreck).Breach!.Location);
        raid.Run(1);
    }

    private static ulong ScanId(ScriptedPlayer player, long target) => player.Raid.CrashedArcCatalog!.QuestUsesFor(target).Single().Id;

    private static IReadOnlyList<ulong> Offered(ScriptedPlayer player) => ((IPlayerChannelsContext)player.Channels).Access.ForQuests;
}
