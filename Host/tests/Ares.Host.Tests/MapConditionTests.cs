using System.Text.Json;
using Ares.Common.CommandLine;
using Ares.Common.Game.Content;
using Ares.Common.Game.Raids;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Matchmaking;
using Ares.Structs.Backend.Accounts;
using Ares.Structs.Backend.Matchmaking;

namespace Ares.Host.Tests;

/// <summary>Map conditions from the menu to the raid: what the client is told, and what the raid is started with.</summary>
public sealed class MapConditionTests
{
    private const long Hour = 3600;
    private const string Dam = "TheDam";
    private const string OptionalDam = "TheDam_MapCondition";
    private const string Night = "NightRaid";
    private const string Harvest = "HarvestSeason";

    private static readonly GameDataSet s_data = SyntheticGameData.Create();

    /// <summary>Every map condition of the shipped schedule, with one of the scenarios that have it.</summary>
    public static TheoryData<string, string> Shipped() => [.. Offers().DistinctBy(offer => offer.Condition).Select(offer => (offer.Scenario, offer.Condition))];

    [Fact]
    public void Conditions_take_turns_by_the_clock_and_the_client_is_told_a_day_ahead()
    {
        RaidScenarios scenarios = Scenarios(Schedule([null, Harvest], [Night, Harvest]), null);

        MapConditions regular = Conditions(scenarios, Dam, 10 * Hour + 5);
        MapConditions optional = Conditions(scenarios, OptionalDam, 10 * Hour + 5);

        Assert.False(regular.IsOptIn);
        Assert.Equal(12, regular.ConditionSettings.Count);
        Assert.Equal(new MapConditionSetting(Harvest, 11 * Hour, Hour, -102), regular.ConditionSettings[0]);
        Assert.Equal(new MapConditionSetting(Harvest, 13 * Hour, Hour, -102), regular.ConditionSettings[1]);
        Assert.True(optional.IsOptIn);
        Assert.Equal([new MapConditionSetting(Night, 10 * Hour, Hour, 101), new MapConditionSetting(Harvest, 11 * Hour, Hour, -102)], optional.ConditionSettings.Take(2));

        MapConditionTurns turns = scenarios.Find(Dam)!.Conditions!;
        Assert.Null(turns.At(DateTimeOffset.FromUnixTimeSeconds(11 * Hour - 1)));
        Assert.Equal(Harvest, turns.At(DateTimeOffset.FromUnixTimeSeconds(11 * Hour))?.Key);
        Assert.Null(turns.At(DateTimeOffset.FromUnixTimeSeconds(12 * Hour)));
    }

    [Fact]
    public void A_daily_shift_repeats_the_last_turn_of_a_day_and_the_client_gets_the_times_in_UTC()
    {
        // Midnight is at 22:00 UTC. The turns from 20:00 on: Night Raid, none, none again, Night Raid.
        MapConditionSchedule schedule = Schedule([], [Night, null]) with { Clock = new MapConditionClock(TimeSpan.FromHours(1), 1, TimeSpan.FromHours(2)) };
        RaidScenarios scenarios = Scenarios(schedule, null);

        MapConditionTurns turns = scenarios.Find(OptionalDam)!.Conditions!;
        Assert.Equal([Night, null, null, Night], Enumerable.Range(20, 4).Select(hour => turns.At(DateTimeOffset.FromUnixTimeSeconds(hour * Hour))?.Key));
        Assert.Equal([20 * Hour, 23 * Hour, 25 * Hour], Conditions(scenarios, OptionalDam, 20 * Hour + 5).ConditionSettings.Take(3).Select(setting => setting.StartTime));
    }

    [Fact]
    public void A_condition_off_the_rotation_comes_only_when_chosen()
    {
        MapConditionSchedule schedule = new(new MapConditionClock(TimeSpan.FromHours(1)),
            new Dictionary<string, MapConditionRotations> { [Dam] = new([null, Harvest], [], [Night]) });

        Assert.Equal([Dam], Scenarios(schedule, null).All.Select(scenario => scenario.Name));
        Assert.Equal([new MapConditionSetting(Night, 0, 0, 101)], Conditions(Scenarios(schedule, [Night]), OptionalDam, 5).ConditionSettings);
    }

