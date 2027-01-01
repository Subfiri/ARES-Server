using System.Net;
using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Projects;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>The projects: beginning one, giving items away, its quests in raids, and what the steps give.</summary>
public sealed class ProjectTests : IDisposable
{
    // The first project takes 10 wires and then a quest, whose step gives oil. The second waits for the first, the third is over.
    private const int First = 100;
    private const int Second = 200;
    private const int Over = 300;
    private const int Wires = 111;
    private const int Raids = 121;
    private const int Quest = 500;
    private const int Extract = 501;

    private static readonly DateTimeOffset s_now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_project_takes_items_step_by_step_and_never_more_than_it_needs()
    {
        InventoryStore store = Create(wires: 14);

        ProjectChangeResponse begun = Done(store.StartProject(new ProjectRequest { ProjectAssetId = First }, s_now));
        Assert.Equal(First, Assert.Single(begun.Changeset.Projects.CreatedProjects).ProjectAssetId);
        string project = begun.Project!.ProjectId;
        Refused("project_goals_not_met", store.FinishProjectStep(Of(project), s_now));

        ProjectChangeResponse some = Done(store.GiveToProject(Give(project, 4), s_now));
        Assert.Equal((4, ProjectStates.InProgress), Changed(Assert.Single(some.Changeset.Projects.CreatedGoals)));
        ProjectChangeResponse rest = Done(store.GiveToProject(Give(project, 9), s_now));
        Assert.Equal((10, ProjectStates.Completed), Changed(Assert.Single(rest.Changeset.Projects.UpdatedGoals)));
        Assert.Equal(4, Stash(store, ItemTechnicalNames.Wires));
        Refused("project_goal_not_open", store.GiveToProject(Give(project, 1), s_now));

        // The next step has a quest, which the player has from now on.
        ProjectChangeResponse next = Done(store.FinishProjectStep(Of(project) with { StepAssetId = 110 }, s_now));
        Assert.Equal((Quest, QuestStatuses.Accepted), (Assert.Single(next.Changeset.Quests.Created).QuestGameAssetId, next.Changeset.Quests.Created[0].QuestState));
        Assert.Contains(store.QuestsResponse().Quests, quest => quest.GameAssetId == Quest);
        Assert.Equal(begun.Project.ProjectId, Assert.Single(Reload(store.Catalog).ProjectsResponse().Projects).ProjectId);
        long revision = store.Inventory.Revision;
        _ = Done(store.FinishProjectStep(Of(project) with { StepAssetId = 110 }, s_now));
        Assert.Equal(revision, store.Inventory.Revision);
        return;

        static (long, string) Changed(ChangedProjectGoal goal) => (goal.Amount, goal.State);
    }

