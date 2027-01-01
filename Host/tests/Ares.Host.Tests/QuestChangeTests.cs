using System.Globalization;
using System.Net;
using System.Text.Json;
using Ares.Common.Game.Content;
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
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.World;

namespace Ares.Host.Tests;

/// <summary>Accepting and completing quests, from the menu and from the operator console.</summary>
public sealed class QuestChangeTests : IDisposable
{
    private const int First = 1;
    private const int Second = 2;
    private const int PingGoal = 11;
    private const int DeliverGoal = 12;
    private const int OptionalGoal = 13;

    private static readonly DateTimeOffset s_now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Accepting_an_open_quest_gives_its_items_once()
    {
        InventoryStore store = Create();
        string instance = Instance(store, First);

        Changeset changes = Changes(store.AcceptQuest(instance, s_now));

        UpdatedQuest updated = Assert.Single(changes.Quests.Updated);
        Assert.Equal((instance, QuestStatuses.Accepted), (updated.QuestInstanceId, updated.QuestState));
        Assert.Empty(changes.Quests.Created);
        Assert.NotEmpty(changes.Items.Created);
        Assert.Equal(1, Stored(store, ItemTechnicalNames.RubberDuck));

        Changeset repeated = Changes(store.AcceptQuest(instance, s_now));
        Assert.Equal(QuestStatuses.Accepted, Assert.Single(repeated.Quests.Updated).QuestState);
        Assert.Empty(repeated.Items.Created);
        Assert.Equal(1, Stored(Reload(store.Catalog), ItemTechnicalNames.RubberDuck));
    }

    [Fact]
    public void Completing_a_quest_takes_its_items_gives_its_reward_and_opens_the_next()
    {
        InventoryStore store = Create(pings: 3, metal: 7);
        string instance = Instance(store, First);
        long experience = store.Inventory.Experience;

        Changeset changes = Changes(store.CompleteQuest(instance, s_now));

        Assert.Equal(QuestStatuses.Completed, Assert.Single(changes.Quests.Updated).QuestState);
        CreatedQuest opened = Assert.Single(changes.Quests.Created);
        Assert.Equal((Second, QuestStatuses.Awaiting), (opened.QuestGameAssetId, opened.QuestState));
        Assert.Equal(new ChangedQuestObjective(instance, 5, DeliverGoal), Assert.Single(changes.Quests.CreatedObjectives));
        Assert.Equal((2, 4, 0), (Stored(store, ItemTechnicalNames.MetalParts), Stored(store, ItemTechnicalNames.Wires), Stored(store, ItemTechnicalNames.RubberDuck)));
        Assert.Equal(experience + 100, store.Inventory.Experience);

        // Again, as a client does that missed the answer.
        Assert.Empty(Changes(store.CompleteQuest(instance, s_now)).Items.Created);
        InventoryStore reloaded = Reload(store.Catalog);
        Assert.Equal((2, 4), (Stored(reloaded, ItemTechnicalNames.MetalParts), Stored(reloaded, ItemTechnicalNames.Wires)));
        Assert.Equal([QuestStatuses.Completed, QuestStatuses.Awaiting], reloaded.QuestsResponse().Quests.Select(quest => quest.State));
    }

    [Fact]
    public void Progress_saved_for_a_goal_that_is_now_about_owned_items_does_not_get_in_the_way()
    {
        InventoryStore store = Create(pings: 3, metal: 7);
        PlayerQuestState saved = Assert.Single(store.Inventory.Quests);
        store.Import(store.Inventory with { Quests = [saved with { Goals = [.. saved.Goals, new QuestGoalAmount(DeliverGoal, 1)] }] }, store.Inventory.Revision);
        string instance = Instance(store, First);

        _ = Changes(store.CompleteQuest(instance, s_now));

        _ = Changes(store.CompleteQuest(instance, s_now));
        Assert.Equal(5, Assert.Single(store.QuestsResponse().Quests[0].Objectives, goal => goal.GameAssetId == DeliverGoal).Amount);
    }

    [Fact]
    public void An_inventory_with_a_quest_twice_is_refused()
    {
        InventoryStore store = Create(pings: 1, metal: 1);
        PlayerQuestState saved = Assert.Single(store.Inventory.Quests);

        Assert.Throws<InvalidDataException>(() => store.Import(store.Inventory with { Quests = [saved, saved] }, store.Inventory.Revision));
    }

