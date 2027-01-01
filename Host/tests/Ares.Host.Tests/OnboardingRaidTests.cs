using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Plugins;
using Ares.Structs.Backend.Accounts;
using Ares.Structs.Backend.Matchmaking;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>The onboarding raid: who may start it, that its player is alone in it and starts it over, and what it leaves in the inventory.</summary>
public sealed class OnboardingRaidTests : IAsyncLifetime
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly HostHarness _host = HostHarness.Synthetic();

    private AccountStore Settings => _host.Players.Find(TestDatabase.UserId)!.Settings;

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task Only_an_account_in_its_first_start_may_start_it_and_nobody_sees_it_among_the_maps()
    {
        await _host.Post("/v1/shared/social/party/v2/create", new { });

        HttpResponseMessage refused = await Start();
        Settings.BeginFirstStart();
        HttpResponseMessage started = await Start();
        string listed = await (await _host.Post(MatchmakingPaths.Scenarios, new { })).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal((HttpStatusCode.BadRequest, "unknown_local_scenario"), (refused.StatusCode, await Error(refused)));
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        Assert.Contains(ScenarioNames.TheDam, listed, StringComparison.Ordinal);
        Assert.DoesNotContain(ScenarioNames.Onboarding, listed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_takes_no_squad()
    {
        Settings.BeginFirstStart();
        (Account member, string memberBearer) = await _host.CreateAccount("member");
        JsonElement party = await HostHarness.Json(await _host.Post("/v1/shared/social/party/v2/create", new { }));

        HttpResponseMessage pair = await _host.Post(MatchmakingPaths.MatchStart, new { matchmakingScenario = ScenarioNames.Onboarding, preferredSquadSize = 2 });
        await _host.Post("/v1/shared/social/party/invite", new { target_tenancy_user_id = member.UserId });
        await _host.Post("/v1/shared/social/party/v2/create", new { }, memberBearer);
        await _host.Post("/v1/shared/social/party/v2/join", new { party_id = party.GetProperty("party").GetProperty("party_id").GetString() }, memberBearer);
        await _host.Post("/v1/shared/social/party/set-ready-for-matchmaking", new { is_ready = true }, memberBearer);
        HttpResponseMessage withMember = await Start();

        Assert.Equal((HttpStatusCode.BadRequest, "invalid_local_squad_size"), (pair.StatusCode, await Error(pair)));
        Assert.Equal((HttpStatusCode.Conflict, "local_party_too_large"), (withMember.StatusCode, await Error(withMember)));
        Assert.Empty(_host.Starter.Started);
    }

    [Fact]
    public async Task Its_player_goes_in_with_nothing_even_with_a_free_loadout_selected_and_cannot_reconnect()
    {
        InventoryStore store = _host.HostInventory();
        Equip(store);
        Settings.BeginFirstStart();
        Assert.Null(Settings.SetKeys([new PersistentPlayerKeyWrite(MatchmakingPreferenceKeys.SearchSettings, """{"generatedLoadout":true}""")]).Error);

        (_, string state) = await Enter();
        PlayerActivityResponse activity = await _host.Players.Find(TestDatabase.UserId)!.Matchmaking.ActivityAsync(TestContext.Current.CancellationToken);

        Assert.Equal((MatchStates.Completed, new RaidQueue(ScenarioNames.Onboarding, null)), (state, Assert.Single(_host.Starter.Queues)));
        Assert.Equal((ScenarioNames.Onboarding, null), (_host.Raid.LastRequest!.ScenarioName, _host.Raid.LastRequest.MapCondition));
        PlayerLoadout loadout = Assert.Single(_host.Raid.LastRequest.Loadouts!);
        Assert.DoesNotContain(loadout.Items, item => item.InstanceId == "own-duck");
        Assert.Empty(loadout.Quests);
        Assert.Equal((PlayerActivityStates.InMatch, false), (activity.CurrentState, activity.ScenarioMetadata.AllowReconnects));
        Assert.Equal("own-duck", Assert.Single(store.Inventory.Loadout.Backpack.Items).InstanceId);
    }

    [Theory]
    [InlineData(ScenarioNames.Onboarding, true)]
    [InlineData(ScenarioNames.TheDam, true)]
    [InlineData(ScenarioNames.TheDam, false)]
    public async Task A_player_who_left_it_starts_over_and_the_old_raid_ends(string next, bool stillFirstStart)
    {
        InventoryStore store = _host.HostInventory();
        Settings.BeginFirstStart();
        (string left, _) = await Enter();
        if (!stillFirstStart)
        {
            Settings.SkipFirstStart();
        }

        (string ticket, string state) = await Enter(next);

        Assert.NotEqual(left, ticket);
        Assert.Equal(MatchStates.Completed, state);
        Assert.Equal(1, _host.Starter.Stopped);
        Assert.Equal([ScenarioNames.Onboarding, next], _host.Starter.Queues.Select(queue => queue.Scenario));
        Assert.Equal((ticket, next == ScenarioNames.Onboarding ? ticket : null), (store.ReservedTicketId, store.ReservedOnboardingTicketId));
        Assert.Contains("\"local_matchmaking\":\"onboarding_left\"", _host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_player_who_left_it_for_a_partys_raid_gets_into_that_one()
    {
        InventoryStore store = _host.HostInventory();
        Settings.BeginFirstStart();
        await Enter();
        (_, string leaderBearer) = await _host.CreateAccount("leader");
        JsonElement party = await HostHarness.Json(await _host.Post("/v1/shared/social/party/v2/create", new { }, leaderBearer));
        await _host.Post("/v1/shared/social/party/invite", new { target_tenancy_user_id = TestDatabase.UserId }, leaderBearer);
        await _host.Post("/v1/shared/social/party/v2/join", new { party_id = party.GetProperty("party").GetProperty("party_id").GetString() });
        await _host.Post("/v1/shared/social/party/set-ready-for-matchmaking", new { is_ready = true });
        string ticket = await _host.StartMatch(leaderBearer);

        Assert.Equal(HttpStatusCode.OK, (await _host.Post(MatchmakingPaths.ConfirmPartyMatch, new { ticketId = ticket })).StatusCode);
        JsonElement status = await HostHarness.Json(await _host.Post(MatchmakingPaths.MatchStatus, new { ticketId = ticket }));

        Assert.Equal(MatchStates.Completed, status.GetProperty("matchState").GetString());
        Assert.Equal((ticket, null), (store.ReservedTicketId, store.ReservedOnboardingTicketId));
        Assert.Equal(1, _host.Starter.Stopped);
    }

    [Fact]
    public async Task A_player_who_left_it_starts_over_even_when_the_old_raid_does_not_answer()
    {
        Settings.BeginFirstStart();
        (string left, _) = await Enter();
        _host.Raid.StatusUnavailable = true;

        Assert.NotEqual(left, (await Enter()).Ticket);

        Assert.Equal(1, _host.Starter.Stopped);
    }

    [Fact]
    public async Task A_start_while_it_still_waits_for_a_raid_keeps_the_ticket()
    {
        _host.Starter.SetReady(false);
        Settings.BeginFirstStart();
        (string waiting, string state) = await Enter();

        Assert.Equal((MatchStates.Matching, waiting), (state, (await Enter()).Ticket));
        Assert.Equal((1, 0), (_host.Starter.Started.Count, _host.Starter.Stopped));
    }

    [Fact]
    public async Task What_was_extracted_is_kept_and_the_raid_never_starts_again()
    {
        InventoryStore store = _host.HostInventory();
        Settings.BeginFirstStart();
        (string ticket, _) = await Enter();
        _host.Raid.Results = [Extracted(store, ticket)];

        await _host.GetJson("/v1/pioneer/inventory");

        Assert.Null(store.ReservedTicketId);
        Assert.Contains(store.Inventory.Stash.Items, item => item.InstanceId == "found-duck");
        _host.Raid.Results = null;
        HttpResponseMessage again = await Start();
        Assert.Equal((HttpStatusCode.BadRequest, "unknown_local_scenario"), (again.StatusCode, await Error(again)));

        // The rest of the first start goes on: the client learns that this step is done and no other.
        AccountStore loaded = new(_host.Database.Store, TestDatabase.UserId);
        Assert.Equal((true, false), (loaded.HasFirstStart, loaded.HasOnboardingRaid));
        Assert.Equal("true", loaded.GetKeys().Single(key => key.Key == PersistentPlayerKeyNames.FirstStartupExtracted).Value);
        Assert.DoesNotContain(loaded.GetKeys(), key => key.Key is PersistentPlayerKeyNames.CharacterCreatorSeen or PersistentPlayerKeyNames.FirstStartupDone);
        Assert.Equal(HttpStatusCode.OK, (await Start(ScenarioNames.TheDam)).StatusCode);

        // The operator can send the player there again.
        Settings.BeginFirstStart();
        Assert.True(Settings.HasOnboardingRaid);
    }

    /// <summary>Back in the menu the client asks for its keys first, and starts the raid again when they do not say that it extracted.</summary>
    [Fact]
    public async Task The_keys_the_client_reads_first_tell_that_it_extracted()
    {
        InventoryStore store = _host.HostInventory();
        Settings.BeginFirstStart();
        (string ticket, _) = await Enter();
        Assert.DoesNotContain(PersistentPlayerKeyNames.FirstStartupExtracted, await Keys());
        _host.Raid.Results = [Extracted(store, ticket)];

        Assert.Contains(PersistentPlayerKeyNames.FirstStartupExtracted, await Keys());
        Assert.Contains(store.Inventory.Stash.Items, item => item.InstanceId == "found-duck");
        return;

        async Task<string> Keys() => (await HostHarness.Json(await _host.Post("/v1/shared/get-persistent-player-keys", new { }))).GetRawText();
    }

    [Theory]
    [InlineData(RaidOutcomes.Lost)]
    [InlineData(RaidOutcomes.Returned)]
    public async Task A_player_who_did_not_extract_starts_over_with_nothing_saved(string outcome)
    {
        InventoryStore store = _host.HostInventory();
        Settings.BeginFirstStart();
        (string ticket, _) = await Enter();
        _host.Raid.Results = [Extracted(store, ticket) with { Outcome = outcome, Items = [] }];

        await _host.GetJson("/v1/pioneer/inventory");

        Assert.Null(store.ReservedTicketId);
        Assert.DoesNotContain(store.Inventory.Stash.Items, item => item.InstanceId == "found-duck");
        _host.Raid.Results = null;
        Assert.True(Settings.HasOnboardingRaid);
        Assert.NotEqual(ticket, (await Enter()).Ticket);
    }

    [Fact]
    public void An_account_without_a_first_start_never_has_the_raid()
    {
        IReadOnlyList<PersistentPlayerKey> before = Settings.GetKeys();

        Settings.FinishOnboardingRaid();

        Assert.False(Settings.HasOnboardingRaid);
        Assert.Equal(before, Settings.GetKeys());
    }

    [Theory]
    [InlineData(RaidOutcomes.Extracted)]
    [InlineData(RaidOutcomes.Lost)]
    [InlineData(RaidOutcomes.Returned)]
    public void It_is_no_raid_of_the_player_and_takes_nothing_from_them(string outcome)
    {
        List<string> asked = [];
        InventoryStore store = Store(new Asked(asked) { Plugin = new PluginDataTests.NamedContext("tested") });
        Equip(store);
        PlayerInventory before = store.Inventory;
        string ticket = Guid.NewGuid().ToString("D");
        store.ReserveOnboarding(ticket);

        RaidResult result = Extracted(store, ticket);
        Assert.Equal(RaidSettlement.Saved, store.Settle(outcome == RaidOutcomes.Extracted ? result : result with { Outcome = outcome, Items = [] }, s_now));

        PlayerInventory after = store.Inventory;
        IEnumerable<string> found = outcome == RaidOutcomes.Extracted ? ["found-duck"] : [];
        Assert.Equal(before.Stash.Items.Select(item => item.InstanceId).Concat(found), after.Stash.Items.Select(item => item.InstanceId));
        // Everything but the stash is as it was: the equipped loadout, experience, rounds, quests and Scrappy.
        Assert.Equal(Text(before), Text(after with { Revision = before.Revision, Stash = before.Stash }));
        Assert.Empty(asked);
    }

    [Fact]
    public void Its_reservation_is_found_again_and_blocks_other_tickets()
    {
        InventoryStore store = Store(plugin: null);
        Equip(store);
        string ticket = Guid.NewGuid().ToString("D");

        PlayerLoadout reserved = store.ReserveOnboarding(ticket);

        InventoryStore loaded = new(_host.Database.Store, TestDatabase.UserId, _host.Catalog);
        Assert.Equal(ticket, loaded.ReservedOnboardingTicketId);
        Assert.Equal(reserved.Items.Select(item => item.InstanceId), loaded.ReserveOnboarding(ticket).Items.Select(item => item.InstanceId));
        Assert.Throws<InvalidOperationException>(() => loaded.ReserveOnboarding(Guid.NewGuid().ToString("D")));
        loaded.Release(ticket);
        loaded.Reserve(ticket);
        Assert.Null(loaded.ReservedOnboardingTicketId);
    }

    [Fact]
    public async Task Every_player_gets_a_raid_of_their_own_whatever_room_the_others_have()
    {
        await using FakeRaidStarter starter = new(new FakeRaidServer { MaxPlayers = 16 }, new FakeRaidServer { MaxPlayers = 16 }, new FakeRaidServer { MaxPlayers = 16 });
        await starter.StartAsync(TestContext.Current.CancellationToken);
        using RaidFleet fleet = new(starter, 1, 16, TimeProvider.System, privateCapacity: 2);
        starter.SetReady(false);

        // The second one does not wait for the first one's server either.
        Assert.Null(await Reserve(fleet, 1));
        Assert.Null(await Reserve(fleet, 2));
        starter.SetReady(true);
        Allocation first = (await Reserve(fleet, 1))!;
        Allocation second = (await Reserve(fleet, 2))!;
        Allocation regular = (await Reserve(fleet, 3, ScenarioNames.TheDam))!;

        Assert.Equal(3, new[] { first.MatchId, second.MatchId, regular.MatchId }.Distinct().Count());
        Assert.Equal([1, 1, 1], fleet.Running().Select(raid => raid.Players.Count));

        // These raids have slots of their own after the others'. With those busy the next new player waits, and never takes one of the others'.
        Assert.Null(await Reserve(fleet, 4));
        await fleet.LeaveAsync(Ticket(3), TestContext.Current.CancellationToken);
        Assert.Null(await Reserve(fleet, 4));
        await fleet.LeaveAsync(Ticket(1), TestContext.Current.CancellationToken);
        Assert.NotNull(await Reserve(fleet, 4));
        Assert.Equal([1, 2, 0, 1], starter.Started);
    }

    [Fact]
    public async Task Leaving_a_raid_others_are_in_leaves_it_running()
    {
        await using FakeRaidStarter starter = new(new FakeRaidServer { MaxPlayers = 16 });
        await starter.StartAsync(TestContext.Current.CancellationToken);
        using RaidFleet fleet = new(starter, 1, 16, TimeProvider.System);
        await Reserve(fleet, 1, ScenarioNames.TheDam);
        await Reserve(fleet, 2, ScenarioNames.TheDam);

        await fleet.LeaveAsync(Ticket(1), TestContext.Current.CancellationToken);
        await fleet.LeaveAsync(Ticket(5), TestContext.Current.CancellationToken);

        Assert.Equal((0, 2L), (starter.Stopped, Assert.Single(Assert.Single(fleet.Running()).Players)));
    }

    private Task<HttpResponseMessage> Start(string scenario = ScenarioNames.Onboarding) =>
        _host.Post(MatchmakingPaths.MatchStart, new { matchmakingScenario = scenario, preferredSquadSize = 1 });

    // Starts a ticket as the client does and polls it once.
    private async Task<(string Ticket, string State)> Enter(string scenario = ScenarioNames.Onboarding)
    {
        await _host.Post("/v1/shared/social/party/v2/create", new { });
        string ticket = (await HostHarness.Json((await Start(scenario)).EnsureSuccessStatusCode())).GetProperty("ticketId").GetString()!;
        JsonElement status = await HostHarness.Json((await _host.Post(MatchmakingPaths.MatchStatus, new { ticketId = ticket })).EnsureSuccessStatusCode());
        return (ticket, status.GetProperty("matchState").GetString()!);
    }

    private static async Task<string?> Error(HttpResponseMessage response) =>
        (await HostHarness.Json(response)).EnumerateObject().Select(member => member.Value).First(value => value.ValueKind == JsonValueKind.String).GetString();

    private static string Ticket(int player) => $"{player}b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f";

    private static Task<Allocation?> Reserve(RaidFleet fleet, int player, string scenario = ScenarioNames.Onboarding) =>
        fleet.ReserveAsync(new AllocationRequest(Ticket(player), scenario, [player]), TestContext.Current.CancellationToken);

    private InventoryStore Store(HostPlugin? plugin)
    {
        InventoryStore store = new(_host.Database.Store, TestDatabase.UserId, _host.Catalog,
            plugins: plugin is null ? null : new HostPlugins([plugin], new JsonEventLog(TextWriter.Null)));
        store.InitializeLayout(s_now);
        return store;
    }

    // Puts a rubber duck of the player's own into the backpack.
    private static void Equip(InventoryStore store)
    {
        PlayerInventory state = store.Inventory;
        OwnedItem duck = new("own-duck", ItemTechnicalNames.RubberDuck, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "duck", 1) { Slot = 0 };
        store.Import(state with { Loadout = state.Loadout with { Backpack = new PlayerItemContainer([duck]) } }, state.Revision);
    }

    private RaidResult Extracted(InventoryStore store, string ticket)
    {
        CarriedItem duck = new(CarriedPlaces.Backpack, 0,
            new InventoryItem("found-duck", _host.Catalog.AssetId(ItemTechnicalNames.RubberDuck), 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", "", 0));
        return new RaidResult(ticket, TestDatabase.UserId, store.ReserveOnboarding(ticket).Revision, RaidOutcomes.Extracted, [duck]) { Experience = 500, Seconds = 600 };
    }

    private static string Text(PlayerInventory inventory) => JsonSerializer.Serialize(inventory, InventoryStore.SerializationOptions);

    private sealed class Asked(List<string> results) : HostPlugin
    {
        public override PlayerInventory ChangeSettledInventory(PlayerInventory inventory, RaidResult result, JsonNode? fromRaid)
        {
            results.Add(result.Outcome);
            return inventory;
        }
    }
}
