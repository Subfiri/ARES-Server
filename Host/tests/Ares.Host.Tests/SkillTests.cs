using System.Net;
using System.Text.Json;
using Ares.Common.Archives;
using Ares.Common.Game.Content;
using Ares.Common.Game.Experience;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Skills;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Identity;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Bootstrap;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>A player's skills: unlocked with the points of their level, saved, served as items, taken into a raid and reset.</summary>
public sealed class SkillTests : IDisposable
{
    private static readonly DateTimeOffset s_now = DateTimeOffset.UnixEpoch.AddDays(1);

    private readonly TestDatabase _database = new();
    private readonly InventoryCatalog _catalog;

    public SkillTests()
    {
        _catalog = SyntheticHost.Catalog(Path.Combine(_database.Directory, "content"));
    }

    private static long PointsItem => SyntheticHost.Data.Names.SkillPoints.AssetId;

    private static long CoinsItem => SyntheticHost.Data.Names.Coins.AssetId;

    private static ExperienceLevels Levels => ShippedContent.Value.Experience.Levels;

    public void Dispose() => _database.Dispose();

    [Fact]
    public void An_account_gets_the_points_its_level_is_worth()
    {
        InventoryStore store = Create();
        Assert.Equal(0, store.Skills.PointsLeft);
        Assert.DoesNotContain(store.Snapshot.Items, item => item.GameAssetId == PointsItem);

        store.SetExperience(Levels.Totals[3]);

        Assert.Equal(4, store.Skills.PointsLeft);
        Assert.Equal(4, Amount(store, PointsItem));
        // The points are not in the raid's items: they are a number the menu shows.
        Assert.DoesNotContain(store.Reserve(Guid.NewGuid().ToString("D")).Items, item => item.GameAssetId == PointsItem);
    }

    [Fact]
    public void The_first_experience_is_worth_the_points_of_the_first_round()
    {
        string content = Path.Combine(_database.Directory, "content");
        File.WriteAllText(Path.Combine(content, AresContent.SkillTreeFile), JsonSerializer.Serialize(new { pointsPerLevel = 1, firstRoundPoints = 1, tree = SyntheticSkills.Tree }));
        InventoryStore store = Create(catalog: SyntheticHost.CatalogOf(AresContent.Load(content)));
        Assert.Equal(0, store.Skills.PointsLeft);

        store.SetExperience(1);
        Assert.Equal((1, 1L), (store.Skills.PointsLeft, Amount(store, PointsItem)));
        Spend(store, SyntheticSkills.StrengthNode);
        Assert.Equal(0, store.Skills.PointsLeft);

        store.SetExperience(Levels.Totals[^1]);
        Assert.Equal(Levels.Totals.Length, store.Skills.PointsLeft);
    }