    [Fact]
    public void The_reward_for_optional_goals_needs_all_of_them()
    {
        InventoryStore store = Create(pings: 3, metal: 5, optional: 1);

        _ = Changes(store.CompleteQuest(Instance(store, First), s_now));

        Assert.Equal(2, Stored(store, ItemTechnicalNames.RubberDuck));
    }

    [Theory]
    [InlineData(2, 7)]
    [InlineData(3, 4)]
    public void A_quest_whose_goals_are_not_done_is_not_completed(int pings, int metal)
    {
        InventoryStore store = Create(pings, metal);

        Refused("quest_goals_not_met", 400, store.CompleteQuest(Instance(store, First), s_now));

        Assert.Equal(metal, Stored(store, ItemTechnicalNames.MetalParts));
    }

    [Fact]
    public void Quests_that_are_not_the_players_turn_are_refused()
    {
        InventoryStore store = Create();
        // The id the second quest will have, taken from an account that has it already.
        store.FinishQuest(Quest(store, First), s_now);
        string second = Instance(store, Second);
        store.ResetQuests(null);

        Refused("quest_not_open", 400, store.AcceptQuest(second, s_now));
        Refused("quest_not_accepted", 400, store.CompleteQuest(second, s_now));
        Refused("quest_not_accepted", 400, store.CompleteQuest(Instance(store, First), s_now));
        Refused("unknown_quest", 404, store.AcceptQuest(Guid.NewGuid().ToString("D"), s_now));
        Refused("unknown_quest", 404, store.CompleteQuest(null, s_now));
        store.FinishQuest(Quest(store, First), s_now);
        Refused("quest_already_completed", 400, store.AcceptQuest(Instance(store, First), s_now));
    }

