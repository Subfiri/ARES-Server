using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Events;
using Ares.Common.Game.Expeditions;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Two synthetic Expeditions of one event, which takes two wires for the caravan of each. Their challenge has two parts, each worth three oil, and
/// every player has the first station, no level requirement and an Expedition stash of one slot and then two.
/// </summary>
internal static class TestCaravans
{
    internal const int First = 1000;
    internal const int Second = 2000;

    // The challenge of each Expedition: to extract once, and three times.
    internal const int FirstChallenge = 600;
    private const int SecondChallenge = 700;

    private const long StashSlot = 4_000_060;

    /// <summary>The Expedition stash containers, of one slot and of two.</summary>
    internal static IReadOnlyList<long> Containers { get; } = [4_000_061, 4_000_062];

    /// <summary>Changes the synthetic content in a folder and loads it.</summary>
    /// <param name="directory">The folder.</param>
    /// <param name="state">The state of the event.</param>
    /// <param name="takes">Whether a departure takes everything there is a setting for.</param>
    /// <param name="level">The level that opens the Expeditions.</param>
    /// <param name="windows">The windows.</param>
    internal static AresContent Write(string directory, string state, bool takes = false, int level = 1, params IReadOnlyList<ExpeditionSeason> windows)
    {
        _ = SyntheticHost.Content(directory);
        QuestRewardPackage oil = TestQuests.Reward((SyntheticHost.Asset(ItemTechnicalNames.Oil), 3));
        TestProjects.Write(directory,
            [Caravan(First, FirstChallenge), Caravan(Second, SecondChallenge), TestProjects.Project(3000, TestProjects.Step(3001, TestQuests.Reward(), Wires(3002)))],
            [Challenge(FirstChallenge), Challenge(SecondChallenge)]);
        TestEvents.Write(directory, new LiveEvent("Caravans", state, [], [First, Second]));
        TestExpeditions.Write(directory, SyntheticHost.Asset(ItemTechnicalNames.Coins), level, takes, windows);

        string path = Path.Combine(directory, AresContent.StashFile);
        JsonObject stash = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        long slot = stash["definitions"]!.AsArray().Select(definition => definition!["slotConfig"]!["slotAssetId"]).First(asset => asset is not null)!.GetValue<long>();
        stash["expeditionStashSlot"] = StashSlot;
        stash["expeditionContainers"] = JsonSerializer.SerializeToNode(Containers);
        foreach (ItemDescription definition in (ItemDescription[])
                 [
                     SyntheticHost.Structure(StashSlot, new SingleItemSlot(Containers, false, 0)),
                     .. Containers.Select((container, index) => SyntheticHost.Structure(container, new ItemSlotArray(slot, index + 1))),
                 ])
        {
            stash["definitions"]!.AsArray().Add(JsonSerializer.SerializeToNode(definition, BackendJson.Options));
        }

        File.WriteAllText(path, stash.ToJsonString());

        // A second currency, which a departure leaves the player.
        path = Path.Combine(directory, AresContent.ExpeditionsFile);
        JsonObject expeditions = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        expeditions["currencies"] = new JsonArray(SyntheticHost.PassCurrencies[0]);
        File.WriteAllText(path, expeditions.ToJsonString());

        // The offer there is can be bought five times.
        path = Path.Combine(directory, AresContent.TraderOffersFile);
        JsonArray offers = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
        offers[0]!["limited"]!["maxAmount"] = 5;
        File.WriteAllText(path, offers.ToJsonString());
        return AresContent.Load(directory);

        ProjectDescription Caravan(int id, int challenge) => TestExpeditions.Caravan(id, challenge, oil, Wires(id + 10));

        static ProjectGoal Wires(int id) => TestProjects.Items(id, SyntheticHost.Asset(ItemTechnicalNames.Wires), 2);

        static QuestDescription Challenge(int id) => TestQuests.Quest(id, [], TestQuests.Group(id + 1, QuestObjectiveNodeKinds.AllOf, id + 2, id + 3),
            TestQuests.Goal(id + 2, QuestActionTypes.Extract), TestQuests.Goal(id + 3, QuestActionTypes.Extract, 3)) with
        {
            OwnerGameAssetId = 0,
            Cadence = QuestCadences.Project,
            AutoAccept = true,
        };
    }

    /// <summary>Begins an Expedition and gives its wires away, so that only the departure is left.</summary>
    /// <returns>The id of the project.</returns>
    internal static string Build(InventoryStore store, int caravan, DateTimeOffset now)
    {
        store.AddItem(ItemTechnicalNames.Wires, now, 2);
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = caravan }, now)).Project!.ProjectId;
        _ = Done(store.GiveToProject(new ProjectRequest
        {
            ProjectId = project,
            GoalAssetId = caravan + 10,
            StashOnly = true,
            ItemsToCommit = [new CommittedItem(new CommittedAsset(SyntheticHost.Asset(ItemTechnicalNames.Wires)), 2)],
        }, now));
        _ = Done(store.FinishProjectStep(new ProjectRequest { ProjectId = project, StepAssetId = caravan + 2 }, now));
        return project;
    }

    /// <summary>Sends the last step, which signs the player up.</summary>
    internal static ServiceReply SignUp(InventoryStore store, int caravan, string project, DateTimeOffset now) =>
        store.FinishProjectStep(new ProjectRequest { ProjectId = project, StepAssetId = caravan + 3 }, now);

    /// <summary>A raid the player extracted from that many times over for the challenge of an Expedition.</summary>
    internal static void Raid(InventoryStore store, int challenge, int extractions, DateTimeOffset now)
    {
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket, now: now);
        _ = store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, [])
        {
            Quests = [new QuestProgress(challenge, challenge + 2, 1), new QuestProgress(challenge, challenge + 3, extractions)],
        }, now);
    }

    private static ProjectChangeResponse Done(ServiceReply reply) => Assert.IsType<ProjectChangeResponse>(reply.Body);
}