    [Fact]
    public void Unlocking_and_raising_a_skill_replies_with_the_changed_items_and_is_saved()
    {
        InventoryStore store = Create(level: 2);
        string points = store.Snapshot.Items.Single(item => item.GameAssetId == PointsItem).InstanceId;

        ItemChanges unlocked = Changes(store.UpgradeSkill(SyntheticSkills.StrengthNode));
        InventoryItem skill = Assert.Single(unlocked.Created);
        Assert.Equal((SyntheticSkills.Strength.AssetId, 1L), (skill.GameAssetId, skill.Amount));
        Assert.Equal((points, 1L), (Assert.Single(unlocked.Updated).InstanceId, unlocked.Updated[0].Amount));
        Assert.Empty(unlocked.Deleted);

        ItemChanges raised = Changes(store.UpgradeSkill(SyntheticSkills.StrengthNode));
        Assert.Empty(raised.Created);
        InventoryItem second = Assert.Single(raised.Updated);
        Assert.Equal((skill.InstanceId, 2L), (second.InstanceId, second.Amount));
        Assert.NotEqual(skill.ETag, second.ETag);
        Assert.Equal([points], raised.Deleted);

        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, _catalog);
        Assert.Equal([new SkillRank(SyntheticSkills.Strength.AssetId, 2)], restarted.Skills.Ranks);
        Assert.Equal((0, 2L), (restarted.Skills.PointsLeft, Amount(restarted, SyntheticSkills.Strength.AssetId)));
    }

    [Fact]
    public void A_refused_point_names_the_reason_and_saves_nothing()
    {
        InventoryStore store = Create();
        Refused(store, SyntheticSkills.StrengthNode, "no_skill_points");
        store.SetExperience(Levels.Totals[^1]);
        Refused(store, 1, "unknown_skill");
        Refused(store, SyntheticSkills.LandingNode, "skill_not_reachable");
        Spend(store, SyntheticSkills.StrengthNode, SyntheticSkills.LandingNode);
        Refused(store, SyntheticSkills.WhistleNode, "skill_branch_points_not_met");
        Spend(store, SyntheticSkills.StrengthNode, SyntheticSkills.StrengthNode, SyntheticSkills.WhistleNode);
        Refused(store, SyntheticSkills.StrengthNode, "skill_at_highest_rank");
        Refused(store, SyntheticSkills.RetiredNode, "skill_group_taken");
        return;

        void Refused(InventoryStore refusing, long node, string error)
        {
            string before = _database.InventoryJson;
            ServiceReply reply = refusing.UpgradeSkill(node);
            Assert.Equal((400, error), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
            Assert.Equal(before, _database.InventoryJson);
        }
    }

    [Fact]
    public void A_reset_takes_its_price_per_point_and_gives_every_point_back()
    {
        InventoryStore store = Create(level: 4);
        Spend(store, SyntheticSkills.StrengthNode, SyntheticSkills.StrengthNode, SyntheticSkills.LandingNode);
        SetCoins(store, (3 * SyntheticHost.SkillResetCoins) + 10);

        ItemChanges reset = Changes(store.RefundSkills(s_now));

        Assert.Equal(10, Amount(store, CoinsItem));
        Assert.Equal((0, 4), (store.Skills.Ranks.Count, store.Skills.PointsLeft));
        Assert.Empty(reset.Created);
        Assert.Equal(2, reset.Deleted.Count);
        Assert.Equal([(CoinsItem, 10L), (PointsItem, 4L)], reset.Updated.Select(item => (item.GameAssetId, item.Amount)).OrderBy(item => item.GameAssetId != CoinsItem));
        Assert.Null(_catalog.Skills.Tree.Refusal(4, store.Skills.Ranks, SyntheticSkills.StrengthNode));
    }

    [Fact]
    public void A_reset_without_skills_or_coins_is_refused_and_saves_nothing()
    {
        InventoryStore store = Create(level: 2);
        Assert.Equal("no_skills_to_refund", Assert.IsType<ErrorResponse>(store.RefundSkills(s_now).Body).Error);
        Spend(store, SyntheticSkills.StrengthNode);
        SetCoins(store, SyntheticHost.SkillResetCoins - 1);
        string before = _database.InventoryJson;

        ServiceReply reply = store.RefundSkills(s_now);

        Assert.Equal((400, "skill_refund_cost_not_met"), (reply.StatusCode, Assert.IsType<ErrorResponse>(reply.Body).Error));
        Assert.Equal(before, _database.InventoryJson);
    }

    [Fact]
    public void A_free_reset_needs_no_coins()
    {
        InventoryStore store = Create(level: 1, SyntheticHost.CatalogOf(SyntheticHost.Content(Path.Combine(_database.Directory, "free")), skillResetCoins: 0));
        Spend(store, SyntheticSkills.StrengthNode);

        Assert.Equal(200, store.RefundSkills(s_now).StatusCode);
        Assert.Empty(store.Skills.Ranks);
    }

    [Fact]
    public void Skills_go_into_the_raid_cannot_change_during_it_and_are_still_there_after()
    {
        InventoryStore store = Create(level: 3);
        Spend(store, SyntheticSkills.StrengthNode, SyntheticSkills.StrengthNode);
        SkillRank[] ranks = [new(SyntheticSkills.Strength.AssetId, 2)];
        string ticket = Guid.NewGuid().ToString("D");

        PlayerLoadout loadout = store.Reserve(ticket);

        Assert.Equal(ranks, loadout.Skills);
        Assert.Equal((409, 409), (store.UpgradeSkill(SyntheticSkills.StrengthNode).StatusCode, store.RefundSkills(s_now).StatusCode));
        Assert.Null(store.ResetSkills());
        // A Host started again hands the raid the same loadout.
        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, _catalog);
        Assert.True(InventorySnapshots.Same(loadout, restarted.Reserve(ticket)));

        long gained = Levels.Totals[3] - Levels.Totals[2];
        Assert.Equal(RaidSettlement.Saved, restarted.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, []) { Experience = gained }, s_now));
        Assert.Equal(ranks, restarted.Skills.Ranks);
        Assert.Equal(2, restarted.Skills.PointsLeft);
        Assert.Equal(200, restarted.UpgradeSkill(SyntheticSkills.StrengthNode).StatusCode);
    }

    [Fact]
    public void Skills_the_tree_no_longer_has_give_their_points_back()
    {
        InventoryStore store = Create(level: 3);
        Spend(store, SyntheticSkills.StrengthNode);
        PlayerInventory state = store.Inventory;
        _database.ReplaceInventory(_database.InventoryJson.Replace(
            $"\"skill\" : {SyntheticSkills.Strength.AssetId}", "\"skill\" : 12345", StringComparison.Ordinal));
        Assert.Equal([new SkillRank(12345, 1)], new InventoryStore(_database.Store, TestDatabase.UserId, _catalog).Skills.Ranks);

        InventoryStore opened = Create(level: 3);

        Assert.Equal((0, 3), (opened.Skills.Ranks.Count, opened.Skills.PointsLeft));
        opened.Import(state with { Skills = [new SkillRank(SyntheticSkills.Strength.AssetId, 9)] }, opened.Inventory.Revision);
        Assert.Equal([new SkillRank(SyntheticSkills.Strength.AssetId, SyntheticSkills.Strength.MaxLevel)], opened.Skills.Ranks);
    }

    [Fact]
    public void The_served_tables_hold_the_tree_its_skills_and_the_points_of_each_level()
    {
        GameDataResponse served = _catalog.GameData(DateTimeOffset.UnixEpoch);

        Assert.Equal(JsonSerializer.Serialize(SyntheticSkills.Tree), JsonSerializer.Serialize(served.SkillTrees));
        Assert.All(SyntheticSkills.Tree.Nodes, node =>
        {
            ItemDescription skill = Assert.Single(served.ItemDescriptions.ItemDescriptions, item => item.GameAssetId == node.CharacterSkillId);
            Assert.Equal(("CharacterSkill", node.MaxLevel, true, true), (skill.ItemType, skill.MaxAmount, skill.Stackable, skill.Unique));
        });
        Assert.Single(served.ItemDescriptions.ItemDescriptions, item => item.GameAssetId == PointsItem);
        LevelGroup levels = Assert.Single(served.LevelGroups.Groups, group => group.TrackingItemId == SyntheticHost.Data.Experience.ItemAssetId);
        Assert.All(levels.Levels, level =>
        {
            OfferRewardedItem reward = Assert.Single(level.Reward.RewardedItems);
            Assert.Equal((PointsItem, 1), (reward.GameAssetId, reward.Amount));
        });
    }

    // A player's skills are shown as items but never owned: an offer that asks for one could not be bought.
    [Fact]
    public void An_offer_that_requires_a_skill_or_skill_points_stops_the_launch()
    {
        string directory = Path.Combine(_database.Directory, "offers");
        OfferDescription offer = SyntheticHost.Content(directory).TraderOffers[0];
        Assert.All([SyntheticSkills.Strength.AssetId, PointsItem], required =>
        {
            OfferDescription asking = offer with { RequiredItems = [new OfferRequirement(required, 1)] };
            File.WriteAllText(Path.Combine(directory, AresContent.TraderOffersFile), JsonSerializer.Serialize(new[] { asking }, BackendJson.Options));
            Assert.Contains("requires an item that is not served",
                Assert.Throws<AresContentException>(() => SyntheticHost.CatalogOf(AresContent.Load(directory))).Message, StringComparison.Ordinal);
        });
    }

    [RealDataFact]
    public void The_games_skills_and_skill_points_are_each_described_once()
    {
        InventoryCatalog catalog = TestCatalog.Real;
        ILookup<long, ItemDescription> served = catalog.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions.ToLookup(item => item.GameAssetId);

        Assert.All(catalog.Skills.Tree.Table.Nodes.Select(node => node.CharacterSkillId).Append(TestCatalog.Data.Names.SkillPoints.AssetId), skill => Assert.Single(served[skill]));
    }

    [Fact]
    public async Task The_menu_unlocks_a_skill_takes_it_into_a_raid_and_resets_it_after()
    {
        await using HostHarness host = HostHarness.Synthetic();
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        InventoryStore store = host.HostInventory();
        store.SetExperience(Levels.Totals[1]);
        store.AddItem(SyntheticHost.Data.Names.Coins.TechnicalName, s_now, SyntheticHost.SkillResetCoins);

        HttpResponseMessage unlocked = await host.Post("/v1/pioneer/skill-tree/upgrade-skill", new { nodeId = SyntheticSkills.StrengthNode }, bearer);
        Assert.Equal(HttpStatusCode.OK, unlocked.StatusCode);
        JsonElement created = Assert.Single((await HostHarness.Json(unlocked)).GetProperty("changeset").GetProperty("items").GetProperty("created").EnumerateArray());
        Assert.Equal(SyntheticSkills.Strength.AssetId, created.GetProperty("gameAssetId").GetInt64());
        HttpResponseMessage refused = await host.Post("/v1/pioneer/skill-tree/upgrade-skill", new { nodeId = SyntheticSkills.WhistleNode }, bearer);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("\"refused_skill_change\":\"upgrade\"", host.Log, StringComparison.Ordinal);

        await host.Post("/v1/shared/social/party/v2/create", new { });
        string ticket = await host.StartMatch(bearer);
        Assert.Equal(HttpStatusCode.OK, (await host.Post("/v1/shared/match/status", new { ticketId = ticket }, bearer)).StatusCode);
        PlayerLoadout loadout = Assert.Single(host.Raid.LastRequest!.Loadouts!);
        Assert.Equal([new SkillRank(SyntheticSkills.Strength.AssetId, 1)], loadout.Skills);
        Assert.Equal(HttpStatusCode.Conflict, (await host.Post("/v1/pioneer/skill-tree/upgrade-skill", new { nodeId = SyntheticSkills.StrengthNode }, bearer)).StatusCode);

        // The refund settles the finished raid first, as every inventory change does.
        host.Raid.Results = [new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost, [])];
        HttpResponseMessage reset = await host.Post("/v1/pioneer/skill-tree/refund", new { }, bearer);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.Equal((0, 2), (store.Skills.Ranks.Count, store.Skills.PointsLeft));
    }

    [Fact]
    public async Task The_client_is_told_the_reset_price_and_what_a_field_repair_restores()
    {
        await using HostHarness host = HostHarness.Synthetic();
        await host.InitializeAsync();

        Dictionary<string, string?> settings = (await host.GetJson("/v1/shared/game-settings")).GetProperty("entries").EnumerateArray()
            .ToDictionary(entry => entry.GetProperty("key").GetString()!, entry => entry.GetProperty("value").GetString());

        Assert.Equal("50", settings["skill_refund_coin_cost"]);
        Assert.Equal("0.5", settings["in_round_repair_durability_reward_multiplier"]);
    }

    [Fact]
    public void The_manifest_keeps_the_flags_the_raids_count_on_and_lets_the_operator_turn_resets_field_repairs_and_weapon_skins_off()
    {
        const string Revamp = "gameflags.enable_skilltree_revamp";
        const string Wind = "gameflags.turbulence_variable_wind_intensity";
        const string Hatches = "gameflags.extractor_cycle_exposure";
        const string Scramble = "gameflags.sprint_sustained_scramble";
        const string Resets = "gameflags.enable_skilltree_reset_ui";
        const string Repairs = "gameflags.field_repair";
        const string Skins = "gameflags.enable_weapon_skins";
        Assert.Equal(("true", "true", "true", "true", "true", "true", "true"), Flags([]));
        Assert.Equal(("true", "true", "true", "true", "false", "false", "false"), Flags(new Dictionary<string, bool>
        {
            ["enable_skilltree_revamp"] = false,
            ["turbulence_variable_wind_intensity"] = false,
            ["extractor_cycle_exposure"] = false,
            ["sprint_sustained_scramble"] = false,
            ["enable_skilltree_reset_ui"] = false,
            ["field_repair"] = false,
            ["enable_weapon_skins"] = false,
        }));
        return;

        (string Revamp, string Wind, string Hatches, string Scramble, string Resets, string Repairs, string Skins) Flags(Dictionary<string, bool> operatorFlags)
        {
            HostSettings settings = new()
            {
                PublicOrigin = "http://127.0.0.1:18080",
                IdentityKey = new byte[32],
                ArchiveKeys = ArchiveKeys.Parse(ArchiveKeysTests.DummyFile),
                MongoDbUri = TestDatabase.ConnectionUri,
                StashUpgrades = StashUpgradePrices.Of(ShippedContent.Value.Stash),
                ClientFeatureFlags = operatorFlags,
            };
            IdentityService identity = new(settings, new AccountDirectory(_database.Store, TimeProvider.System), TimeProvider.System);
            IReadOnlyDictionary<string, string> body = identity.Manifest(new ManifestRequest(null, null, null, null, null, null), "").NonPartitioningBody;
            return (body[Revamp], body[Wind], body[Hatches], body[Scramble], body[Resets], body[Repairs], body[Skins]);
        }
    }

    [Fact]
    public void The_console_shows_and_resets_a_players_skills()
    {
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        using PlayerRegistry players = new(_database.Store, accounts, _catalog, new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));
        InventoryStore store = players.Find(TestDatabase.UserId)!.Inventory;
        store.SetExperience(Levels.Totals[2]);
        Spend(store, SyntheticSkills.StrengthNode, SyntheticSkills.StrengthNode);

        console.ExecuteCommand("skills tester", () => { });
        string ticket = Guid.NewGuid().ToString("D");
        store.Reserve(ticket);
        console.ExecuteCommand("skills tester reset", () => { });
        Assert.Equal(1, store.Skills.PointsLeft);
        store.Release(ticket);
        console.ExecuteCommand("skills tester reset", () => { });
        console.ExecuteCommand("skills tester give", () => { });
        console.ExecuteCommand("skills nobody", () => { });

        string log = output.ToString();
        Assert.Contains("tester has 1 skills and 1 points left.", log, StringComparison.Ordinal);
        Assert.Contains($"{SyntheticSkills.Strength.DisplayName}: 2", log, StringComparison.Ordinal);
        Assert.Contains("tester is in a raid with these skills.", log, StringComparison.Ordinal);
        Assert.Contains("Took back 2 points. tester now has 3 to spend.", log, StringComparison.Ordinal);
        Assert.Contains("Use skills <account> [reset].", log, StringComparison.Ordinal);
        Assert.Contains("No account nobody.", log, StringComparison.Ordinal);
        Assert.Empty(store.Skills.Ranks);
    }

    private static ItemChanges Changes(ServiceReply reply)
    {
        Assert.Equal(200, reply.StatusCode);
        return Assert.IsType<InventoryOperationsResponse>(reply.Body).Changeset.Items;
    }

    private static void Spend(InventoryStore store, params long[] nodes) => Assert.All(nodes, node => Assert.Equal(200, store.UpgradeSkill(node).StatusCode));

    private static long Amount(InventoryStore store, long assetId) => store.Snapshot.Items.Where(item => item.GameAssetId == assetId).Sum(item => item.Amount);

    private static void SetCoins(InventoryStore store, long coins) => store.AddItem(SyntheticHost.Data.Names.Coins.TechnicalName, s_now, coins - Amount(store, CoinsItem));

    private InventoryStore Create(int level = 0, InventoryCatalog? catalog = null)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog ?? _catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        if (level > 0)
        {
            store.SetExperience(Levels.Totals[level - 1]);
        }

        return store;
    }
}
