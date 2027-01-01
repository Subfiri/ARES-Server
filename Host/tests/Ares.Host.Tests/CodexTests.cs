using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>What an account has unlocked in the Codex, and what raids counted for its statistics.</summary>
public sealed class CodexTests : IDisposable
{
    private const int Quest = 1;
    private const int Ping = 101;
    private const int OwnDuck = 102;
    private const int UseDuck = 103;
    private const int Accepted = 104;
    private const int Completed = 105;
    private const int Unknown = 106;
    private const long Map = 77;

    // Makes two rubber ducks of one Wires.
    private const long Recipe = 5_000_101;

    // Makes coins of one Wires.
    private const long CurrencyRecipe = 5_000_102;

    private static readonly DateTimeOffset s_now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void An_account_from_before_the_codex_loads_with_every_text_locked()
    {
        InventoryStore store = Create();
        JsonObject saved = JsonNode.Parse(_database.InventoryJson)!.AsObject();
        Assert.All(["codexTexts", "stats", "rounds"], name => Assert.True(saved.Remove(name)));
        _database.ReplaceInventory(saved.ToJsonString());

        InventoryStore old = Reload(store.Catalog);
        old.InitializeLayout(s_now);

        Assert.Equal([Ping, OwnDuck, UseDuck, Accepted, Completed, Unknown], old.CodexEntries().Entries.Select(text => text.EntryAssetId));
        Assert.All(old.CodexEntries().Entries, text => Assert.False(text.Unlocked));
        Assert.All(old.PlayerStats().ScopedPlayerStats, scope => Assert.Empty(scope.PlayerStats));
        Assert.Empty(old.RoundStats(s_now).Rounds);
    }

    [Fact]
    public void Quests_unlock_their_texts_when_accepted_or_completed()
    {
        InventoryStore store = Create();

        Assert.Null(store.StartQuest(store.Catalog.Quests.Single(), s_now));
        Assert.Equal([Accepted], Unlocked(store));
        Assert.Null(store.FinishQuest(store.Catalog.Quests.Single(), s_now));
        Assert.Equal([Accepted, Completed], Unlocked(store));

        // They follow from the quests, also for an account that did them before there was a Codex.
        Assert.Empty(store.Inventory.CodexTexts);
    }