    [Fact]
    public void Chosen_conditions_are_always_in_force_on_the_maps_that_have_them()
    {
        RaidScenarios scenarios = Scenarios(Schedule([null, Harvest], [Night, null]), ["nightraid"]);

        Assert.Equal([Dam, OptionalDam], scenarios.All.Select(scenario => scenario.Name));
        Assert.Null(scenarios.Find(Dam)!.Conditions);
        Assert.Equal([new MapConditionSetting(Night, 0, 0, 101)], Conditions(scenarios, OptionalDam, 5).ConditionSettings);
        Assert.Equal(["TheDam", "TheDam"], scenarios.All.Select(scenario => scenario.Menu.Parameters.MapName));
    }

    [Fact]
    public void No_condition_leaves_only_plain_raids()
    {
        RaidScenarios scenarios = Scenarios(Schedule([Harvest], [Night]), []);

        RaidScenario only = Assert.Single(scenarios.All);
        Assert.Null(only.Conditions);
        Assert.Empty(only.MenuAt(DateTimeOffset.UnixEpoch).GameSettings.MapConditions.ConditionSettings);
    }

    [Fact]
    public void Unknown_maps_and_conditions_are_refused()
    {
        MapConditionSchedule schedule = Schedule([Harvest], []);

        Assert.Contains("no map of map-conditions.json has NightRaid; they have HarvestSeason",
            Assert.Throws<CommandLineException>(() => Scenarios(schedule, [Night])).Message, StringComparison.Ordinal);
        Assert.Contains("TheDam: the game data has no map condition Drizzle",
            Assert.Throws<AresContentException>(() => Scenarios(Schedule([], ["Drizzle"]), null)).Message, StringComparison.Ordinal);
        Assert.Contains("no raid map Atlantis", Assert.Throws<AresContentException>(() => Scenarios(schedule with
        {
            Maps = new Dictionary<string, MapConditionRotations> { ["Atlantis"] = new([], [], []) },
        }, null)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Game_data_without_conditions_offers_plain_raids_unless_the_operator_asks_for_one()
    {
        GameDataSet old = new SyntheticGameData().With(content => content with { MapConditions = [] }).Build();
        MapConditionSchedule schedule = Schedule([Harvest], [Night]);

        Assert.Null(MapConditionPlan.Of(old, schedule, null).Optional(Dam));
        Assert.Contains("extract it again", Assert.Throws<CommandLineException>(() => MapConditionPlan.Of(old, schedule, [Night])).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_ticket_keeps_the_condition_it_was_started_with_and_an_optional_raid_needs_one()
    {
        // A minute before the turn of NightRaid.
        Clock clock = new(DateTimeOffset.FromUnixTimeSeconds((1_800_000_000 / (2 * Hour) * 2 * Hour) + Hour - 60));
        await using HostHarness host = HostHarness.SyntheticWith(null, clock);
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        await host.Post("/v1/shared/social/party/v2/create", new { });

        HttpResponseMessage early = await Start(host, OptionalDam, bearer);
        clock.Now += TimeSpan.FromMinutes(1);
        JsonElement ticket = await HostHarness.Json(await Start(host, OptionalDam, bearer));
        clock.Now += TimeSpan.FromHours(1);
        await host.Post("/v1/shared/match/status", new { ticketId = ticket.GetProperty("ticketId").GetString() }, await host.SignIn());

        Assert.Contains("map_condition_not_active", await early.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal((OptionalDam, Night), (host.Raid.LastRequest!.ScenarioName, host.Raid.LastRequest.MapCondition));
        Assert.Equal(new RaidQueue(OptionalDam, Night), Assert.Single(host.Starter.Queues));
    }

    [Fact]
    public async Task A_ticket_left_behind_does_not_bring_back_the_condition_of_an_earlier_turn()
    {
        // The Dam's regular raid is a plain one, then HarvestSeason for an hour.
        Clock clock = new(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000 / (2 * Hour) * 2 * Hour));
        await using HostHarness host = HostHarness.SyntheticWith(null, clock);
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        await host.Post("/v1/shared/social/party/v2/create", new { });

        string? left = (await HostHarness.Json(await Start(host, Dam, bearer))).GetProperty("ticketId").GetString();
        string? again = (await HostHarness.Json(await Start(host, Dam, bearer))).GetProperty("ticketId").GetString();
        clock.Now += TimeSpan.FromHours(1);
        bearer = await host.SignIn();
        string? next = (await HostHarness.Json(await Start(host, Dam, bearer))).GetProperty("ticketId").GetString();
        await host.Post("/v1/shared/match/status", new { ticketId = next }, bearer);

        Assert.Equal(left, again);
        Assert.NotEqual(left, next);
        Assert.Equal((next, Harvest), (host.Raid.LastRequest!.TicketId, host.Raid.LastRequest.MapCondition));
    }

    [Fact]
    public async Task A_party_gets_the_condition_of_the_leaders_ticket()
    {
        await using HostHarness host = HostHarness.SyntheticWith([Harvest], TimeProvider.System);
        await host.InitializeAsync();
        (string leader, string member) = await Party(host);

        string? ticketId = (await HostHarness.Json(await Start(host, Dam, leader))).GetProperty("ticketId").GetString();
        await host.Post("/v1/shared/match/confirmPartyMatch", new { ticketId }, member);
        await host.Post("/v1/shared/match/status", new { ticketId }, leader);

        Assert.Equal([Harvest], [host.Raid.LastRequest!.MapCondition]);
        Assert.Equal(2, host.Raid.LastRequest.PartyMemberIds.Count);
    }

    [Fact]
    public async Task A_party_ticket_left_behind_is_the_leaders_to_start_again_with_the_condition_in_force()
    {
        // The Dam's regular raid is a plain one, then HarvestSeason for an hour.
        Clock clock = new(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000 / (2 * Hour) * 2 * Hour) + TimeSpan.FromMinutes(59));
        await using HostHarness host = HostHarness.SyntheticWith(null, clock);
        await host.InitializeAsync();
        (string leader, string member) = await Party(host);

        string? left = (await HostHarness.Json(await Start(host, Dam, leader))).GetProperty("ticketId").GetString();
        await host.Post("/v1/shared/match/confirmPartyMatch", new { ticketId = left }, member);
        clock.Now += TimeSpan.FromMinutes(1);
        string? kept = (await HostHarness.Json(await Start(host, Dam, member))).GetProperty("ticketId").GetString();
        string? next = (await HostHarness.Json(await Start(host, Dam, leader))).GetProperty("ticketId").GetString();
        await host.Post("/v1/shared/match/confirmPartyMatch", new { ticketId = next }, member);
        await host.Post("/v1/shared/match/status", new { ticketId = next }, leader);

        Assert.Equal(left, kept);
        Assert.NotEqual(left, next);
        Assert.Equal((next, Harvest, 2), (host.Raid.LastRequest!.TicketId, host.Raid.LastRequest.MapCondition, host.Raid.LastRequest.PartyMemberIds.Count));
    }

    [Fact]
    public async Task Free_loadout_is_refused_for_condition_that_forbids_it_and_allowed_otherwise()
    {
        await using HostHarness host = HostHarness.SyntheticWith([Night], TimeProvider.System);
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        await host.Post("/v1/shared/social/party/v2/create", new { }, bearer);
        await host.Post("/v1/shared/set-persistent-player-keys",
            new { persistentPlayerKeys = new[] { new { key = MatchmakingPreferenceKeys.SearchSettings, value = "{\"generatedLoadout\":true}" } } }, bearer);

        HttpResponseMessage refused = await Start(host, OptionalDam, bearer);
        HttpResponseMessage allowed = await Start(host, Dam, bearer);

        Assert.Contains("free_loadout_not_allowed", await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(System.Net.HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Party_with_one_free_loadout_member_is_refused_for_condition_that_forbids_it()
    {
        await using HostHarness host = HostHarness.SyntheticWith([Night], TimeProvider.System);
        await host.InitializeAsync();
        (string leader, string member) = await Party(host);
        await host.Post("/v1/shared/set-persistent-player-keys",
            new { persistentPlayerKeys = new[] { new { key = MatchmakingPreferenceKeys.SearchSettings, value = "{\"generatedLoadout\":true}" } } }, member);

        HttpResponseMessage refused = await Start(host, OptionalDam, leader);

        Assert.Contains("free_loadout_not_allowed", await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [RealDataFact]
    public void A_chosen_condition_none_of_the_offered_maps_has_is_found()
    {
        // The Hidden Bunker is on Spaceport.
        GameDataSet data = RealGameData.Require();
        string[] chosen = ["hiddenbunker", Night];
        MapConditionPlan plan = MapConditionPlan.Of(data, ShippedContent.Value.MapConditions, chosen);

        Assert.Equal(["hiddenbunker"], RaidScenarios.Of(data, plan, Dam).WithoutMap(chosen));
        Assert.Empty(RaidScenarios.Of(data, plan).WithoutMap(chosen));
    }

    [RealDataFact]
    public void Every_map_offers_the_conditions_of_the_shipped_schedule()
    {
        GameDataSet data = RealGameData.Require();
        RaidScenarios scenarios = RaidScenarios.Of(data, MapConditionPlan.Of(data, ShippedContent.Value.MapConditions, null));

        Assert.Equal(data.RaidMaps.Length * 2, scenarios.All.Count);
        Assert.Equal(Offers().Order(), scenarios.All.SelectMany(scenario =>
            scenario.Conditions?.Conditions.Select(condition => (scenario.Name, condition.Key)) ?? []).Order());

        // What sets these apart is not built, so no map offers them.
        Assert.Equal(Offers().Select(offer => offer.Condition).Distinct().Order(StringComparer.Ordinal),
            data.MapConditions.Keys.Except(["CacheThemAll", "HuskusPocus"]).Order(StringComparer.Ordinal));
    }

    [RealDataTheory]
    [MemberData(nameof(Shipped))]
    public async Task Every_shipped_condition_is_in_the_menu_and_starts_a_raid_of_its_own(string scenario, string condition)
    {
        await using HostHarness host = HostHarness.With([condition]);
        await host.InitializeAsync();
        string bearer = await host.SignIn();
        await host.Post("/v1/shared/social/party/v2/create", new { });

        JsonElement menu = await HostHarness.Json(await host.Post("/v1/shared/scenarios", new { }));
        JsonElement entry = menu.GetProperty("matchmakingScenarios").EnumerateArray().Single(item => item.GetProperty("name").GetString() == scenario);
        JsonElement conditions = entry.GetProperty("pioneerSettings").GetProperty("mapConditions");
        JsonElement ticket = await HostHarness.Json(await Start(host, scenario, bearer));
        await host.Post("/v1/shared/match/status", new { ticketId = ticket.GetProperty("ticketId").GetString() }, bearer);

        Assert.Equal(scenario.EndsWith(ScenarioNames.OptionalSuffix, StringComparison.Ordinal), conditions.GetProperty("isOptIn").GetBoolean());
        JsonElement setting = Assert.Single(conditions.GetProperty("conditionSettings").EnumerateArray());
        Assert.Equal(RealGameData.Require().MapConditions[condition].AssetId, setting.GetProperty("conditionAssetId").GetInt64());
        Assert.Equal((scenario, condition), (host.Raid.LastRequest!.ScenarioName, host.Raid.LastRequest.MapCondition));
        Assert.Equal(new RaidQueue(scenario, condition), Assert.Single(host.Starter.Queues));
    }

    private static IEnumerable<(string Scenario, string Condition)> Offers() => ShippedContent.Value.MapConditions.Maps.SelectMany(map =>
        map.Value.Regular.OfType<string>().Select(name => (map.Key, name))
            .Concat(map.Value.Optional.OfType<string>().Select(name => (map.Key + ScenarioNames.OptionalSuffix, name))).Distinct());

    // Signs in a party of two whose member is ready.
    private static async Task<(string Leader, string Member)> Party(HostHarness host)
    {
        string leader = await host.SignIn();
        (Account member, string memberBearer) = await host.CreateAccount("member");
        JsonElement party = await HostHarness.Json(await host.Post("/v1/shared/social/party/v2/create", new { }, leader));
        await host.Post("/v1/shared/social/party/v2/create", new { }, memberBearer);
        await host.Post("/v1/shared/social/party/invite", new { target_tenancy_user_id = member.UserId }, leader);
        await host.Post("/v1/shared/social/party/v2/join", new { party_id = party.GetProperty("party").GetProperty("party_id").GetString() }, memberBearer);
        await host.Post("/v1/shared/social/party/set-ready-for-matchmaking", new { is_ready = true }, memberBearer);
        return (leader, memberBearer);
    }

    private static Task<HttpResponseMessage> Start(HostHarness host, string scenario, string bearer) =>
        host.Post("/v1/shared/match/start", new { matchmakingScenario = scenario }, bearer);

    private static MapConditionSchedule Schedule(string?[] regular, string?[] optional) =>
        new(new MapConditionClock(TimeSpan.FromHours(1)), new Dictionary<string, MapConditionRotations> { [Dam] = new(regular, optional, []) });

    private static RaidScenarios Scenarios(MapConditionSchedule schedule, IReadOnlyList<string>? allowed) =>
        RaidScenarios.Of(s_data, MapConditionPlan.Of(s_data, schedule, allowed));

    private static MapConditions Conditions(RaidScenarios scenarios, string name, long now) =>
        scenarios.Find(name)!.MenuAt(DateTimeOffset.FromUnixTimeSeconds(now)).GameSettings.MapConditions;

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
