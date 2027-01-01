using Ares.Common.Control;
using Ares.Host.Services.Matchmaking;

namespace Ares.Host.Tests;

public sealed class RaidFleetTests : IAsyncLifetime
{
    private const string Ticket = "0b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f";
    private const string OtherTicket = "1b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f";
    private const string ThirdTicket = "2b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f";

    private readonly ManualTime _time = new();
    private readonly FakeRaidStarter _starter = new(new FakeRaidServer { MaxPlayers = 1 }, new FakeRaidServer { MaxPlayers = 1 });

    public async ValueTask InitializeAsync()
    {
        await _starter.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _starter.DisposeAsync();
    }

    [Fact]
    public async Task A_ticket_starts_one_raid_server_and_waits_while_it_starts()
    {
        using RaidFleet fleet = new(_starter, 1, 1, _time);
        _starter.SetReady(false);
        Assert.Null(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        Assert.Null(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        Assert.Equal([0], _starter.Started);

        _starter.SetReady(true);
        Allocation allocation = (await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken))!;
        Assert.Equal(Ticket, (await fleet.StatusAsync(allocation, TestContext.Current.CancellationToken)).TicketId);
        Assert.Equal([0], _starter.Started);
    }

    [Fact]
    public async Task A_server_that_never_answers_is_stopped()
    {
        using RaidFleet fleet = new(_starter, 1, 1, _time);
        _starter.SetReady(false);
        Assert.Null(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        _time.Advance(TimeSpan.FromSeconds(31));
        await Assert.ThrowsAsync<AllocationUnavailableException>(() => fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        Assert.Equal(1, _starter.Stopped);
    }

    [Fact]
    public async Task Capacity_limits_raids_and_an_exited_server_frees_its_slot()
    {
        using RaidFleet fleet = new(_starter, 1, 1, _time);
        Allocation allocation = (await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken))!;
        Assert.Null(await fleet.ReserveAsync(Request(OtherTicket), TestContext.Current.CancellationToken));

        _starter.Exited = true;
        await Assert.ThrowsAsync<AllocationExpiredException>(() => fleet.StatusAsync(allocation, TestContext.Current.CancellationToken));
        _starter.Exited = false;
        Assert.NotNull(await fleet.ReserveAsync(Request(OtherTicket), TestContext.Current.CancellationToken));
        Assert.Equal([0, 0], _starter.Started);
    }

    [Fact]
    public async Task Each_raid_gets_its_own_slot()
    {
        using RaidFleet fleet = new(_starter, 2, 1, _time);
        Assert.NotNull(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        Assert.NotNull(await fleet.ReserveAsync(Request(OtherTicket), TestContext.Current.CancellationToken));
        Assert.Equal([0, 1], _starter.Started);
    }

    [Fact]
    public async Task Cancelling_a_ticket_stops_its_starting_server()
    {
        using RaidFleet fleet = new(_starter, 1, 1, _time);
        _starter.SetReady(false);
        Assert.Null(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        Assert.True(await fleet.CancelAsync(Ticket, TestContext.Current.CancellationToken));
        Assert.Equal(1, _starter.Stopped);
        Assert.Null(await fleet.ReserveAsync(Request(OtherTicket), TestContext.Current.CancellationToken));
        Assert.Equal([0, 0], _starter.Started);
    }

    [Fact]
    public async Task Cancelling_a_ticket_a_running_raid_holds_keeps_its_loadout_reserved()
    {
        using RaidFleet fleet = new(_starter, 1, 1, _time);
        Assert.NotNull(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        Assert.False(await fleet.CancelAsync(Ticket, TestContext.Current.CancellationToken));
        Assert.Equal(0, _starter.Stopped);

        _starter.Exited = true;
        Assert.True(await fleet.CancelAsync(Ticket, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_ticket_joins_a_running_raid_that_has_room()
    {
        _starter.SetMaxPlayers(2);
        using RaidFleet fleet = new(_starter, 2, 2, _time);
        Allocation first = (await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken))!;
        Allocation second = (await fleet.ReserveAsync(Request(OtherTicket, 43), TestContext.Current.CancellationToken))!;
        Assert.Equal(first.MatchId, second.MatchId);
        Assert.Equal([0], _starter.Started);

        Allocation third = (await fleet.ReserveAsync(Request(ThirdTicket, 44), TestContext.Current.CancellationToken))!;
        Assert.NotEqual(first.MatchId, third.MatchId);
        Assert.Equal([0, 1], _starter.Started);
    }

    [Theory]
    [InlineData("Other", null)]
    [InlineData("TheDam", "NightRaid")]
    public async Task A_ticket_never_joins_or_waits_for_a_raid_of_another_scenario_or_map_condition(string scenario, string? condition)
    {
        RaidQueue[] queues = [new("TheDam", null), new(scenario, condition)];
        _starter.SetMaxPlayers(2);
        _starter.SetReady(false);
        using RaidFleet fleet = new(_starter, 2, 2, _time);
        Assert.Null(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        Assert.Null(await fleet.ReserveAsync(Other(OtherTicket, 43), TestContext.Current.CancellationToken));
        Assert.Equal(queues, _starter.Queues);

        _starter.SetReady(true);
        Allocation first = (await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken))!;
        Allocation second = (await fleet.ReserveAsync(Other(OtherTicket, 43), TestContext.Current.CancellationToken))!;
        Allocation third = (await fleet.ReserveAsync(Other(ThirdTicket, 44), TestContext.Current.CancellationToken))!;
        Assert.NotEqual(first.MatchId, second.MatchId);
        Assert.Equal(second.MatchId, third.MatchId);
        Assert.Equal(queues, fleet.Running().Select(raid => raid.Queue));
        return;

        AllocationRequest Other(string ticket, long player) => Request(ticket, player) with { ScenarioName = scenario, MapCondition = condition };
    }

    [Fact]
    public async Task A_ticket_waits_for_a_starting_raid_instead_of_starting_another()
    {
        _starter.SetMaxPlayers(2);
        _starter.SetReady(false);
        using RaidFleet fleet = new(_starter, 2, 2, _time);
        Assert.Null(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        Assert.Null(await fleet.ReserveAsync(Request(OtherTicket, 43), TestContext.Current.CancellationToken));
        Assert.Equal([0], _starter.Started);

        _starter.SetReady(true);
        Allocation first = (await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken))!;
        Assert.Equal(first.MatchId, (await fleet.ReserveAsync(Request(OtherTicket, 43), TestContext.Current.CancellationToken))!.MatchId);
        Assert.Equal([0], _starter.Started);
    }

    [Fact]
    public async Task One_party_leaving_keeps_the_raid_running_for_the_others()
    {
        _starter.SetMaxPlayers(2);
        using RaidFleet fleet = new(_starter, 1, 2, _time);
        Allocation first = (await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken))!;
        Allocation second = (await fleet.ReserveAsync(Request(OtherTicket, 43), TestContext.Current.CancellationToken))!;
        _starter.Servers[0].Drop(Ticket);

        await Assert.ThrowsAsync<AllocationExpiredException>(() => fleet.StatusAsync(first, TestContext.Current.CancellationToken));
        Assert.Equal(0, _starter.Stopped);
        Assert.Equal(OtherTicket, (await fleet.StatusAsync(second, TestContext.Current.CancellationToken)).TicketId);

        _starter.Servers[0].Drop(OtherTicket);
        await Assert.ThrowsAsync<AllocationExpiredException>(() => fleet.StatusAsync(second, TestContext.Current.CancellationToken));
        Assert.Equal(1, _starter.Stopped);
    }

    [Fact]
    public async Task A_ticket_gives_up_after_its_raid_fails_to_start_three_times_and_then_starts_afresh()
    {
        using RaidFleet fleet = new(_starter, 1, 1, _time);
        _starter.SetReady(false);
        Assert.Null(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        _starter.Exited = true;
        _starter.LastError = "ARES-Raid: cannot start: broken content";

        // Each poll finds the last server exited before its raid existed and starts another.
        await Assert.ThrowsAsync<AllocationUnavailableException>(() => fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        RaidStartFailedException failed =
            await Assert.ThrowsAsync<RaidStartFailedException>(() => fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));

        Assert.Equal((3, "ARES-Raid: cannot start: broken content"), (failed.Attempts, failed.LastError));
        Assert.Equal([0, 0, 0], _starter.Started);
        Assert.Equal(3, _starter.Stopped);
        Assert.Empty(fleet.Running());

        _starter.Exited = false;
        _starter.SetReady(true);
        Assert.NotNull(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        Assert.Equal(4, _starter.Started.Count);
    }

    [Fact]
    public async Task A_reserved_raid_clears_the_failed_starts()
    {
        using RaidFleet fleet = new(_starter, 1, 1, _time);
        _starter.SetReady(false);
        Assert.Null(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        _starter.Exited = true;
        await Assert.ThrowsAsync<AllocationUnavailableException>(() => fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        _starter.Exited = false;
        _starter.SetReady(true);
        Allocation allocation = (await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken))!;

        // The raid ends; the same ticket's next raid gets its full attempts again.
        _starter.Exited = true;
        await Assert.ThrowsAsync<AllocationExpiredException>(() => fleet.StatusAsync(allocation, TestContext.Current.CancellationToken));
        _starter.Exited = false;
        _starter.SetReady(false);
        Assert.Null(await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        _starter.Exited = true;

        // ThrowsAsync matches the exact type: the second failed start does not give up yet.
        await Assert.ThrowsAsync<AllocationUnavailableException>(() => fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<RaidStartFailedException>(() => fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_party_too_large_for_remaining_slots_does_not_block_smaller_backfills()
    {
        _starter.SetMaxPlayers(3);
        using RaidFleet fleet = new(_starter, 2, 3, _time);
        Allocation first = (await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken))!;

        // A 3-player squad does not fit into the remaining 2 slots, so it starts a second raid.
        AllocationRequest largeSquad = new(OtherTicket, "TheDam", [43, 44, 45]);
        Allocation second = (await fleet.ReserveAsync(largeSquad, TestContext.Current.CancellationToken))!;
        Assert.NotEqual(first.MatchId, second.MatchId);

        // A solo ticket can still backfill into the first raid because the slot was not marked permanently full.
        Allocation third = (await fleet.ReserveAsync(Request(ThirdTicket, 46), TestContext.Current.CancellationToken))!;
        Assert.Equal(first.MatchId, third.MatchId);
        Assert.Equal([0, 1], _starter.Started);
    }

    [Fact]
    public async Task A_raid_that_did_not_answer_a_ticket_still_takes_the_next_one()
    {
        _starter.SetMaxPlayers(3);
        using RaidFleet fleet = new(_starter, 1, 3, _time);
        Allocation first = (await fleet.ReserveAsync(Request(Ticket), TestContext.Current.CancellationToken))!;

        _starter.SetReady(false);
        Assert.Null(await fleet.ReserveAsync(Request(OtherTicket, 43), TestContext.Current.CancellationToken));

        _starter.SetReady(true);
        Assert.Equal(first.MatchId, (await fleet.ReserveAsync(Request(OtherTicket, 43), TestContext.Current.CancellationToken))?.MatchId);
        Assert.Equal([0], _starter.Started);
    }

    private static AllocationRequest Request(string ticket, long player = 42) => new(ticket, "TheDam", [player]);

    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan delta) => _ticks += delta.Ticks;
    }
}