    [Fact]
    public void An_item_the_player_has_at_sign_in_unlocks_its_text_which_stays()
    {
        InventoryStore store = Create();
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [Duck()] } }, store.Inventory.Revision);
        Assert.Empty(Unlocked(store));

        store.InitializeLayout(s_now);
        Assert.Equal([OwnDuck], Unlocked(store));

        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } }, store.Inventory.Revision);
        Assert.Equal([OwnDuck], Unlocked(Reload(store.Catalog)));
    }

    [Fact]
    public void A_raid_gets_the_texts_it_can_unlock_also_after_a_restart()
    {
        InventoryStore store = Create();
        string ticket = Guid.NewGuid().ToString("D");

        PlayerLoadout loadout = store.Reserve(ticket);

        Assert.Equal([Ping, OwnDuck], loadout.LockedCodexTexts);
        Assert.True(InventorySnapshots.Same(loadout, Reload(store.Catalog).Reserve(ticket)));
    }

    [Theory]
    [InlineData(RaidOutcomes.Extracted)]
    [InlineData(RaidOutcomes.Lost)]
    [InlineData(RaidOutcomes.Returned)]
    public void What_a_raid_unlocked_is_kept_however_it_ended_and_only_once(string outcome)
    {
        InventoryStore store = Create();

        Settle(store, outcome, s_now, [Ping], []);
        Assert.Equal([Ping], Unlocked(store));

        // The same text again, and one this Codex does not have.
        Settle(store, outcome, s_now, [Ping, 999], []);
        InventoryStore reloaded = Reload(store.Catalog);
        Assert.Equal([Ping], reloaded.Inventory.CodexTexts);
        Assert.Equal([OwnDuck], reloaded.Reserve(Guid.NewGuid().ToString("D")).LockedCodexTexts);
    }

    [Fact]
    public void Raids_add_up_and_the_last_two_weeks_are_listed_oldest_first()
    {
        InventoryStore store = Create();
        Settle(store, RaidOutcomes.Lost, s_now.AddDays(-15), [], [new PlayerStat(PlayerStatEvents.Killed, 5, 1), .. Round(PlayerStatEvents.RoundLost)]);
        Settle(store, RaidOutcomes.Extracted, s_now.AddDays(-2), [], [new PlayerStat(PlayerStatEvents.Killed, 5, 2), .. Round(PlayerStatEvents.RoundWon)]);
        Settle(store, RaidOutcomes.Lost, s_now.AddDays(-1), [], Round(PlayerStatEvents.RoundLost));

        // A raid a server error ended counts what happened, but is none of the player's rounds.
        Settle(store, RaidOutcomes.Returned, s_now, [], [new PlayerStat(PlayerStatEvents.Killed, 5, 4)]);

        IReadOnlyList<ScopedPlayerStats> scopes = Reload(store.Catalog).PlayerStats().ScopedPlayerStats;
        Assert.Equal([PlayerStatScopeKinds.Global, PlayerStatScopeKinds.Raider], scopes.Select(scope => scope.Scope.Discriminant));
        Assert.All(scopes, scope => Assert.Equal((7, 3, 1, 2), (Sum(scope, PlayerStatEvents.Killed, 5), Sum(scope, PlayerStatEvents.RoundPlayed, Map),
            Sum(scope, PlayerStatEvents.RoundWon, Map), Sum(scope, PlayerStatEvents.RoundLost, Map))));

        RoundStatsResponse rounds = store.RoundStats(s_now);
        Assert.Equal("", rounds.NextPageToken);
        Assert.Equal([PlayerStatEvents.RoundWon, PlayerStatEvents.RoundLost], rounds.Rounds.Select(round => round.Stats[1].EventId));
        Assert.All(rounds.Rounds, round => Assert.DoesNotContain(round.Stats, stat => stat.EventId == PlayerStatEvents.Killed));
        return;

        static long Sum(ScopedPlayerStats scope, int statEvent, long target) => scope.PlayerStats.Single(stat => stat.EventId == statEvent && stat.TargetId == target).Amount;
    }

    [Fact]
    public async Task The_menu_gets_the_codex_its_words_and_empty_statistics_for_a_new_account()
    {
        await using HostHarness host = HostHarness.Synthetic();
        await host.InitializeAsync();
        string bearer = await host.SignIn();

        JsonElement words = await HostHarness.Json(await host.Post(PlatformPaths.Localizations, new { locale = "fr" }, bearer));
        HashSet<string> keys = [.. words.GetProperty("entries").EnumerateArray().Where(entry => entry.GetProperty("namespace").GetString() == LocalizationNamespaces.Codex)
            .Select(entry => entry.GetProperty("key").GetString()!)];
        JsonElement codex = await host.GetJson(ProgressionPaths.CodexEntries);
        JsonElement stats = await HostHarness.Json(await host.Post(ProgressionPaths.PlayerStats, new { scopes = new[] { new { discriminant = "global" } } }, bearer));
        JsonElement rounds = await host.GetJson(ProgressionPaths.RoundStats + "?roundsSince=2026-12-16T00:00:00Z");

        CodexTable table = host.HostInventory().Catalog.GameData(s_now).Codex;
        CodexEntry[] entries = [.. table.Categories.SelectMany(category => category.SubCategories).SelectMany(subcategory => subcategory.Entries)];
        Assert.All(entries, entry => Assert.Contains(entry.Title, keys));
        CodexText[] texts = [.. entries.SelectMany(entry => entry.Blocks).SelectMany(block => block.TextEntries)];
        Assert.All(texts, text => Assert.Contains(text.Text, keys));
        Assert.Equal(texts.Select(text => (long)text.Id), codex.GetProperty("entries").EnumerateArray().Select(text => text.GetProperty("entryAssetId").GetInt64()));
        Assert.All(stats.GetProperty("scopedPlayerStats").EnumerateArray(), scope => Assert.Empty(scope.GetProperty("playerStats").EnumerateArray()));
        Assert.Empty(rounds.GetProperty("rounds").EnumerateArray());
        Assert.Equal("", rounds.GetProperty("nextPageToken").GetString());
    }

    [Fact]
    public void Items_crafted_at_a_station_count_once_for_each_item_made()
    {
        InventoryStore store = Create();
        Hold(store, wires: 4, coins: 10);

        Assert.Equal(200, Accept(store, Recipe, 3, "craft").StatusCode);
        // The client sends a request again when it gets no answer.
        Assert.Equal(200, Accept(store, Recipe, 3, "craft").StatusCode);

        // Two for each craft.
        AssertCrafted(store, 6);
        Assert.Equal(200, Accept(store, Recipe, 1, "again").StatusCode);
        AssertCrafted(store, 8);
        AssertCrafted(Reload(store.Catalog), 8);
    }

    [Fact]
    public void Refused_crafts_purchases_and_crafted_currency_do_not_count_as_crafted_items()
    {
        InventoryStore store = Create();
        Hold(store, wires: 2, coins: 10);

        Assert.Equal(400, Accept(store, Recipe, 3, "too many").StatusCode);
        Assert.Equal(200, Accept(store, SyntheticHost.OfferId, 1, "bought").StatusCode);
        Assert.Equal(200, Accept(store, CurrencyRecipe, 1, "currency").StatusCode);

        Assert.All(store.PlayerStats().ScopedPlayerStats, scope => Assert.Empty(scope.PlayerStats));
    }

    [Fact]
    public void Crafted_items_add_up_with_what_raids_count()
    {
        InventoryStore store = Create();
        Hold(store, wires: 1, coins: 0);
        Settle(store, RaidOutcomes.Extracted, s_now, [], [new PlayerStat(PlayerStatEvents.Killed, 5, 2)]);
        Hold(store, wires: 1, coins: 0);

        Assert.Equal(200, Accept(store, Recipe, 1, "craft").StatusCode);

        AssertCrafted(store, 2);
        Assert.All(store.PlayerStats().ScopedPlayerStats, scope => Assert.Contains(new PlayerStat(PlayerStatEvents.Killed, 5, 2), scope.PlayerStats));
    }

    [Fact]
    public void The_console_lists_unlocks_and_resets_the_codex()
    {
        _ = Create();
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        using PlayerRegistry players = new(_database.Store, accounts, Catalog(), new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));
        InventoryStore store = players.Find(TestDatabase.UserId)!.Inventory;

        Run("unlock 101");
        Assert.Equal([Ping], Unlocked(store));
        Run("list 101");
        Run("unlock 106");
        Assert.Equal([Ping, Unknown], Unlocked(store));
        Run("reset 101");
        Assert.Equal([Unknown], Unlocked(store));
        Run("unlock all");
        Assert.All(store.CodexLines(), line => Assert.True(line.Unlocked));
        Run("list");
        Run("reset all");
        Assert.Empty(Unlocked(store));
        Run("unlock nothing");
        Run("unlock");

        string log = output.ToString();
        Assert.Contains("tester has 1 of 1 texts of 101 now.", log, StringComparison.Ordinal);
        Assert.Contains("101 of 101: unlocked, by Ping 5 0", log, StringComparison.Ordinal);
        Assert.Contains("tester has unlocked 6 of 6 texts of the Codex.", log, StringComparison.Ordinal);
        Assert.Contains("tester has 0 of 6 texts of the Codex now.", log, StringComparison.Ordinal);
        Assert.Contains("No entry or text nothing in the Codex.", log, StringComparison.Ordinal);
        Assert.Contains("Use codex <account> list", log, StringComparison.Ordinal);
        return;

        void Run(string command) => console.ExecuteCommand("codex tester " + command, () => { });
    }

    private static IEnumerable<int> Unlocked(InventoryStore store) => store.CodexEntries().Entries.Where(text => text.Unlocked).Select(text => (int)text.EntryAssetId);

    private static PlayerStat[] Round(int end) => [new(PlayerStatEvents.RoundPlayed, Map, 1), new(end, Map, 1), new(PlayerStatEvents.RoundDuration, Map, 60_000)];

    private static OwnedItem Duck() => Item(ItemTechnicalNames.RubberDuck, 1);

    private static OwnedItem Item(string name, long quantity) =>
        new(Guid.NewGuid().ToString("D"), name, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    private static void Hold(InventoryStore store, long wires, long coins) => store.Import(store.Inventory with
    {
        Stash = store.Inventory.Stash with { Items = [Item(ItemTechnicalNames.Wires, wires)] },
        Wallet = coins == 0 ? [] : [Item(ItemTechnicalNames.Coins, coins)],
    }, store.Inventory.Revision);

    private static ServiceReply Accept(InventoryStore store, long offer, long times, string request) =>
        store.Commit(new InventoryOperationsRequest([new AcceptOffer(offer, times, null, [])], request), s_now);

    private static void AssertCrafted(InventoryStore store, long amount) =>
        Assert.All(store.PlayerStats().ScopedPlayerStats, scope => Assert.Equal(
            [new PlayerStat(PlayerStatEvents.CraftedItem, SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), amount)],
            scope.PlayerStats.Where(stat => stat.EventId == PlayerStatEvents.CraftedItem)));

    private static void WriteRecipes(string directory) => File.WriteAllText(Path.Combine(directory, AresContent.WorkshopOffersFile), JsonSerializer.Serialize(new[]
    {
        new
        {
            owner = 6_000_004,
            name = "Bench",
            offerType = OfferTypes.Crafting,
            offers = new[]
            {
                Row(Recipe, ItemTechnicalNames.RubberDuck, 2),
                Row(CurrencyRecipe, ItemTechnicalNames.Coins, 5),
            },
        },
    }));

    private static object Row(long offer, string made, long amount) => new
    {
        offerId = offer,
        title = made,
        orderIndex = 1,
        cost = new[] { new ItemAssetAmount(SyntheticHost.Asset(ItemTechnicalNames.Wires), 1) },
        rewards = new[] { new ItemAssetAmount(SyntheticHost.Asset(made), amount) },
    };

    private static void Settle(InventoryStore store, string outcome, DateTimeOffset now, IReadOnlyList<int> texts, IReadOnlyList<PlayerStat> stats)
    {
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);
        Assert.NotEqual(RaidSettlement.NotReserved,
            store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, outcome, []) { CodexTexts = texts, Stats = stats }, now));
    }

    private InventoryStore Create()
    {
        InventoryStore store = Reload(Catalog());
        // Gives a new account its stash, with a duck in it.
        store.InitializeLayout(s_now);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] }, CodexTexts = [], Stats = [], Rounds = [] }, store.Inventory.Revision);
        return store;
    }

    private InventoryStore Reload(InventoryCatalog catalog) => new(_database.Store, TestDatabase.UserId, catalog);

    private InventoryCatalog Catalog()
    {
        string directory = Path.Combine(_database.Directory, "content");
        _ = SyntheticHost.Content(directory);
        string duck = SyntheticHost.Asset(ItemTechnicalNames.RubberDuck).ToString(CultureInfo.InvariantCulture);
        WriteRecipes(directory);
        TestQuests.Write(directory, TestQuests.Quest(Quest, [], TestQuests.Goal(11, QuestActionTypes.Photo)));
        TestCodex.Write(directory,
            TestCodex.Find(Ping, CodexObjectiveTypes.Ping, ("Target", "5")),
            TestCodex.Find(OwnDuck, CodexObjectiveTypes.Obtain, ("Item", duck)),
            TestCodex.Find(UseDuck, CodexObjectiveTypes.Use, ("Item", duck)),
            TestCodex.After(Accepted, Quest, CodexQuestSteps.Accept),
            TestCodex.After(Completed, Quest),
            new CodexText(Unknown));
        return SyntheticHost.CatalogOf(AresContent.Load(directory));
    }
}
