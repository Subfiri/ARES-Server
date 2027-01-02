using System.Globalization;
using System.Net;
using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Events;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

/// <summary>The live events: what is open while one is on, what stays while it is off, and switching it.</summary>
public sealed class EventTests : IDisposable
{
    // The event has the first pass and the project. The project takes 10 wires, then asks for a quest.
    private const string Name = "Winter Party";
    private const long EventPass = 1000;
    private const long OtherPass = 2000;
    private const int Project = 100;
    private const int Wires = 111;
    private const int Quest = 500;
    private const int Extract = 501;

    private static readonly DateTimeOffset s_now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_pass_goes_with_its_event_and_comes_back_as_it_was()
    {
        InventoryStore store = Create();
        Give(store, SyntheticHost.PassCurrencies[2], 150);
        Assert.Equal([(EventPass, true, 1), (OtherPass, false, 0)], States(store.ClaimRewardPass(s_now)));

        Switch(store, LiveEventStates.Off);
        Give(store, SyntheticHost.PassCurrencies[2], 100);

        Assert.Equal([(OtherPass, true, 1)], States(store.ClaimRewardPass(s_now)));
        Assert.Equal("battlepass_not_open", Assert.IsType<ErrorResponse>(store.ChooseRewardPass(EventPass, s_now).Body).Error);

        Switch(store, LiveEventStates.On);

        Assert.Equal([(EventPass, false, 1), (OtherPass, true, 1)], States(store.ClaimRewardPass(s_now)));
        Assert.Equal(50, store.Inventory.Wallet.Where(item => item.Type == SyntheticHost.PassCurrencies[0]).Sum(item => item.Quantity));
    }