    [Fact]
    public void A_raid_moves_the_quest_on_and_the_last_step_finishes_the_project()
    {
        InventoryStore store = Create(wires: 10);
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = First }, s_now)).Project!.ProjectId;
        _ = Done(store.GiveToProject(Give(project, 10), s_now));
        _ = Done(store.FinishProjectStep(Of(project), s_now));

        Raid(store, 1);
        Assert.DoesNotContain(Assert.Single(store.ProjectsResponse().Projects).Goals, goal => goal.GoalAssetId == Raids);
        Raid(store, 2);
        Assert.Equal(1, Assert.Single(store.ProjectsResponse().Projects).Goals.Single(goal => goal.GoalAssetId == Raids).Amount);
        Assert.Equal(QuestStatuses.Completed, store.QuestsResponse().Quests.Single(quest => quest.GameAssetId == Quest).State);
        Refused("project_not_open", store.StartProject(new ProjectRequest { ProjectAssetId = Second }, s_now));

        ProjectChangeResponse done = Done(store.FinishProjectStep(Of(project), s_now));

        Assert.Equal(ProjectStates.Completed, done.Project!.State);
        Assert.Equal(3, Stash(store, ItemTechnicalNames.Oil));
        _ = Done(store.StartProject(new ProjectRequest { ProjectAssetId = Second }, s_now));
    }

    [Fact]
    public void Giving_for_the_next_step_finishes_the_one_before()
    {
        InventoryStore store = Create(wires: 20);
        Assert.Null(store.FinishProject(store.Catalog.Projects.All[0], s_now));
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = Second }, s_now)).Project!.ProjectId;

        _ = Done(store.GiveToProject(Give(project, 5) with { GoalAssetId = 211 }, s_now));
        Refused("project_goal_not_open", store.GiveToProject(Give(project, 5) with { GoalAssetId = 231 }, s_now));
        ProjectChangeResponse given = Done(store.GiveToProject(Give(project, 5) with { GoalAssetId = 221 }, s_now));

        Assert.Equal([211, 221], given.Project!.Goals.Select(goal => goal.GoalAssetId));
        Assert.Equal([210], store.Inventory.Projects!.Projects.Single(state => state.ProjectId == Second).Steps);
        Assert.Equal("the player has finished it already", store.FinishProject(store.Catalog.Projects.All[0], s_now));
    }

    [Fact]
    public void A_step_added_to_a_finished_project_does_not_give_its_reward_again()
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        InventoryStore store = WithSteps(1);
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = First }, s_now)).Project!.ProjectId;
        _ = Settle(store, [new QuestProgress(Quest, Extract, 1)]);
        Assert.Equal(ProjectStates.Completed, Done(store.FinishProjectStep(Of(project), s_now)).Project!.State);
        Assert.Equal(3, Stash(store, ItemTechnicalNames.Oil));

        // The first raid accepts the new step's quest, the second completes it.
        store = WithSteps(2);
        _ = Settle(store, []);
        _ = Settle(store, [new QuestProgress(Quest + 10, Extract + 10, 1)]);

        Refused("project_goals_not_met", store.FinishProjectStep(Of(project), s_now));
        Assert.Equal(3, Stash(store, ItemTechnicalNames.Oil));
        return;

        InventoryStore WithSteps(int count)
        {
            int[] steps = [.. Enumerable.Range(0, count).Select(step => step * 10)];
            TestProjects.Write(directory,
            [
                TestProjects.Project(First, [.. steps.Select(step => TestProjects.Step(110 + step, TestQuests.Reward(), TestProjects.Quests(111 + step, Quest + step)))])
                    with { Rewards = TestQuests.Reward((SyntheticHost.Asset(ItemTechnicalNames.Oil), 3)) },
            ], [.. steps.Select(step => TestProjects.Quest(Quest + step, TestQuests.Goal(Extract + step, QuestActionTypes.Extract)))]);
            return Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
        }
    }

    [Fact]
    public void A_full_stash_takes_the_reward_of_a_step_over_its_slots_once()
    {
        InventoryStore store = Create(wires: 10);
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = First }, s_now)).Project!.ProjectId;
        _ = Done(store.GiveToProject(Give(project, 10), s_now));
        _ = Done(store.FinishProjectStep(Of(project), s_now));
        Raid(store, 2);
        int slots = store.Catalog.StashCapacity(store.Inventory.Stash);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [.. Enumerable.Range(0, slots).Select(_ => Item(ItemTechnicalNames.MetalParts, 1000))] } }, store.Inventory.Revision);

        ProjectChangeResponse done = Done(store.FinishProjectStep(Of(project), s_now));

        Assert.Equal(ProjectStates.Completed, done.Project!.State);
        int held = store.Inventory.Stash.Items.Count;
        Assert.True(held > slots);
        Assert.Equal(3, Stash(store, ItemTechnicalNames.Oil));
        Refused("project_goals_not_met", store.FinishProjectStep(Of(project), s_now));
        Assert.Equal(held, Reload(store.Catalog).Inventory.Stash.Items.Count);
    }

    [Fact]
    public void What_is_not_open_or_not_owned_is_refused()
    {
        InventoryStore store = Create(wires: 3);
        foreach (int id in new[] { Second, Over, 7 })
        {
            Refused("project_not_open", store.StartProject(new ProjectRequest { ProjectAssetId = id }, s_now));
        }

        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = First }, s_now)).Project!.ProjectId;
        Refused("cost_not_met", store.GiveToProject(Give(project, 4), s_now));
        Refused("cost_not_met", store.GiveToProject(Give(project, 1) with { ItemsToCommit = [new CommittedItem(new CommittedAsset(SyntheticHost.Asset(ItemTechnicalNames.Oil)), 1)] }, s_now));
        Refused("project_goal_not_open", store.GiveToProject(Give(project, 1) with { GoalAssetId = Raids }, s_now));
        _ = Done(store.GiveToProject(Give(project, 1) with { ItemsToCommit = [new CommittedItem(new CommittedStack(store.Inventory.Stash.Items[0].InstanceId), 3)] }, s_now));
        Assert.Equal(0, Stash(store, ItemTechnicalNames.Wires));

        IReadOnlyList<OwnedItem> full = [.. Enumerable.Range(0, store.Catalog.StashCapacity(store.Inventory.Stash)).Select(_ => Item(ItemTechnicalNames.MetalParts, 1000))];
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = full } }, store.Inventory.Revision);
        Assert.Null(store.FinishProject(store.Catalog.Projects.All[0], s_now));
        Assert.Equal(3, Stash(store, ItemTechnicalNames.Oil));

        _ = store.Reserve(Guid.NewGuid().ToString("D"));
        Refused("inventory_reserved_for_raid", store.FinishProjectStep(Of(project), s_now));
    }

    [RealDataFact]
    public async Task The_menu_begins_a_project_and_reads_its_words()
    {
        await using HostHarness host = new();
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        ProjectDefinition retreat = host.Catalog.Projects.All[1];
        JsonElement defined = (await HostHarness.Json(await host.Get(ProgressionPaths.GameData, bearer))).GetProperty("projects").GetProperty("projects");
        Assert.Equal(host.Catalog.Projects.All.Select(project => project.Id), defined.EnumerateArray().Select(project => project.GetProperty("id").GetInt32()));
        JsonElement words = (await HostHarness.Json(await host.Post(PlatformPaths.Localizations, new LocalizationRequest("pt-BR"), bearer))).GetProperty("entries");
        Assert.Equal("Retiro Protegido", words.EnumerateArray().Single(word => word.GetProperty("key").GetString() == retreat.Description.Title).GetProperty("value").GetString());

        JsonElement begun = await HostHarness.Json(await host.Post(ProgressionPaths.StartProject, new { projectAssetId = retreat.Id }, bearer));
        Assert.Equal(1, begun.GetProperty("changeset").GetProperty("quests").GetProperty("created").GetArrayLength());
        JsonElement mine = (await HostHarness.Json(await host.Post(ProgressionPaths.Projects, new { }, bearer))).GetProperty("projects");
        Assert.Equal(begun.GetProperty("project").GetProperty("projectId").GetString(), mine[0].GetProperty("projectId").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Post(ProgressionPaths.CompleteProjectStep, new { projectId = mine[0].GetProperty("projectId").GetString() }, bearer)).StatusCode);
    }

    [RealDataFact]
    public void Every_reward_of_the_shipped_projects_can_be_given()
    {
        InventoryStore store = Reload(TestCatalog.Real);
        InventoryCatalog catalog = store.Catalog;
        List<OwnedItem> got = [];

        // Each by its own calls, with the items it asks for in the stash and its quests done in raids.
        DateTimeOffset open = DateTimeOffset.FromUnixTimeSeconds(catalog.Projects.All.Max(project => project.Description.StartDate) + 1);
        foreach (ProjectDefinition project in catalog.Projects.All)
        {
            string id = Done(store.StartProject(new ProjectRequest { ProjectAssetId = project.Id }, open)).Project!.ProjectId;
            foreach (ProjectStep step in project.Steps)
            {
                foreach (ProjectGoal goal in step.Goals.Where(goal => goal.GoalType == ProjectGoalTypes.ContributeItems))
                {
                    for (int item = 0; item < goal.Amount; item++)
                    {
                        store.AddItem(catalog.TechnicalName(goal.TargetIds[0]), open);
                    }

                    _ = Done(store.GiveToProject(new ProjectRequest { ProjectId = id, GoalAssetId = goal.Id, StashOnly = true, ItemsToCommit = [new CommittedItem(new CommittedAsset(goal.TargetIds[0]), goal.Amount)] }, open));
                    Empty();
                }

                foreach (QuestDefinition quest in step.Goals.Where(goal => goal.GoalType == ProjectGoalTypes.CompleteQuests).SelectMany(goal => goal.TargetIds).Select(quest => catalog.ProjectBook.Quest((int)quest)!))
                {
                    Settle(store, [.. quest.Goals.Values.Where(goal => goal.Action is not null).Select(goal => new QuestProgress(quest.Id, goal.Id, goal.Action!.Amount))]);
                }

                _ = Done(store.FinishProjectStep(new ProjectRequest { ProjectId = id, StepAssetId = step.Id }, open));
                Empty();
            }
        }

        Assert.All(store.ProjectsResponse().Projects, project => Assert.Equal(ProjectStates.Completed, project.State));
        HashSet<long> had = [.. got.Select(item => catalog.AssetId(item.Type)), .. store.Inventory.Unlocks, .. store.Inventory.Cosmetics!.Owned, .. store.Inventory.Wallet.Select(item => catalog.AssetId(item.Type))];
        long[] promised = [.. catalog.Projects.All.SelectMany(project => project.Rewards).SelectMany(package => package.RewardedItems ?? []).Select(reward => reward.GameAssetId).Distinct()];
        Assert.Equal(5, got.Count(item => item.Skin is not null));
        Assert.DoesNotContain(promised, asset => !had.Contains(asset) && !catalog.IsSkin(asset));
        Assert.DoesNotContain(store.Inventory.Unlocks, asset => store.Snapshot.Items.All(item => item.GameAssetId != asset));
        return;

        void Empty()
        {
            got.AddRange(store.Inventory.Stash.Items);
            store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);
        }
    }

    [Fact]
    public void Project_without_remaining_steps_completes_on_layout_refresh_and_console_finish()
    {
        InventoryStore store = Create(20);
        string projectId = Done(store.StartProject(new ProjectRequest { ProjectAssetId = First }, s_now)).Project!.ProjectId;
        _ = Done(store.GiveToProject(Give(projectId, 10), s_now));
        _ = Done(store.FinishProjectStep(new ProjectRequest { ProjectId = projectId, StepAssetId = 110 }, s_now));

        // Remove the remaining step (120) from content and give the project a final reward.
        string directory = Path.Combine(_database.Directory, "content");
        long oil = SyntheticHost.Asset(ItemTechnicalNames.Oil);
        TestProjects.Write(directory,
        [
            TestProjects.Project(First, TestProjects.Step(110, TestQuests.Reward(), TestProjects.Items(Wires, SyntheticHost.Asset(ItemTechnicalNames.Wires), 10)))
                with { Rewards = TestQuests.Reward((oil, 2)) },
        ], []);
        InventoryCatalog trimmed = SyntheticHost.CatalogOf(AresContent.Load(directory));

        // Console FinishProject must not throw when no steps remain.
        InventoryStore consoleStore = Reload(trimmed);
        Assert.Null(consoleStore.FinishProject(trimmed.Projects.All.Single(), s_now));
        Assert.Equal(ProjectStates.Completed, Assert.Single(consoleStore.ProjectsResponse().Projects).State);
        Assert.Equal(2, Stash(consoleStore, ItemTechnicalNames.Oil));

        // Reloading layout completes the project once and does not duplicate the reward.
        InventoryStore refreshed = Reload(trimmed);
        refreshed.InitializeLayout(s_now);
        Assert.Equal(ProjectStates.Completed, Assert.Single(refreshed.ProjectsResponse().Projects).State);
        Assert.Equal(2, Stash(refreshed, ItemTechnicalNames.Oil));
    }

    private static ProjectRequest Of(string project) => new() { ProjectId = project };

    private static ProjectRequest Give(string project, long wires) => new()
    {
        ProjectId = project,
        GoalAssetId = Wires,
        StashOnly = true,
        ItemsToCommit = [new CommittedItem(new CommittedAsset(SyntheticHost.Asset(ItemTechnicalNames.Wires)), wires)],
    };

    private static ProjectChangeResponse Done(ServiceReply reply) => Assert.IsType<ProjectChangeResponse>(reply.Body);

    private static void Refused(string error, ServiceReply reply) => Assert.Equal(error, Assert.IsType<ErrorResponse>(reply.Body).Error);

    private static long Stash(InventoryStore store, string type) => store.Inventory.Stash.Items.Where(item => item.Type == type).Sum(item => item.Quantity);

    private static OwnedItem Item(string type, long quantity) =>
        new(Guid.NewGuid().ToString("D"), type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    // A raid that got the quest this far; the player has it with them.
    private static void Raid(InventoryStore store, int amount) => Assert.Contains(Settle(store, [new QuestProgress(Quest, Extract, amount)]).Quests, quest => quest.QuestId == Quest);

    private static PlayerLoadout Settle(InventoryStore store, IReadOnlyList<QuestProgress> progress)
    {
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);
        _ = store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []) { Quests = progress }, s_now);
        return loadout;
    }

    private InventoryStore Create(long wires)
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        long asset = SyntheticHost.Asset(ItemTechnicalNames.Wires);
        TestProjects.Write(directory,
        [
            TestProjects.Project(First, TestProjects.Step(110, TestQuests.Reward(), TestProjects.Items(Wires, asset, 10)),
                TestProjects.Step(120, TestQuests.Reward((SyntheticHost.Asset(ItemTechnicalNames.Oil), 3)), TestProjects.Quests(Raids, Quest))),
            TestProjects.Project(Second, Take(210), Take(220), Take(230)) with { Requirements = new ItemUpgradeRequirements([], [new ProjectRequirement(First)]) },
            TestProjects.Project(Over, Take(310)) with { EndDate = 1 },
        ], [TestProjects.Quest(Quest, TestQuests.Goal(Extract, QuestActionTypes.Extract, 2))]);
        InventoryStore store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [Item(ItemTechnicalNames.Wires, wires)] } }, store.Inventory.Revision);
        return store;

        ProjectStep Take(int step) => TestProjects.Step(step, TestQuests.Reward(), TestProjects.Items(step + 1, asset, 5));
    }

    private InventoryStore Reload(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
