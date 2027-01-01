using System.Text.Json;
using Ares.Common.Control;
using Ares.Common.Control.Server;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Game.Skills;
using Ares.Common.Logging;
using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Raid.World.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.Skills;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Replication;
using ScenarioNames = Ares.Structs.Backend.Matchmaking.ScenarioNames;

namespace Ares.Raid.Tests;

public sealed class RaidAllocationTests
{
    private const string Ticket = "0b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f";
    private const string OtherTicket = "1b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f";
    private const string ThirdTicket = "2b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f";

    private static readonly GameServerEndpoint s_endpoint = new("ares-raid", "127.0.0.1", 7777, "", false, "LOCAL");

    private readonly double[] _now = [0];
    private readonly FakeWorlds _worlds = new();

    private RaidAllocations Allocations() => new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0]);

    private static AllocationRequest Request(string ticket = Ticket, long player = 42) => new(ticket, ScenarioNames.TheDam, [player]);

    [Fact]
    public void A_reservation_prepares_the_world_and_issues_a_routing_credential()
    {
        RaidAllocations allocations = Allocations();
        Allocation allocation = allocations.Reserve(Request()).Allocation!;
        Assert.Equal((AllocationStates.Available, ServerInitializationStates.Ready), (allocation.State, allocation.ServerInitializationState));
        Assert.True(SessionAllocatorClient.IsCanonicalUuid(allocation.MatchId));

        // The client shows the server name in its build-version corner; operators address the raid by it.
        Assert.Equal(allocation.MatchId, allocation.Gameserver.Name);
        byte[] token = Convert.FromBase64String(allocation.Routes[0].RoutingToken);
        Assert.Equal(16, token.Length);
        Assert.Equal([allocation.MatchId], _worlds.Prepared);
        Assert.Equal(new SessionPrincipal(42, allocation.MatchId), allocations.Route(token, renew: false));
        Assert.Null(allocations.Route(new byte[16], renew: false));

        Assert.Equal(allocation.MatchId, allocations.Reserve(Request()).Allocation!.MatchId);
        Assert.Equal("session_capacity_reached", allocations.Reserve(Request(OtherTicket, player: 43)).Error);
        Assert.Equal("session_allocation_conflict", allocations.Reserve(Request(player: 43)).Error);
        Assert.Equal(allocation.MatchId, allocations.Status(new AllocationStatusRequest(allocation.MatchId, Ticket)).Allocation!.MatchId);
        Assert.Equal(404, allocations.Status(new AllocationStatusRequest(Ticket, Ticket)).StatusCode);
    }

    [Fact]
    public void Other_parties_join_the_raid_while_it_has_room_and_its_fill_window_is_open()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 3, fillWindow: 30);
        Allocation first = allocations.Reserve(Request()).Allocation!;
        _now[0] = 29;
        Allocation second = allocations.Reserve(Request(OtherTicket, player: 43)).Allocation!;
        Assert.Equal(first.MatchId, second.MatchId);
        Assert.Equal([first.MatchId], _worlds.Prepared);
        Assert.Equal([first.MatchId], _worlds.Joined);
        Assert.NotEqual(first.Routes[0].RoutingToken, second.Routes[0].RoutingToken);
        Assert.Equal(new SessionPrincipal(42, first.MatchId), allocations.Route(Convert.FromBase64String(first.Routes[0].RoutingToken), renew: false));
        Assert.Equal(new SessionPrincipal(43, first.MatchId), allocations.Route(Convert.FromBase64String(second.Routes[0].RoutingToken), renew: false));
        Assert.Equal([43L], allocations.Status(new AllocationStatusRequest(first.MatchId, OtherTicket)).Allocation!.PartyMemberIds);

        Assert.Equal("session_allocation_conflict", allocations.Reserve(Request(ThirdTicket, player: 43)).Error);
        _now[0] = 30;
        Assert.Equal("session_capacity_reached", allocations.Reserve(Request(ThirdTicket, player: 44)).Error);
    }

    [Fact]
    public void A_full_raid_or_a_world_that_refuses_the_party_sends_it_elsewhere()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2);
        Allocation first = allocations.Reserve(Request() with { PartyMemberIds = [42, 43] }).Allocation!;
        Assert.Equal("session_capacity_reached", allocations.Reserve(Request(OtherTicket, player: 44)).Error);

        RaidAllocations refused = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2);
        _worlds.RefuseJoin = true;
        Allocation kept = refused.Reserve(Request()).Allocation!;
        Assert.Equal((409, "session_capacity_reached"), (refused.Reserve(Request(OtherTicket, player: 43)).StatusCode,
            refused.Reserve(Request(OtherTicket, player: 43)).Error));
        Assert.NotNull(refused.Route(Convert.FromBase64String(kept.Routes[0].RoutingToken), renew: false));
        Assert.DoesNotContain(kept.MatchId, _worlds.Released);
        Assert.DoesNotContain(first.MatchId, _worlds.Released);
    }

    [Fact]
    public void The_raid_closes_once_every_party_has_been_released()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2);
        Allocation first = allocations.Reserve(Request()).Allocation!;
        _now[0] = 50;
        Allocation second = allocations.Reserve(Request(OtherTicket, player: 43)).Allocation!;
        _now[0] = 121;
        Assert.Null(allocations.Route(Convert.FromBase64String(first.Routes[0].RoutingToken), renew: false));
        Assert.NotNull(allocations.Route(Convert.FromBase64String(second.Routes[0].RoutingToken), renew: false));
        Assert.Empty(_worlds.Released);
        Assert.Equal([42L], _worlds.Expired);
        Assert.False(allocations.Closed);

        _now[0] = 171;
        Assert.True(allocations.Closed);
        Assert.Equal([42L, 43L], _worlds.Expired);
        Assert.Equal([first.MatchId], _worlds.Released);
    }

    [Fact]
    public void Unsupported_requests_are_rejected()
    {
        RaidAllocations allocations = Allocations();
        AllocationRequest[] requests =
        [
            Request("not-a-uuid"),
            Request() with { ScenarioName = "Other" },
            Request() with { PartyMemberIds = [1, 2] },
            Request(player: 0),
        ];
        Assert.All(requests, request => Assert.Equal("unsupported_session_allocation", allocations.Reserve(request).Error));
        Assert.Empty(_worlds.Prepared);
    }

    [Fact]
    public void A_raid_takes_only_parties_that_queued_for_its_condition()
    {
        AllocationRequest night = Request() with { MapCondition = "NightRaid" };
        Assert.Equal("unsupported_session_allocation", Allocations().Reserve(night).Error);

        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], mapCondition: "NightRaid");
        Assert.Equal("unsupported_session_allocation", allocations.Reserve(Request()).Error);
        Assert.Equal("unsupported_session_allocation", allocations.Reserve(night with { MapCondition = "HarvestSeason" }).Error);
        Assert.NotNull(allocations.Reserve(night).Allocation);
    }

    [Fact]
    public void Ticket_status_is_read_only_and_requires_a_valid_ticket()
    {
        RaidAllocations allocations = Allocations();
        Allocation allocation = allocations.Reserve(Request()).Allocation!;
        Assert.Equal(allocation.MatchId, allocations.Status(new AllocationStatusRequest(null, Ticket)).Allocation!.MatchId);
        Assert.Equal(404, allocations.Status(new AllocationStatusRequest(null, OtherTicket)).StatusCode);
        Assert.Equal(400, allocations.Status(new AllocationStatusRequest(null)).StatusCode);
        Assert.Equal(400, allocations.Status(new AllocationStatusRequest(null, "invalid")).StatusCode);
        Assert.Equal(400, allocations.Status(new AllocationStatusRequest(allocation.MatchId)).StatusCode);
        Assert.Equal(400, allocations.Status(new AllocationStatusRequest("invalid", Ticket)).StatusCode);
        Assert.Equal([allocation.MatchId], _worlds.Prepared);
        _now[0] = 121;
        Assert.Equal(404, allocations.Status(new AllocationStatusRequest(null, Ticket)).StatusCode);
        Assert.Equal([allocation.MatchId], _worlds.Released);
        Assert.Equal([allocation.MatchId], _worlds.Prepared);
    }

    [Fact]
    public void A_party_that_left_ends_its_ticket_at_once_and_the_last_one_closes_the_raid()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2);
        Allocation first = allocations.Reserve(Request()).Allocation!;
        Allocation second = allocations.Reserve(Request(OtherTicket, player: 43)).Allocation!;
        byte[] token = Convert.FromBase64String(first.Routes[0].RoutingToken);
        Assert.NotNull(allocations.Route(token, renew: true));
        _worlds.Left.Add(42);

        Assert.Equal(404, allocations.Status(new AllocationStatusRequest(null, Ticket)).StatusCode);
        Assert.Null(allocations.Route(token, renew: true));
        Assert.NotNull(allocations.Route(Convert.FromBase64String(second.Routes[0].RoutingToken), renew: false));
        Assert.Empty(_worlds.Released);
        Assert.False(allocations.Closed);

        _worlds.Left.Add(43);
        Assert.Equal(404, allocations.Status(new AllocationStatusRequest(null, OtherTicket)).StatusCode);
        Assert.Equal([first.MatchId], _worlds.Released);
        Assert.True(allocations.Closed);
        Assert.Equal((409, "session_capacity_reached"), (allocations.Reserve(Request(ThirdTicket, player: 44)).StatusCode, allocations.Reserve(Request(ThirdTicket, player: 44)).Error));
        Assert.Equal([first.MatchId], _worlds.Prepared);
        Assert.Empty(_worlds.Expired);
    }

    [Fact]
    public void Each_party_member_routes_with_their_own_credential_and_expires_alone()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 3);
        Allocation duo = allocations.Reserve(Request() with { PartyMemberIds = [42, 43] }).Allocation!;
        Assert.Equal([42L, 43L], duo.Routes.Select(route => route.UserId));
        byte[] leader = Convert.FromBase64String(duo.RoutingTokenFor(42));
        byte[] member = Convert.FromBase64String(duo.RoutingTokenFor(43));
        Assert.NotEqual(leader, member);
        Assert.Equal(new SessionPrincipal(42, duo.MatchId), allocations.Route(leader, renew: false));
        Assert.Equal(new SessionPrincipal(43, duo.MatchId), allocations.Route(member, renew: false));
        Assert.Equal(duo.Routes, allocations.Status(new AllocationStatusRequest(duo.MatchId, Ticket)).Allocation!.Routes);

        // The leader plays; the other member never shows up and expires without taking the leader along.
        _now[0] = 100;
        Assert.NotNull(allocations.Route(leader, renew: true));
        _now[0] = 121;
        Assert.Null(allocations.Route(member, renew: false));
        Assert.Equal(new SessionPrincipal(42, duo.MatchId), allocations.Route(leader, renew: true));
        Assert.Equal([43L], _worlds.Expired);
        Assert.Equal(200, allocations.Status(new AllocationStatusRequest(null, Ticket)).StatusCode);

        // A member who leaves keeps the other's credential working; the party ends with its last player.
        _worlds.Left.Add(42);
        Assert.Null(allocations.Route(leader, renew: false));
        Assert.Equal(404, allocations.Status(new AllocationStatusRequest(null, Ticket)).StatusCode);
        Assert.True(allocations.Closed);
    }

    [Fact]
    public void A_player_who_left_is_refused_while_their_party_plays_on()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2);
        Allocation duo = allocations.Reserve(Request() with { PartyMemberIds = [42, 43] }).Allocation!;
        byte[] left = Convert.FromBase64String(duo.RoutingTokenFor(42));
        Assert.NotNull(allocations.Route(left, renew: true));

        // An earlier connection of theirs can end their raid: the newer one, with the same credential, ends with it.
        _worlds.Left.Add(42);

        Assert.Null(allocations.Route(left, renew: false));
        Assert.Null(allocations.Route(left, renew: true));
        Assert.NotNull(allocations.Route(Convert.FromBase64String(duo.RoutingTokenFor(43)), renew: false));
    }

    [Fact]
    public void A_late_party_member_keeps_their_seat_while_renewing()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 3);
        Allocation duo = allocations.Reserve(Request() with { PartyMemberIds = [42, 43] }).Allocation!;
        byte[] leader = Convert.FromBase64String(duo.RoutingTokenFor(42));
        byte[] member = Convert.FromBase64String(duo.RoutingTokenFor(43));
        _now[0] = 100;
        Assert.NotNull(allocations.Route(member, renew: true));
        _now[0] = 121;
        Assert.Null(allocations.Route(leader, renew: false));
        Assert.NotNull(allocations.Route(member, renew: true));
        Assert.Equal([42L], _worlds.Expired);
    }

    [Fact]
    public void A_raid_without_a_reservation_closes_after_the_initialization_timeout()
    {
        RaidAllocations allocations = Allocations();
        _now[0] = 119;
        Assert.False(allocations.Closed);
        _now[0] = 120;
        Assert.True(allocations.Closed);
        Assert.Equal(409, allocations.Reserve(Request()).StatusCode);
        Assert.Empty(_worlds.Prepared);
    }

    [Fact]
    public void A_reservation_holds_at_most_the_configured_party_size()
    {
        RaidAllocations single = Allocations();
        Assert.Equal((400, "unsupported_session_allocation"), (single.Reserve(Request() with { PartyMemberIds = [42, 43] }).StatusCode,
            single.Reserve(Request() with { PartyMemberIds = [42, 43] }).Error));

        RaidAllocations squad = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 3);
        Assert.Equal(200, squad.Reserve(Request() with { PartyMemberIds = [42, 43, 44] }).StatusCode);
        Assert.Equal(400, new RaidAllocations(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 3)
            .Reserve(Request() with { PartyMemberIds = [42, 43, 44, 45] }).StatusCode);
    }

    [Fact]
    public void Reservations_expire_unless_the_player_is_active()
    {
        RaidAllocations allocations = Allocations();
        Allocation allocation = allocations.Reserve(Request()).Allocation!;
        byte[] token = Convert.FromBase64String(allocation.Routes[0].RoutingToken);
        _now[0] = 100;
        Assert.NotNull(allocations.Route(token, renew: true));
        _now[0] = 219;
        Assert.NotNull(allocations.Route(token, renew: false));
        _now[0] = 221;
        Assert.Null(allocations.Route(token, renew: false));
        Assert.Equal([allocation.MatchId], _worlds.Released);
        Assert.True(allocations.Closed);
        Assert.Equal(409, allocations.Reserve(Request(OtherTicket)).StatusCode);
    }

    [Fact]
    public void A_world_that_cannot_be_prepared_fails_the_reservation()
    {
        _worlds.Fail = true;
        RaidAllocations allocations = Allocations();
        Assert.Equal((503, "world_initialization_failed"), (allocations.Reserve(Request()).StatusCode, allocations.Reserve(Request()).Error));
        Assert.Equal(_worlds.Prepared, _worlds.Released);
    }

    [Fact]
    public void Loadouts_are_frozen_per_reservation_and_changed_retries_are_rejected()
    {
        InventoryItem[] items = [new("carried", 42, 1, [], 0, 0, "", "v1", 0)];
        AllocationRequest request = Request() with { Loadouts = [new PlayerLoadout(42, 7, items)] };
        RaidAllocations allocations = Allocations();
        string match = allocations.Reserve(request).Allocation!.MatchId;
        items[0] = items[0] with { Amount = 2 };
        Assert.Equal(1, Assert.Single(Assert.Single(_worlds.Loadouts!).Items).Amount);
        Assert.Equal("session_allocation_conflict", allocations.Reserve(request).Error);
        Assert.Equal(match, allocations.Reserve(request with { Loadouts = _worlds.Loadouts }).Allocation!.MatchId);

        Assert.Equal("invalid_session_loadout", allocations.Reserve(request with { Loadouts = [new PlayerLoadout(43, 7, items)] }).Error);
        Assert.Equal("invalid_session_loadout", allocations.Reserve(request with { Loadouts = [] }).Error);
        Assert.Equal("session_allocation_conflict", allocations.Reserve(Request()).Error);
    }

    [Fact]
    public void Two_tickets_share_the_real_dam_world_and_an_expired_one_leaves_it_alone()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => _now[0], "Lighting.GreyMorning", () => 123456789);
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, worlds, () => _now[0], maxPlayers: 2);
        Allocation first = allocations.Reserve(Request()).Allocation!;
        Allocation second = allocations.Reserve(Request(OtherTicket, player: 43)).Allocation!;
        Assert.Equal(first.MatchId, second.MatchId);
        Assert.Equal([42L, 43L], worlds.Current!.Players.Select(player => player.Id));
        Assert.Equal("session_capacity_reached", allocations.Reserve(Request(ThirdTicket, player: 44)).Error);

        byte[] token = Convert.FromBase64String(second.Routes[0].RoutingToken);
        _now[0] = 100;
        Assert.NotNull(allocations.Route(token, renew: true));
        _now[0] = 121;
        Assert.Equal(404, allocations.Status(new AllocationStatusRequest(null, Ticket)).StatusCode);
        Assert.True(worlds.HasLeft(first.MatchId, 42));
        Assert.Null(worlds.WelcomeFor(new SessionPrincipal(42, first.MatchId)));
        Assert.NotNull(worlds.WelcomeFor(new SessionPrincipal(43, first.MatchId)));
        Assert.Equal(200, allocations.Status(new AllocationStatusRequest(null, OtherTicket)).StatusCode);
        Assert.False(allocations.Closed);

        _now[0] = 221;
        Assert.True(allocations.Closed);
        Assert.Null(worlds.Current);
    }

    [Fact]
    public void A_ferro_and_heavy_ammo_loadout_can_be_reserved_against_the_real_dam_world()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => 0, "Lighting.GreyMorning", () => 123456789);
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, worlds, () => 0);
        AllocationRequest request = Request() with { Loadouts = [World.WeaponTests.WithWeapons()] };
        AllocationResult result = allocations.Reserve(request);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(worlds.Current);
        Assert.Equal(200, allocations.Reserve(request).StatusCode);
    }

    [Fact]
    public void Skills_reach_the_real_dam_world_through_the_allocation_api()
    {
        CharacterSkillDefinition carryWeight = TestGameData.Data.Skills.Registry.Levelable
            .Single(skill => skill.Effect.Modifiers.Any(modifier => modifier.Attribute == PropertyNames.MaxWeight));
        SkillRank rank = new(carryWeight.AssetId, 2);
        PlayerLoadout loadout = World.InventoryTests.StandardLoadout() with { Skills = [rank] };
        AllocationRequest request = Sent(Request() with { Loadouts = [loadout] });
        RaidWorlds worlds = new(TestGameData.Raid, () => 0, "Lighting.GreyMorning", () => 123456789);
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, worlds, () => 0);

        Assert.Equal(200, allocations.Reserve(request).StatusCode);

        RaidPlayer raider = Assert.Single(worlds.Current!.Players);
        Assert.Equal([rank], raider.Loadout.Skills);
        Assert.Equal(raider.Inventory.MaxWeight + carryWeight.LevelValues[1], raider.Skills.Attribute(PropertyNames.MaxWeight, raider.Inventory.MaxWeight));
        // The same ticket with other skills is another loadout.
        Assert.Equal(200, allocations.Reserve(request).StatusCode);
        Assert.Equal("session_allocation_conflict", allocations.Reserve(request with { Loadouts = [loadout with { Skills = [rank with { Rank = 3 }] }] }).Error);
    }

    [Fact]
    public void A_player_who_left_frees_their_slot_while_the_fill_window_is_open()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2, fillWindow: 60);
        Allocation first = allocations.Reserve(Request()).Allocation!;
        Allocation second = allocations.Reserve(Request(OtherTicket, player: 43)).Allocation!;
        Assert.Equal(first.MatchId, second.MatchId);
        Assert.Equal("session_capacity_reached", allocations.Reserve(Request(ThirdTicket, player: 44)).Error);

        // Player 42 leaves while player 43 stays and the fill window is still open.
        _worlds.Leave(first.MatchId, [42]);
        _now[0] = 30;
        Allocation third = allocations.Reserve(Request(ThirdTicket, player: 44)).Allocation!;
        Assert.Equal(first.MatchId, third.MatchId);
        Assert.Equal("session_capacity_reached", allocations.Reserve(Request("3b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f", player: 45)).Error);
    }

    [Fact]
    public void Late_join_is_refused_after_the_fill_window_closes()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2, fillWindow: 60);
        Assert.Equal(200, allocations.Reserve(Request()).StatusCode);

        _now[0] = 60;
        Assert.Equal((409, "session_capacity_reached"), (allocations.Reserve(Request(OtherTicket, player: 43)).StatusCode,
            allocations.Reserve(Request(OtherTicket, player: 43)).Error));
    }

    [Fact]
    public void Without_a_fill_window_parties_join_for_as_long_as_the_game_lets_them()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 3);
        Allocation first = allocations.Reserve(Request()).Allocation!;
        byte[] firstToken = Convert.FromBase64String(first.Routes[0].RoutingToken);

        // The first player stays in the raid, or their seat would expire.
        for (int now = 100; now < RoundSessionDefaults.LateJoinSeconds; now += 100)
        {
            _now[0] = now;
            Assert.NotNull(allocations.Route(firstToken, renew: true));
        }

        _now[0] = RoundSessionDefaults.LateJoinSeconds - 1;
        Allocation second = allocations.Reserve(Request(OtherTicket, player: 43)).Allocation!;
        Assert.Equal(first.MatchId, second.MatchId);

        _now[0] = RoundSessionDefaults.LateJoinSeconds;
        AllocationResult late = allocations.Reserve(Request(ThirdTicket, player: 44));
        Assert.Equal((409, "session_capacity_reached"), (late.StatusCode, late.Error));
    }

    [Fact]
    public void A_full_raid_takes_no_party_while_others_could_still_join()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2);
        Allocation first = allocations.Reserve(Request()).Allocation!;
        Allocation second = allocations.Reserve(Request(OtherTicket, player: 43)).Allocation!;
        Assert.Equal(first.MatchId, second.MatchId);

        _now[0] = 600;
        AllocationResult full = allocations.Reserve(Request(ThirdTicket, player: 44));
        Assert.Equal((409, "session_capacity_reached"), (full.StatusCode, full.Error));
    }

    [Fact]
    public void A_skill_the_games_data_does_not_have_is_refused()
    {
        PlayerLoadout loadout = World.InventoryTests.StandardLoadout();
        RaidWorlds worlds = new(TestGameData.Raid, () => 0, "Lighting.GreyMorning", () => 123456789);
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, worlds, () => 0);

        Assert.Equal("world_initialization_failed", allocations.Reserve(Request() with { Loadouts = [loadout with { Skills = [new SkillRank(1, 1)] }] }).Error);
        Assert.Equal("invalid_session_loadout", allocations.Reserve(Request() with { Loadouts = [loadout with { Skills = [new SkillRank(1, 0)] }] }).Error);
        Assert.Null(worlds.Current);
    }

    // The request as Raid gets it from Host.
    private static AllocationRequest Sent(AllocationRequest request) =>
        JsonSerializer.Deserialize<AllocationRequest>(JsonSerializer.SerializeToUtf8Bytes(request, AllocationApi.JsonOptions), AllocationApi.JsonOptions)!;

    [Fact]
    public void Prepared_worlds_retain_the_loadout_without_sharing_operator_mutations()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => 0, "Lighting.GreyMorning", () => 123456789);
        PlayerLoadout loadout = World.InventoryTests.StandardLoadout();
        InventoryItem[] items = [.. loadout.Items];
        PlayerLoadout[] loadouts = [loadout with { Items = items }];
        worlds.Prepare(Ticket, [42], loadouts);
        int duck = Array.FindIndex(items, item => item.GameAssetId == TestGameData.RubberDuck.AssetId);
        items[duck] = items[duck] with { Amount = 5 };

        Assert.Equal(4, Assert.Single(worlds.Current!.Players).Loadout.Items[duck].Amount);
        Assert.Throws<WorldPreparationException>(() => worlds.Prepare(Ticket, [42], loadouts));
    }

    [Fact]
    public void Each_party_member_gets_their_own_loadout_whatever_the_party_order()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => 0, "Lighting.GreyMorning", () => 123456789);
        PlayerLoadout member = World.InventoryTests.StandardLoadout() with { UserId = 42, Revision = 7 };
        PlayerLoadout leader = World.InventoryTests.StandardLoadout() with { UserId = 43, Revision = 8 };

        // The leader comes first in the party but has the larger user id.
        worlds.Prepare(Ticket, [43, 42], [member, leader]);
        worlds.Prepare(Ticket, [43, 42], [leader, member]);

        Assert.Equal(8, worlds.Current!.Players.Single(player => player.Id == 43).Loadout.Revision);
        Assert.Equal(7, worlds.Current.Players.Single(player => player.Id == 42).Loadout.Revision);
    }

    [Fact]
    public void Profiles_are_frozen_and_conflicting_or_invalid_retries_are_rejected()
    {
        CompactPlayerProfile profile = new(new TenancyUserId(42), "Raider", "1234", "platform", "Raider");
        CompactPlayerProfile[] profiles = [profile];
        AllocationRequest request = Request() with { Profiles = profiles };
        RaidAllocations allocations = Allocations();
        Assert.Equal(200, allocations.Reserve(request).StatusCode);
        profiles[0] = profile with { DisplayName = "Changed" };
        Assert.Equal(profile, Assert.Single(_worlds.Profiles!));
        Assert.Equal("session_allocation_conflict", allocations.Reserve(request).Error);
        Assert.Equal(200, allocations.Reserve(request with { Profiles = [profile] }).StatusCode);
        Assert.Equal("invalid_session_profiles", allocations.Reserve(request with { Profiles = [] }).Error);
        Assert.Equal("invalid_session_profiles", allocations.Reserve(request with { Profiles = [null!] }).Error);
        Assert.Equal("invalid_session_profiles", allocations.Reserve(request with { Profiles = [profile with { TenancyUserId = null! }] }).Error);
        Assert.Equal("invalid_session_profiles", allocations.Reserve(request with { Profiles = [profile with { DisplayName = null! }] }).Error);
        Assert.Equal("invalid_session_profiles", allocations.Reserve(request with { Profiles = [profile with { TenancyUserId = new TenancyUserId(43) }] }).Error);
        Assert.Equal("invalid_session_profiles", allocations.Reserve(request with { Profiles = [profile with { DisplayName = "bad\0name" }] }).Error);

        RaidWorlds worlds = new(TestGameData.Raid, () => 0, "Lighting.GreyMorning", () => 123456789);
        worlds.Prepare(Ticket, [42], profiles: [profile]);
        Assert.Equal(profile, Assert.Single(Assert.Single(worlds.Current!.Players).Profiles));
        Assert.Throws<WorldPreparationException>(() => worlds.Prepare(Ticket, [42], profiles: profiles));
    }

    [Fact]
    public void Appearances_are_frozen_invalid_ones_are_rejected_and_a_retry_takes_the_current_look()
    {
        ushort[] indices = [.. Enumerable.Range(100, 25).Select(index => (ushort)index)];
        PlayerAppearance look = new(42, 57650, indices);
        AllocationRequest request = Request() with { Appearances = [look] };
        RaidAllocations allocations = Allocations();
        string match = allocations.Reserve(request).Allocation!.MatchId;
        indices[0] = 7;
        Assert.Equal(100, Assert.Single(_worlds.Appearances!).SkinIndices[0]);
        Assert.Equal(match, allocations.Reserve(request).Allocation!.MatchId);
        Assert.Equal(7, Assert.Single(_worlds.Updated).SkinIndices[0]);
        indices[0] = 8;
        Assert.Equal(7, Assert.Single(_worlds.Updated).SkinIndices[0]);
        Assert.Equal(match, allocations.Reserve(Request()).Allocation!.MatchId);
        Assert.Single(_worlds.Updated);
        Assert.Equal("invalid_session_appearances", allocations.Reserve(request with { Appearances = [] }).Error);
        Assert.Equal("invalid_session_appearances", allocations.Reserve(request with { Appearances = [null!] }).Error);
        Assert.Equal("invalid_session_appearances", allocations.Reserve(request with { Appearances = [look with { SkinIndices = [] }] }).Error);
        Assert.Equal("invalid_session_appearances", allocations.Reserve(request with { Appearances = [look with { SkinIndices = null! }] }).Error);
        Assert.Equal("invalid_session_appearances",
            allocations.Reserve(request with { Appearances = [look with { SkinIndices = new ushort[PlayerAppearance.MaximumSkinIndices + 1] }] }).Error);
        Assert.Equal("invalid_session_appearances", allocations.Reserve(request with { Appearances = [look with { UserId = 43 }] }).Error);
        Assert.Equal("invalid_session_appearances",
            allocations.Reserve(request with { Appearances = [look with { Emotes = new long[PlayerAppearance.MaximumEmotes + 1] }] }).Error);

        RaidWorlds worlds = new(TestGameData.Raid, () => 0, "Lighting.GreyMorning", () => 123456789);
        worlds.Prepare(Ticket, [42], appearances: [look]);
        Assert.Equal(look, Assert.Single(worlds.Current!.Players).Appearance);
        worlds.Prepare(Ticket, [42], appearances: [look with { SkinIndices = [.. look.SkinIndices] }]);
        worlds.Prepare(Ticket, [42]);
        Assert.Equal(look, worlds.Current.Player(42)!.Appearance);
        worlds.Prepare(Ticket, [42], appearances: [look with { RegistryHash = 1 }]);
        Assert.Equal(1, worlds.Current.Player(42)!.Appearance!.RegistryHash);
        Assert.Throws<WorldPreparationException>(() => worlds.Prepare(Ticket, [42], loadouts: [new PlayerLoadout(42, 7, [])]));
        worlds.Join(Ticket, [43]);
        Assert.Null(worlds.Current.Player(43)!.Appearance);
        Assert.True(worlds.UpdateAppearance(Ticket, look with { UserId = 43 }));
        Assert.Equal(look with { UserId = 43 }, worlds.Current.Player(43)!.Appearance);
        Assert.False(worlds.UpdateAppearance(Ticket, look with { UserId = 44 }));
        Assert.False(worlds.UpdateAppearance(OtherTicket, look));
    }

    [Fact]
    public void A_reserved_players_look_is_replaced_and_an_unknown_ticket_or_player_is_rejected()
    {
        PlayerAppearance look = new(42, 57650, [1, 2, 3]);
        PlayerAppearance changed = look with { SkinIndices = [4, 5] };
        RaidAllocations allocations = Allocations();
        Assert.Equal("unknown_session_allocation", allocations.UpdateAppearance(new AllocationAppearanceRequest(Ticket, changed)).Error);
        AllocationRequest request = Request() with { Loadouts = [new PlayerLoadout(42, 7, [])], Appearances = [look] };
        string match = allocations.Reserve(request).Allocation!.MatchId;

        Assert.Equal(204, allocations.UpdateAppearance(new AllocationAppearanceRequest(Ticket, changed)).StatusCode);
        Assert.Equal((404, "unknown_session_allocation"), Result(allocations.UpdateAppearance(new AllocationAppearanceRequest(OtherTicket, changed))));
        Assert.Equal((404, "unknown_session_player"), Result(allocations.UpdateAppearance(new AllocationAppearanceRequest(Ticket, changed with { UserId = 43 }))));
        Assert.Equal((400, "invalid_session_lookup"), Result(allocations.UpdateAppearance(new AllocationAppearanceRequest("not-a-ticket", changed))));
        foreach (PlayerAppearance? malformed in (PlayerAppearance?[])[null, changed with { SkinIndices = [] }, changed with { SkinIndices = null! },
            changed with { SkinIndices = new ushort[PlayerAppearance.MaximumSkinIndices + 1] }, changed with { UserId = 0 }])
        {
            Assert.Equal((400, "invalid_session_appearances"), Result(allocations.UpdateAppearance(new AllocationAppearanceRequest(Ticket, malformed!))));
        }

        Assert.Equal([changed], _worlds.Updated);

        // A retry made after the look changed carries that look; only a changed loadout conflicts.
        Assert.Equal(match, allocations.Reserve(request with { Appearances = [changed with { SkinIndices = [6] }] }).Allocation!.MatchId);
        Assert.Equal([6], _worlds.Updated[^1].SkinIndices);
        Assert.Equal("session_allocation_conflict", allocations.Reserve(request with { Loadouts = [new PlayerLoadout(42, 8, [])] }).Error);
        Assert.Equal(2, _worlds.Updated.Count);
        return;

        static (int, string?) Result(AllocationResult result) => (result.StatusCode, result.Error);
    }

    [Fact]
    public void A_partys_appearances_are_keyed_by_user_whatever_their_order()
    {
        PlayerAppearance first = new(42, 57650, [1, 2, 3]);
        PlayerAppearance second = new(43, 57650, [4, 5]);
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2);
        AllocationRequest request = Request() with { PartyMemberIds = [43, 42], Appearances = [first, second] };

        Assert.Equal(200, allocations.Reserve(request).StatusCode);
        Assert.Equal([first, second], _worlds.Appearances!);
        Assert.Equal(200, allocations.Reserve(request with { Appearances = [second, first] }).StatusCode);
        Assert.Equal(200, allocations.Reserve(request with { Appearances = [first with { UserId = 43 }, second with { UserId = 42 }] }).StatusCode);
        Assert.Equal([second with { UserId = 42 }, first with { UserId = 43 }], _worlds.Updated[^2..]);
        Assert.Equal("invalid_session_appearances", allocations.Reserve(request with { Appearances = [first, first] }).Error);
    }

    [Fact]
    public void Players_are_admitted_by_their_routing_credential_and_identity()
    {
        RaidAllocations allocations = Allocations();
        byte[] token = Convert.FromBase64String(allocations.Reserve(Request()).Allocation!.Routes[0].RoutingToken);
        RoutingAuthenticator authenticator = new(allocations);

        (byte[] packet, byte[] routed, _) = authenticator.Unwrap([1, 2, 3, .. token, 0]);
        Assert.Equal([1, 2, 3], packet);
        Assert.Equal(token, routed);
        Assert.Throws<AuthenticationRejectedException>(() => authenticator.Unwrap([1, .. token, 1]));
        Assert.Throws<AuthenticationRejectedException>(() => authenticator.Unwrap([1, .. new byte[16], 0]));
        Assert.Throws<AuthenticationRejectedException>(() => authenticator.BeginHello("43", token));

        PendingLogin login = authenticator.BeginHello("42", token);
        Assert.Equal(8, login.Challenge.Length);
        ControlLogin valid = new("0", "/Game/Map?Name=x?EncryptionToken=42", new UniqueNetId(5, "42", "", false, false), "WIN");
        Assert.Throws<AuthenticationRejectedException>(() => authenticator.Complete(login, valid));
        login.ChallengeSent = true;
        Assert.Throws<AuthenticationRejectedException>(() => authenticator.Complete(login.Copy(), valid with { Response = "1" }));
        Assert.Throws<AuthenticationRejectedException>(() => authenticator.Complete(login.Copy(), valid with { Url = "?EncryptionToken=43" }));
        Assert.Throws<AuthenticationRejectedException>(() => authenticator.Complete(login.Copy(), valid with { Url = "?EncryptionToken=42?encryptiontoken=42" }));
        Assert.Throws<AuthenticationRejectedException>(() => authenticator.Complete(login.Copy(), valid with { UniqueId = valid.UniqueId with { Contents = "43" } }));
        authenticator.Complete(login, valid);
        Assert.True(login.Authenticated);

        _now[0] = 121;
        Assert.Throws<AuthenticationRejectedException>(() => authenticator.Validate(login));
    }

    [Fact]
    public void A_finished_player_result_is_reported_until_settled_and_settling_ends_the_raid()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2);
        Allocation allocation = allocations.Reserve(Request() with { Loadouts = [new PlayerLoadout(42, 7, [])] }).Allocation!;
        Assert.Null(allocation.Results);
        QuestProgress[] quests = [new(1, 2, 3)];
        _worlds.Ends[42] = new PlayerRaidEnd(RaidOutcomes.Extracted, []) { Experience = 5200, Seconds = 610.5, Quests = quests };
        _worlds.Left.Add(42);

        RaidResult result = Assert.Single(allocations.Status(new AllocationStatusRequest(null, Ticket)).Allocation!.Results!);
        Assert.Equal(new RaidResult(Ticket, 42, 7, RaidOutcomes.Extracted, []) { Experience = 5200, Seconds = 610.5, Quests = quests }, result with { Items = [] });
        Assert.Null(allocations.Route(Convert.FromBase64String(allocation.Routes[0].RoutingToken), renew: true));
        Assert.Equal("session_capacity_reached", allocations.Reserve(Request(OtherTicket, player: 43)).Error);
        Assert.False(allocations.Closed);
        Assert.Empty(_worlds.Released);

        Assert.Equal(404, allocations.Settle(new AllocationSettleRequest(OtherTicket, allocation.MatchId, [42])).StatusCode);
        Assert.Equal(404, allocations.Settle(new AllocationSettleRequest(Ticket, OtherTicket, [42])).StatusCode);
        Assert.Equal(400, allocations.Settle(new AllocationSettleRequest("invalid", allocation.MatchId, [42])).StatusCode);
        Assert.False(allocations.Closed);

        Assert.Equal(204, allocations.Settle(new AllocationSettleRequest(Ticket, allocation.MatchId, [42])).StatusCode);
        Assert.Equal(404, allocations.Status(new AllocationStatusRequest(null, Ticket)).StatusCode);
        Assert.Equal([allocation.MatchId], _worlds.Released);
        Assert.True(allocations.Closed);
        Assert.Equal(404, allocations.Settle(new AllocationSettleRequest(Ticket, allocation.MatchId, [42])).StatusCode);
    }

    [Fact]
    public void Settling_is_idempotent_and_a_party_ends_only_when_every_player_left_and_was_settled()
    {
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], maxPlayers: 2);
        Allocation allocation = allocations.Reserve(Request() with { PartyMemberIds = [42, 43] }).Allocation!;
        _worlds.Ends[42] = new PlayerRaidEnd(RaidOutcomes.Lost, []);
        _worlds.Ends[43] = new PlayerRaidEnd(RaidOutcomes.Extracted, []);
        _worlds.Left.Add(42);
        Assert.Equal(204, allocations.Settle(new AllocationSettleRequest(Ticket, allocation.MatchId, [43])).StatusCode);
        Assert.Equal([42L], allocations.Status(new AllocationStatusRequest(null, Ticket)).Allocation!.Results!.Select(result => result.UserId));

        Assert.Equal(204, allocations.Settle(new AllocationSettleRequest(Ticket, allocation.MatchId, [42, 99])).StatusCode);
        Assert.Equal(204, allocations.Settle(new AllocationSettleRequest(Ticket, allocation.MatchId, [42])).StatusCode);
        Assert.Null(allocations.Status(new AllocationStatusRequest(null, Ticket)).Allocation!.Results);
        Assert.False(allocations.Closed);

        _worlds.Left.Add(43);
        RaidResult result = Assert.Single(allocations.Status(new AllocationStatusRequest(null, Ticket)).Allocation!.Results!);
        Assert.Equal((43L, RaidOutcomes.Extracted), (result.UserId, result.Outcome));
        Assert.False(allocations.Closed);
        Assert.Equal(204, allocations.Settle(new AllocationSettleRequest(Ticket, allocation.MatchId, [43])).StatusCode);
        Assert.True(allocations.Closed);
        Assert.Equal([allocation.MatchId], _worlds.Released);
    }

    [Fact]
    public void Unsettled_results_are_dropped_and_logged_after_the_settle_timeout()
    {
        using StringWriter output = new();
        RaidAllocations allocations = new(s_endpoint, ScenarioNames.TheDam, _worlds, () => _now[0], settleTimeout: 30, log: new JsonEventLog(output));
        Allocation allocation = allocations.Reserve(Request()).Allocation!;
        _worlds.Ends[42] = new PlayerRaidEnd(RaidOutcomes.Lost, []);
        _now[0] = 10;
        _worlds.Left.Add(42);
        Assert.False(allocations.Closed);
        _now[0] = 39;
        Assert.False(allocations.Closed);
        Assert.Empty(output.ToString());

        _now[0] = 40;
        Assert.True(allocations.Closed);
        Assert.Equal([allocation.MatchId], _worlds.Released);
        Assert.Contains("raid_results_unsettled", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_expired_reservation_keeps_its_results_until_settled_without_expiring_again()
    {
        RaidAllocations allocations = Allocations();
        Allocation allocation = allocations.Reserve(Request()).Allocation!;
        _worlds.Ends[42] = new PlayerRaidEnd(RaidOutcomes.Lost, []);
        _now[0] = 121;
        Assert.Null(allocations.Route(Convert.FromBase64String(allocation.Routes[0].RoutingToken), renew: true));
        Assert.Equal(RaidOutcomes.Lost, Assert.Single(allocations.Status(new AllocationStatusRequest(null, Ticket)).Allocation!.Results!).Outcome);
        _now[0] = 500;
        Assert.False(allocations.Closed);
        Assert.Equal([42L], _worlds.Expired);
        Assert.Empty(_worlds.Released);

        Assert.Equal(204, allocations.Settle(new AllocationSettleRequest(Ticket, allocation.MatchId, [42])).StatusCode);
        Assert.True(allocations.Closed);
        Assert.Equal([allocation.MatchId], _worlds.Released);
    }

    [Fact]
    public void A_result_waits_for_what_plugins_add_even_when_the_reservation_ends_meanwhile()
    {
        using JsonDocument value = JsonDocument.Parse("""{"cause": "Damage"}""");
        RaidAllocations allocations = Allocations();
        Allocation allocation = allocations.Reserve(Request()).Allocation!;
        PlayerRaidEnd end = new(RaidOutcomes.Lost, []);
        _worlds.Ends[42] = end;
        _worlds.Unfinished.Add(42);
        _worlds.Left.Add(42);
        Assert.Null(allocations.Status(new AllocationStatusRequest(null, Ticket)).Allocation!.Results);
        _now[0] = 500;
        Assert.False(allocations.Closed);
        Assert.Empty(_worlds.Released);

        _worlds.Ends[42] = end with { Plugins = new Dictionary<string, JsonElement> { ["tested"] = value.RootElement } };
        _worlds.Unfinished.Clear();
        RaidResult result = Assert.Single(allocations.Status(new AllocationStatusRequest(null, Ticket)).Allocation!.Results!);

        Assert.Equal("Damage", result.Plugins!["tested"].GetProperty("cause").GetString());
        Assert.Equal(204, allocations.Settle(new AllocationSettleRequest(Ticket, allocation.MatchId, [42])).StatusCode);
        Assert.True(allocations.Closed);
        Assert.Equal([allocation.MatchId], _worlds.Released);
    }

    private sealed class FakeWorlds : IWorldLifecycle
    {
        public List<string> Prepared { get; } = [];

        public List<string> Released { get; } = [];

        public HashSet<long> Left { get; } = [];

        public List<long> Expired { get; } = [];

        public bool Fail { get; set; }

        public IReadOnlyList<PlayerLoadout>? Loadouts { get; private set; }

        public IReadOnlyList<CompactPlayerProfile>? Profiles { get; private set; }

        public IReadOnlyList<PlayerAppearance>? Appearances { get; private set; }

        public void Prepare(string matchId, IReadOnlyList<long> players, IReadOnlyList<PlayerLoadout>? loadouts = null, IReadOnlyList<CompactPlayerProfile>? profiles = null,
            IReadOnlyList<PlayerAppearance>? appearances = null)
        {
            Prepared.Add(matchId);
            Loadouts = loadouts;
            Profiles = profiles;
            Appearances = appearances;
            if (Fail)
            {
                throw new WorldPreparationException("test");
            }
        }

        public List<string> Joined { get; } = [];

        public bool RefuseJoin { get; set; }

        public void Join(string matchId, IReadOnlyList<long> players, IReadOnlyList<PlayerLoadout>? loadouts = null, IReadOnlyList<CompactPlayerProfile>? profiles = null,
            IReadOnlyList<PlayerAppearance>? appearances = null)
        {
            if (RefuseJoin)
            {
                throw new WorldPreparationException("test");
            }

            Joined.Add(matchId);
        }

        public List<PlayerAppearance> Updated { get; } = [];

        public bool UpdateAppearance(string matchId, PlayerAppearance appearance)
        {
            Updated.Add(appearance);
            return true;
        }

        public void Leave(string matchId, IReadOnlyList<long> players)
        {
            Expired.AddRange(players);
            Left.UnionWith(players);
        }

        public void Release(string matchId) => Released.Add(matchId);

        public bool AcceptingPlayers(string matchId) => Prepared.Contains(matchId) && !Released.Contains(matchId);

        public bool HasLeft(string matchId, long player) => Left.Contains(player);

        public HashSet<long> Unfinished { get; } = [];

        public bool HasFinalResult(string matchId, long player) => !Unfinished.Contains(player);

        public Dictionary<long, PlayerRaidEnd> Ends { get; } = [];

        public PlayerRaidEnd? Result(string matchId, long player) => Left.Contains(player) ? Ends.GetValueOrDefault(player) : null;
    }
}