    [Fact]
    public void A_project_waits_with_its_items_and_quests_while_its_event_is_off()
    {
        InventoryStore store = Create();
        Give(store, ItemTechnicalNames.Wires, 20);
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = Project }, s_now)).Project!.ProjectId;
        ProjectRequest four = Request(project, 4);
        _ = Done(store.GiveToProject(four, s_now));

        Switch(store, LiveEventStates.Off);
        Assert.Equal("project_not_open", Assert.IsType<ErrorResponse>(store.GiveToProject(four, s_now).Body).Error);

        Switch(store, LiveEventStates.On);
        Assert.Equal(10, Done(store.GiveToProject(Request(project, 6), s_now)).Project!.Goals.Single().Amount);
        _ = Done(store.FinishProjectStep(new ProjectRequest { ProjectId = project }, s_now));
        Assert.True(HasQuest(store));

        // A raid that began before the event ended still counts. The next one goes without the quest.
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket, now: s_now);
        Assert.Contains(loadout.Quests, quest => quest.QuestId == Quest);
        Switch(store, LiveEventStates.Off);
        Assert.False(HasQuest(store));
        _ = store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []) { Quests = [new QuestProgress(Quest, Extract, 1)] }, s_now);
        Assert.Equal(1, store.Inventory.Projects!.Quests.Single().Goals.Single().Amount);
        Assert.DoesNotContain(store.Reserve(Guid.NewGuid().ToString("D"), now: s_now).Quests, quest => quest.QuestId == Quest);

        Switch(store, LiveEventStates.On);
        Assert.True(HasQuest(store));
        return;

        static bool HasQuest(InventoryStore store) => store.QuestsResponse(s_now).Quests.Any(quest => quest.GameAssetId == Quest);
    }

    [Fact]
    public void The_dates_of_an_event_count_for_all_that_belongs_to_it()
    {
        long now = s_now.ToUnixTimeSeconds();
        InventoryStore store = Create(live => live with { StartAt = now, EndAt = now + 10 });

        Assert.Equal([OtherPass], Open(-1));
        Assert.Equal([EventPass, OtherPass], Open(0));
        Assert.Equal([OtherPass], Open(10));
        _ = Assert.IsType<ErrorResponse>(store.StartProject(new ProjectRequest { ProjectAssetId = Project }, s_now.AddSeconds(10)).Body);
        _ = Done(store.StartProject(new ProjectRequest { ProjectAssetId = Project }, s_now));

        // The client gets the same dates.
        GameDataResponse served = store.GameData(s_now);
        Assert.Equal((now, now + 10), (served.Projects.Projects[0].StartDate, served.Projects.Projects[0].EndDate));
        BattlePassDescription pass = served.BattlePasses.BattlePasses[0];
        Assert.Equal((now, now + 10), (pass.StartAt, pass.EndAt));
        return;

        IEnumerable<long> Open(int seconds) => store.RewardPasses(s_now.AddSeconds(seconds)).BattlePassStates.Select(state => state.BattlePassId);
    }

    [Fact]
    public void A_switch_changes_the_definitions_and_outlives_a_restart()
    {
        InventoryCatalog catalog = Create().Catalog;
        string before = catalog.DefinitionHash(s_now);
        LiveEvent live = catalog.Events.All[0];

        catalog.Events.Switch(live, LiveEventStates.Off);

        Assert.NotEqual(before, catalog.DefinitionHash(s_now));
        Assert.True(catalog.GameData(s_now).Projects.Projects[0].EndDate < s_now.ToUnixTimeSeconds());
        InventoryCatalog restarted = Load();
        Assert.Equal(new EventSwitch(LiveEventStates.Off), restarted.Events.State(live));

        // Back in the state of the content, the content decides again.
        restarted.Events.Switch(live, LiveEventStates.Dates);
        Assert.Equal(before, restarted.DefinitionHash(s_now));
        Assert.Empty(_database.Store.ReadEventStates());
    }

    [Fact]
    public void An_event_that_is_on_by_hand_moves_its_end_on_once_a_day_and_never_closes()
    {
        InventoryStore store = Create(live => live with { EndAt = 10 });
        Switch(store, LiveEventStates.On);
        DateTimeOffset midnight = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        string today = store.DefinitionHash(midnight.AddDays(-1));

        Assert.Equal(today, store.DefinitionHash(midnight.AddSeconds(-1)));
        Assert.NotEqual(today, store.DefinitionHash(midnight));
        Assert.Equal(midnight.AddDays(31).ToUnixTimeSeconds(), store.GameData(midnight).Projects.Projects[0].EndDate);
        Assert.Equal(midnight.AddDays(31).ToUnixTimeSeconds(), store.GameData(midnight).BattlePasses.BattlePasses[0].EndAt);

        // A game that was open over midnight, or for months, goes on with both.
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = Project }, midnight.AddSeconds(-1))).Project!.ProjectId;
        Give(store, ItemTechnicalNames.Wires, 10);
        _ = Done(store.GiveToProject(Request(project, 4), midnight));
        _ = Done(store.GiveToProject(Request(project, 6), midnight.AddDays(100)));
        Assert.Contains(store.RewardPasses(midnight.AddDays(100)).BattlePassStates, state => state.BattlePassId == EventPass);
    }

    [Fact]
    public void An_event_that_is_on_for_some_days_ends_by_itself_and_stays_off()
    {
        // By its dates it would be open again two days after the end.
        long end = LiveEvent.EndAfter(2, s_now.ToUnixTimeSeconds());
        InventoryStore store = Create(live => live with { StartAt = end + (2 * 86_400), EndAt = end + (9 * 86_400) });
        LiveEvent live = store.Catalog.Events.All[0];
        store.Catalog.Events.Switch(live, LiveEventStates.On, end);
        string hash = store.DefinitionHash(s_now);
        string project = Done(store.StartProject(new ProjectRequest { ProjectAssetId = Project }, s_now)).Project!.ProjectId;
        Give(store, ItemTechnicalNames.Wires, 10);
        _ = Done(store.GiveToProject(Request(project, 10), s_now));
        _ = Done(store.FinishProjectStep(new ProjectRequest { ProjectId = project }, s_now));

        // A raid that goes on over the end counts.
        DateTimeOffset last = DateTimeOffset.FromUnixTimeSeconds(end - 1);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket, now: last);
        _ = store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []) { Quests = [new QuestProgress(Quest, Extract, 1)] }, last.AddMinutes(20));
        Assert.Equal(1, store.Inventory.Projects!.Quests.Single().Goals.Single().Amount);

        Assert.Equal(end, store.GameData(last).Projects.Projects[0].EndDate);
        Assert.Contains(store.RewardPasses(last).BattlePassStates, state => state.BattlePassId == EventPass);
        InventoryCatalog restarted = Load();
        Assert.Equal(new EventSwitch(LiveEventStates.On, end), restarted.Events.State(live));
        Assert.Equal(hash, restarted.DefinitionHash(s_now));
        foreach (int days in new[] { 0, 3, 400 })
        {
            Assert.DoesNotContain(store.RewardPasses(last.AddSeconds(1).AddDays(days)).BattlePassStates, state => state.BattlePassId == EventPass);
        }

        store.Catalog.Events.Switch(live, LiveEventStates.Dates);
        Assert.Contains(store.RewardPasses(last.AddDays(3)).BattlePassStates, state => state.BattlePassId == EventPass);
    }

    [Fact]
    public void A_switch_kept_without_an_end_is_still_read()
    {
        LiveEvent live = Create().Catalog.Events.All[0];
        using MongoClient client = new(TestDatabase.ConnectionUri);
        client.GetDatabase(_database.Name).GetCollection<BsonDocument>("events").InsertOne(new BsonDocument { ["_id"] = Name, ["state"] = LiveEventStates.On }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new EventSwitch(LiveEventStates.On), Load().Events.State(live));
    }

    [Fact]
    public void The_console_shows_and_switches_events()
    {
        InventoryCatalog catalog = Create(live => live with { StartAt = 1_796_724_000, EndAt = 1_798_416_000 }).Catalog;
        JsonEventLog log = new(TextWriter.Null);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        using HostConsole console = new("json", TextWriter.Null);
        using PlayerRegistry players = new(_database.Store, accounts, catalog, new RaidScenarios([]), null, log, TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));

        Assert.Equal($"{Name}: by its dates", Run("event list")[0]);
        Assert.Equal([$"{Name}: on for good, switched from the console", $"  Reward Pass Pass {EventPass}: open, always with 30 days left", $"  Project Project {Project}: open, always with 30 days left", "Players see the change after restarting the game."],
            Run("event on winter party"));
        Assert.Equal($"  Project Project {Project}: closed", Run($"event off {Name}")[2]);
        Assert.Equal(new EventSwitch(LiveEventStates.Off), catalog.Events.State(catalog.Events.All[0]));
        Assert.Equal($"{Name}: by its dates", Run($"event dates {Name}")[0]);
        string until = DateTimeOffset.FromUnixTimeSeconds(LiveEvent.EndAfter(3, DateTimeOffset.UtcNow.ToUnixTimeSeconds())).ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        Assert.Equal([$"{Name}: on until {until}, switched from the console", $"  Reward Pass Pass {EventPass}: open until {until}"], Run($"event on {Name} 3").Take(2));
        Assert.All(["0", "-2", "36501"], days => Assert.StartsWith("An event can be on for 1 to 36500 days", Assert.Single(Run($"event on {Name} {days}")), StringComparison.Ordinal));
        Assert.StartsWith($"{Name}: on until", Run("event list")[0], StringComparison.Ordinal);
        catalog.Events.Switch(catalog.Events.All[0], LiveEventStates.On, 1_798_416_000);
        Assert.Equal($"{Name}: off since 2026-12-28 00:00 UTC, switched from the console", Run("event list")[0]);
        Assert.Equal([$"No event {Name} 3. event list shows them."], Run($"event off {Name} 3"));
        Assert.Equal(["No event Summer Party. event list shows them."], Run("event off Summer Party"));
        Assert.StartsWith("Use event list", Assert.Single(Run("event on")), StringComparison.Ordinal);
        return;

        IReadOnlyList<string> Run(string line) => console.RunRemoteAsync(line, () => { }, CancellationToken.None).Result.Reply.Lines;
    }

    [Fact]
    public void The_console_shows_an_end_beyond_the_last_year()
    {
        InventoryCatalog catalog = Create(live => live with { EndAt = long.MaxValue }).Catalog;
        JsonEventLog log = new(TextWriter.Null);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        using HostConsole console = new("json", TextWriter.Null);
        using PlayerRegistry players = new(_database.Store, accounts, catalog, new RaidScenarios([]), null, log, TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));

        Assert.Equal($"  Reward Pass Pass {EventPass}: open until 9999-12-31 23:59 UTC", Run("event list")[1]);
        return;

        IReadOnlyList<string> Run(string line) => console.RunRemoteAsync(line, () => { }, CancellationToken.None).Result.Reply.Lines;
    }

    [RealDataFact]
    public async Task Flickering_Flames_opens_by_hand_with_its_pass_and_projects()
    {
        await using HostHarness host = new();
        await host.InitializeAsync();
        LiveEvent flames = host.Catalog.Events.All.Single(live => live.Name == "Flickering Flames");
        long pass = Assert.Single(flames.RewardPasses);

        host.Catalog.Events.Switch(flames, LiveEventStates.On);
        await host.RestartAsync();
        string bearer = await host.SignIn();

        Assert.True(await Open(host, bearer, pass));
        Assert.Equal(HttpStatusCode.OK, (await host.Post(ProgressionPaths.StartProject, new { projectAssetId = flames.Projects[0] }, bearer)).StatusCode);
        JsonElement defined = (await HostHarness.Json(await host.Get(ProgressionPaths.GameData, bearer))).GetProperty("projects").GetProperty("projects");
        Assert.All(defined.EnumerateArray().Where(project => flames.Projects.Contains(project.GetProperty("id").GetInt32())), project =>
        {
            Assert.Equal(ProjectTypes.Seasonal, project.GetProperty("projectType").GetString());
            Assert.InRange(project.GetProperty("endDate").GetInt64() - DateTimeOffset.UtcNow.ToUnixTimeSeconds(), (30 * 86_400) - 60, 31 * 86_400);
        });

        host.Catalog.Events.Switch(host.Catalog.Events.All[0], LiveEventStates.Off);
        Assert.False(await Open(host, bearer, pass));
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Post(ProgressionPaths.StartProject, new { projectAssetId = flames.Projects[0] }, bearer)).StatusCode);
        return;

        static async Task<bool> Open(HostHarness host, string bearer, long pass) => (await HostHarness.Json(await host.Get(ProgressionPaths.BattlePasses, bearer)))
            .GetProperty("battlePassStates").EnumerateArray().Any(state => state.GetProperty("battlePassId").GetInt64() == pass);
    }

    private static IEnumerable<(long Pass, bool Active, int Claimed)> States(BattlePassReconcileResponse response) =>
        response.BattlePassStates.Select(state => (state.BattlePassId, state.IsActive, state.ClaimedEntries.Count));

    private static ProjectChangeResponse Done(ServiceReply reply) => Assert.IsType<ProjectChangeResponse>(reply.Body);

    private static void Give(InventoryStore store, string item, long amount) => store.AddItem(item, s_now, amount);

    private static void Switch(InventoryStore store, string state) => store.Catalog.Events.Switch(store.Catalog.Events.All[0], state);

    private static ProjectRequest Request(string project, long wires) => new()
    {
        ProjectId = project,
        GoalAssetId = Wires,
        StashOnly = true,
        ItemsToCommit = [new CommittedItem(new CommittedAsset(SyntheticHost.Asset(ItemTechnicalNames.Wires)), wires)],
    };

    private InventoryStore Create(Func<LiveEvent, LiveEvent>? change = null)
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        RewardItem oil = new(SyntheticHost.Asset(ItemTechnicalNames.Oil));
        TestRewardPasses.Write(directory, SyntheticHost.PassCurrencies[2], TestRewardPasses.Pass(EventPass, SyntheticHost.PassCurrencies[0], oil, oil),
            TestRewardPasses.Pass(OtherPass, SyntheticHost.PassCurrencies[1], oil, oil));
        TestProjects.Write(directory,
        [
            TestProjects.Project(Project, TestProjects.Step(110, TestQuests.Reward(), TestProjects.Items(Wires, SyntheticHost.Asset(ItemTechnicalNames.Wires), 10)),
                TestProjects.Step(120, TestQuests.Reward(), TestProjects.Quests(121, Quest))),
        ], [TestProjects.Quest(Quest, TestQuests.Goal(Extract, QuestActionTypes.Extract, 2))]);
        LiveEvent live = new(Name, LiveEventStates.Dates, [EventPass], [Project]);
        TestEvents.Write(directory, change?.Invoke(live) ?? live);
        InventoryStore store = new(_database.Store, TestDatabase.UserId, Load());
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private InventoryCatalog Load()
    {
        InventoryCatalog catalog = SyntheticHost.CatalogOf(AresContent.Load(Path.Combine(_database.Directory, "content")));
        catalog.Events.Load(_database.Store);
        return catalog;
    }
}