    [Fact]
    public void A_full_stash_takes_a_reward_over_its_slots_once()
    {
        InventoryStore store = Create(pings: 3, metal: 7);
        int slots = store.Catalog.StashCapacity(store.Inventory.Stash);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [Metal(7), .. Enumerable.Range(1, slots - 1).Select(_ => Metal(1000))] } }, store.Inventory.Revision);
        string instance = Instance(store, First);

        Changeset changes = Changes(store.CompleteQuest(instance, s_now));

        Assert.Equal(QuestStatuses.Completed, store.QuestsResponse().Quests[0].State);
        string wires = Assert.Single(store.Inventory.Stash.Items, item => item.Type == ItemTechnicalNames.Wires).InstanceId;
        Assert.Contains(changes.Items.Created, item => item.InstanceId == wires);
        Assert.Equal((slots + 1, 1), (store.Inventory.Stash.Items.Count, WithoutSlot(store)));

        Assert.Empty(Changes(store.CompleteQuest(instance, s_now)).Items.Created);
        store = Reload(store.Catalog);
        Assert.Equal((slots + 1, 4), (store.Inventory.Stash.Items.Count, Stored(store, ItemTechnicalNames.Wires)));

        // It stays over a raid, and takes the first slot that gets free.
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);
        Assert.DoesNotContain(loadout.Items, item => item.InstanceId == wires);
        Assert.Equal(RaidSettlement.Saved, store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []), s_now));
        Assert.Equal((slots + 1, 1), (store.Inventory.Stash.Items.Count, WithoutSlot(store)));
        OwnedItem sold = store.Inventory.Stash.Items.First(item => item.Type == ItemTechnicalNames.MetalParts);
        Assert.Equal(200, store.Commit(new InventoryOperationsRequest([new ScrapItem(sold.InstanceId, sold.Quantity)], ""), s_now).StatusCode);
        Assert.Equal((slots, 0), (store.Inventory.Stash.Items.Count, WithoutSlot(store)));
    }

    [Fact]
    public void Goals_raids_cannot_count_yet_show_as_done_at_their_turn_and_hold_no_quest_up()
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        TestQuests.Write(directory,
            TestQuests.Quest(First, [],
                TestQuests.Group(10, QuestObjectiveNodeKinds.Sequence, PingGoal, 14),
                TestQuests.Goal(PingGoal, QuestActionTypes.Ping),
                TestQuests.Goal(14, QuestActionTypes.Photo, 2) with { NotCounted = true }),
            TestQuests.Quest(Second, [], TestQuests.Goal(21, QuestActionTypes.Photo) with { NotCounted = true }));
        InventoryStore store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
        string first = Instance(store, First);
        string second = Instance(store, Second);
        Assert.All(store.QuestsResponse().Quests, quest => Assert.Empty(quest.Objectives));

        Assert.Empty(Changes(store.AcceptQuest(first, s_now)).Quests.CreatedObjectives);
        Assert.Equal(new ChangedQuestObjective(second, 1, 21), Assert.Single(Changes(store.AcceptQuest(second, s_now)).Quests.CreatedObjectives));
        Refused("quest_goals_not_met", 400, store.CompleteQuest(first, s_now));
        _ = Changes(store.CompleteQuest(second, s_now));

        PlayerQuestState accepted = store.Inventory.Quests.Single(quest => quest.QuestId == First);
        store.Import(store.Inventory with { Quests = [accepted with { Goals = [new QuestGoalAmount(PingGoal, 1)] }] }, store.Inventory.Revision);
        QuestObjectiveState[] shown = [new(1, PingGoal), new(2, 14)];
        Assert.Equal(shown, store.QuestsResponse().Quests[0].Objectives);
        Assert.Equal([new QuestGoalAmount(PingGoal, 1)], Assert.Single(store.Inventory.Quests).Goals);

        _ = Changes(store.CompleteQuest(first, s_now));
        Assert.Equal(shown, store.QuestsResponse().Quests[0].Objectives);
    }

    [RealDataFact]
    public void Handing_in_an_augment_whose_places_are_in_use_changes_nothing()
    {
        string directory = Path.Combine(_database.Directory, "content");
        ShippedContent.CopyTo(directory);
        TestQuests.Write(directory, TestQuests.Quest(First, [], TestQuests.Goal(DeliverGoal, QuestActionTypes.Deliver, 1,
            (QuestParameters.Item, TestCatalog.Data.Items.ByTechnicalName[ItemTechnicalNames.LootingMk1].AssetId.ToString(CultureInfo.InvariantCulture)))));
        AresContent content = AresContent.Load(directory);
        InventoryStore store = Reload(new InventoryCatalog(TestCatalog.Data, content, StashUpgradePrices.Of(content.Stash)));
        OwnedItem augment = Metal(1) with { Type = ItemTechnicalNames.LootingMk1 };
        PlayerLoadoutState equipped = store.Inventory.Loadout with { Augment = augment };
        // The last place of its backpack, which there is not without the augment.
        OwnedItem carried = Metal(1) with { Slot = store.Catalog.LoadoutCapacity(equipped, InventoryArea.Backpack) - 1 };
        store.Import(store.Inventory with
        {
            Loadout = equipped with { Backpack = new PlayerItemContainer([carried]) },
            Quests = [new PlayerQuestState(First, QuestStatuses.Accepted, [], "tag", 1)],
        }, store.Inventory.Revision);

        Refused("invalid_inventory_change", 400, store.CompleteQuest(Instance(store, First), s_now));

        Assert.Equal(augment.InstanceId, store.Inventory.Loadout.Augment?.InstanceId);
        Assert.Equal(QuestStatuses.Accepted, store.QuestsResponse().Quests[0].State);
    }

    [Fact]
    public void Quests_do_not_change_during_a_raid()
    {
        InventoryStore store = Create(pings: 3, metal: 7);
        string instance = Instance(store, First);
        string ticket = Guid.NewGuid().ToString("D");
        store.Reserve(ticket);

        Refused("inventory_reserved_for_raid", 409, store.CompleteQuest(instance, s_now));
        Assert.NotNull(store.FinishQuest(Quest(store, First), s_now));
        Assert.NotNull(store.ResetQuests(null));

        store.Release(ticket);
        _ = Changes(store.CompleteQuest(instance, s_now));
    }

    [Fact]
    public void A_quest_about_an_item_players_cannot_hold_stops_the_launch()
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        TestQuests.Write(directory, TestQuests.Quest(First, [], TestQuests.Goal(PingGoal, QuestActionTypes.Ping)) with { CompleteRewardPackage = TestQuests.Reward((123, 1)) });

        AresContentException error = Assert.Throws<AresContentException>(() => SyntheticHost.CatalogOf(AresContent.Load(directory)));
        Assert.Contains("item 123", error.Message, StringComparison.Ordinal);
    }

    [RealDataFact]
    public void A_visit_to_an_area_the_game_does_not_have_stops_the_launch()
    {
        Assert.SkipWhen(TestCatalog.Data.QuestTargets.ById.Count == 0, "The game data has no quest targets.");
        QuestTarget use = TestCatalog.Data.QuestTargets.ById.Values.First(target => target.Kind == QuestTargetKind.Interaction);
        string directory = Path.Combine(_database.Directory, "content");
        ShippedContent.CopyTo(directory);

        Stops("123", (QuestParameters.Area, "123"));
        Stops(use.AssetId.ToString(CultureInfo.InvariantCulture), (QuestParameters.Area, use.AssetId.ToString(CultureInfo.InvariantCulture)));
        Stops("0");
        return;

        void Stops(string area, params IReadOnlyList<(string Name, string Value)> parameters)
        {
            TestQuests.Write(directory, TestQuests.HiddenQuest(First, [], TestQuests.Goal(PingGoal, QuestActionTypes.VisitPoi, 1, parameters)));
            AresContent content = AresContent.Load(directory);
            AresContentException error = Assert.Throws<AresContentException>(() => new InventoryCatalog(TestCatalog.Data, content, StashUpgradePrices.Of(content.Stash)));
            Assert.Contains($"goal {PingGoal} to visit area {area}, which the game does not have", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_client_gets_the_texts_of_its_language_and_english_for_the_rest()
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        TestQuests.Write(directory, TestQuests.Quest(First, [], TestQuests.Goal(PingGoal, QuestActionTypes.Ping)));
        TestQuests.WriteTexts(directory, """
            {
              "en": { "1": { "title": "Hello", "description": "How are you?", "goals": { "11": { "title": "Wave" } } } },
              "fr": { "1": { "title": "Bonjour" } }
            }
            """);
        InventoryCatalog catalog = SyntheticHost.CatalogOf(AresContent.Load(directory));

        Assert.Equal([("Hello", "Bonjour"), ("How are you?", "How are you?"), ("Wave", "Wave")], Texts("fr"));
        Assert.Equal([("Hello", "Hello"), ("How are you?", "How are you?"), ("Wave", "Wave")], Texts("de"));
        Assert.Equal(Texts("en"), Texts(null));
        Assert.All(catalog.QuestLocalization("fr").Entries, entry => Assert.Equal(entry.Key, entry.Source));
        return;

        IEnumerable<(string, string)> Texts(string? language) => catalog.QuestLocalization(language).Entries.Select(entry => (entry.Key, entry.Value));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public async Task Every_quest_text_reaches_the_client_with_all_the_fields_it_reads(string locale)
    {
        await using HostHarness host = HostHarness.Synthetic();
        await host.InitializeAsync();
        string bearer = await host.SignIn();

        JsonElement response = await HostHarness.Json(await host.Post(PlatformPaths.Localizations, new { locale }, bearer));

        JsonElement[] entries = [.. response.GetProperty("entries").EnumerateArray()];
        Assert.NotEmpty(entries);
        Assert.All(entries, entry => Assert.Equal(["namespace", "key", "source", "value"], entry.EnumerateObject().Select(field => field.Name)));
        Assert.Equal([LocalizationNamespaces.Quest, LocalizationNamespaces.Codex, LocalizationNamespaces.Store, LocalizationNamespaces.Trials], entries.Select(entry => entry.GetProperty("namespace").GetString()).Distinct());
        Assert.All(entries, entry => Assert.False(string.IsNullOrEmpty(entry.GetProperty("value").GetString())));
    }

    [Fact]
    public async Task Of_a_long_quest_request_only_the_size_is_logged()
    {
        await using HostHarness host = HostHarness.Synthetic();
        await host.InitializeAsync();
        string bearer = await host.SignIn();

        _ = await host.Post(ProgressionPaths.AcceptQuest, new { filler = new string('x', 3000) }, bearer);

        Assert.Contains("\"quest_request_body\":\"3013 bytes\"", host.Log, StringComparison.Ordinal);
        Assert.DoesNotContain("xxx", host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_menu_lists_accepts_and_completes_quests()
    {
        await using HostHarness host = HostHarness.Synthetic();
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        InventoryStore store = host.HostInventory();
        QuestState quest = Assert.Single(store.QuestsResponse().Quests);

        HttpResponseMessage early = await host.Post(ProgressionPaths.CompleteQuest, new QuestRequest(quest.InstanceId), bearer);
        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        Assert.Contains("\"refused_quest_change\":\"complete\"", host.Log, StringComparison.Ordinal);
        JsonElement accepted = await HostHarness.Json(await host.Post(ProgressionPaths.AcceptQuest, new QuestRequest(quest.InstanceId), bearer));
        Assert.Equal(QuestStatuses.Accepted, accepted.GetProperty("changeset").GetProperty("quests").GetProperty("updated")[0].GetProperty("questState").GetString());
        Assert.Equal(HttpStatusCode.OK, (await host.Post(ProgressionPaths.ReconcileQuests, new { }, bearer)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Post(PlatformPaths.Localizations, new { locale = "en" }, bearer)).StatusCode);
    }

    [Theory]
    [InlineData("/v1/pioneer/quests/{0}/accept", "{}", HttpStatusCode.OK)]
    [InlineData("/v1/pioneer/quests/accept-quest", """{"quests":[{"questInstanceId":"{0}"}]}""", HttpStatusCode.OK)]
    [InlineData("/v1/pioneer/quests/{0}/reroll", "{}", HttpStatusCode.NotFound)]
    [InlineData("/v1/pioneer/quests/{0}/pin", "{}", HttpStatusCode.NotImplemented)]
    [InlineData("/v1/pioneer/quests/accept-quest", """{"instanceId":"other"}""", HttpStatusCode.NotFound)]
    public async Task Another_quest_request_is_logged_and_understood_when_it_names_the_change_and_the_quest(string path, string body, HttpStatusCode expected)
    {
        await using HostHarness host = HostHarness.Synthetic();
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        InventoryStore store = host.HostInventory();
        string instance = Assert.Single(store.QuestsResponse().Quests).InstanceId;

        HttpResponseMessage response = await host.Post(path.Replace("{0}", instance, StringComparison.Ordinal),
            JsonDocument.Parse(body.Replace("{0}", instance, StringComparison.Ordinal)).RootElement, bearer);

        Assert.Equal(expected, response.StatusCode);
        Assert.Contains("unknown_quest_request", host.Log, StringComparison.Ordinal);
        Assert.Equal(expected == HttpStatusCode.OK ? QuestStatuses.Accepted : QuestStatuses.Awaiting, store.QuestsResponse().Quests[0].State);
    }

    [Fact]
    public void The_console_lists_and_moves_a_players_quests()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        using PlayerRegistry players = new(_database.Store, accounts, Catalog(), new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));
        InventoryStore store = players.Find(TestDatabase.UserId)!.Inventory;

        foreach (string command in (string[])["list", "accept quest 2", "complete 1", "complete 1", "list all", "reset 1", "accept", "accept nothing", "reset all"])
        {
            console.ExecuteCommand("quest tester " + command, () => { });
        }

        string log = output.ToString();
        Assert.Contains("tester has completed 0 of 2 quests.", log, StringComparison.Ordinal);
        Assert.Contains("Quest 1 (1): open", log, StringComparison.Ordinal);
        Assert.Contains("Quest 2 is accepted for tester.", log, StringComparison.Ordinal);
        Assert.Contains("Quest 1 is completed for tester.", log, StringComparison.Ordinal);
        Assert.Contains("Quest 1 is not completed: the player has completed it already.", log, StringComparison.Ordinal);
        Assert.Contains("Quest 1 (1): completed", log, StringComparison.Ordinal);
        Assert.Contains("Quest 1 is reset for tester.", log, StringComparison.Ordinal);
        Assert.Contains("No quest nothing.", log, StringComparison.Ordinal);
        Assert.Contains("Every quest is reset for tester.", log, StringComparison.Ordinal);
        Assert.Empty(store.Inventory.Quests);
        Assert.Equal(4, Stored(store, ItemTechnicalNames.Wires));
    }

    [RealDataFact]
    public void Every_shipped_quest_gives_its_whole_reward()
    {
        InventoryCatalog catalog = TestCatalog.Real;
        InventoryStore store = Reload(catalog);

        Assert.All(catalog.Quests, quest =>
        {
            PlayerInventory before = store.Inventory;
            store.Import(before with { Stash = before.Stash with { Items = [] } }, before.Revision);
            Assert.Null(store.FinishQuest(quest, s_now));
            IReadOnlyList<OfferRewardedItem> rewards = quest.Description.CompleteRewardPackage.RewardedItems ?? [];
            HashSet<long> owned = [.. store.Snapshot.Items.Select(item => item.GameAssetId), .. store.Inventory.Cosmetics?.Owned ?? []];
            Assert.All(rewards, reward => Assert.Contains(reward.GameAssetId, owned));
        });
        Assert.All(store.QuestsResponse().Quests, quest => Assert.Equal(QuestStatuses.Completed, quest.State));
    }

    private static Changeset Changes(ServiceReply reply)
    {
        Assert.Equal(200, reply.StatusCode);
        return Assert.IsType<ReconcileResponse>(reply.Body).Changeset;
    }

    private static void Refused(string error, int status, ServiceReply reply) =>
        Assert.Equal((status, error), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));

    private static QuestDefinition Quest(InventoryStore store, int id) => store.Catalog.Quests.Single(quest => quest.Id == id);

    private static string Instance(InventoryStore store, int id) => store.QuestsResponse().Quests.Single(quest => quest.GameAssetId == id).InstanceId;

    private static long Stored(InventoryStore store, string type) => store.Inventory.Stash.Items.Where(item => item.Type == type).Sum(item => item.Quantity);

    // How many stash items the game is shown in no slot.
    private static int WithoutSlot(InventoryStore store)
    {
        HashSet<string> placed = [.. store.Snapshot.Items.SelectMany(item => item.Slots)];
        HashSet<string> stash = [.. store.Inventory.Stash.Items.Select(item => item.InstanceId)];
        return store.Snapshot.Items.Count(item => stash.Contains(item.InstanceId) && !placed.Contains(item.InstanceId));
    }

    private static OwnedItem Metal(int quantity) =>
        new(Guid.NewGuid().ToString("D"), ItemTechnicalNames.MetalParts, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    // A player with the first quest accepted, its goals this far and this many metal parts.
    private InventoryStore Create(int pings, int metal, int optional = 0)
    {
        InventoryStore store = Create();
        store.Import(store.Inventory with
        {
            Quests = [new PlayerQuestState(First, QuestStatuses.Accepted, [new QuestGoalAmount(PingGoal, pings), new QuestGoalAmount(OptionalGoal, optional)], "tag", 1)],
            Stash = store.Inventory.Stash with { Items = [Metal(metal)] },
        }, store.Inventory.Revision);
        return Reload(store.Catalog);
    }

    private InventoryStore Create()
    {
        InventoryStore store = Reload(Catalog());
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);
        return store;
    }

    // Two quests: the first gives a duck when accepted, asks for pings and metal parts, and gives wires and experience, and two
    // ducks for its optional goal; the second follows it.
    private InventoryCatalog Catalog()
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        long experience = SyntheticHost.CatalogOf(AresContent.Load(directory)).Levels.ExperienceItemAssetId;
        TestQuests.Write(directory,
            TestQuests.Quest(First, [],
                TestQuests.Group(10, QuestObjectiveNodeKinds.AllOf, PingGoal, DeliverGoal, OptionalGoal),
                TestQuests.Goal(PingGoal, QuestActionTypes.Ping, 3),
                TestQuests.Goal(DeliverGoal, QuestActionTypes.Deliver, 5,
                    (QuestParameters.Item, SyntheticHost.Asset(ItemTechnicalNames.MetalParts).ToString(CultureInfo.InvariantCulture))),
                TestQuests.Goal(OptionalGoal, QuestActionTypes.Photo) with { Optional = true }) with
            {
                AcceptRewardPackage = TestQuests.Reward((SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), 1)),
                CompleteRewardPackage = TestQuests.Reward((SyntheticHost.Asset(ItemTechnicalNames.Wires), 4), (experience, 100)),
                OptionalsCompleteRewardPackage = TestQuests.Reward((SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), 2)),
            },
            TestQuests.Quest(Second, [First], TestQuests.Goal(21, QuestActionTypes.Photo)));
        return SyntheticHost.CatalogOf(AresContent.Load(directory));
    }

    private InventoryStore Reload(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
