using Ares.Common.Game.Players;
using Ares.Common.Game.Raids;

namespace Ares.Common.Tests;

public sealed class DownedFlareAndScheduleEdgeTests
{
    private static DownedFlareFlight CreateFlight() => new(
        LifetimeSeconds: 10,
        UpdatesPerSecond: 30,
        SampleSeconds: 1,
        VerticalSpeeds: [100, 100, -100],
        SideSpeedShares: [0.0, 1.0, 0.5],
        MinPeakSideSpeed: 200,
        MaxPeakSideSpeed: 400,
        FallSpeed: 50);

    [Fact]
    public void Downed_flare_time_at_height_handles_non_finite_and_boundary_values()
    {
        DownedFlareFlight flight = CreateFlight();

        Assert.Null(flight.TimeAtHeight(double.NaN));
        Assert.Null(flight.TimeAtHeight(double.PositiveInfinity));
        Assert.Equal(0, flight.TimeAtHeight(double.NegativeInfinity));
        Assert.Equal(0, flight.TimeAtHeight(0));
        Assert.Equal(0, flight.TimeAtHeight(-10));
        Assert.Equal(125, flight.Apex, 6);
        Assert.Null(flight.TimeAtHeight(126));
    }

    [Fact]
    public void Downed_flare_sampling_handles_nan_and_out_of_range_times()
    {
        DownedFlareFlight flight = CreateFlight();

        Assert.True(double.IsNaN(flight.VerticalSpeed(double.NaN)));
        Assert.True(double.IsNaN(flight.SideSpeedShare(double.NaN)));
        Assert.True(double.IsNaN(flight.Height(double.NaN)));

        Assert.Equal(100, flight.VerticalSpeed(-5));
        Assert.Equal(0, flight.SideSpeedShare(-5));
        Assert.Equal(-50, flight.VerticalSpeed(2));
        Assert.Equal(-50, flight.VerticalSpeed(100));
        Assert.Equal(0, flight.SideSpeedShare(2));
        Assert.Equal(0, flight.SideSpeedShare(100));
        Assert.Equal(0, flight.SideDistanceShare(-1));
        Assert.Equal(flight.SideDistanceShare(2), flight.SideDistanceShare(10));
    }

    [Fact]
    public void Map_condition_clock_entry_of_handles_large_turns_without_overflow()
    {
        MapConditionClock clock = new(TimeSpan.FromHours(1), DailyShift: 1);
        long hugeTurn = long.MaxValue / 1000;

        int entry = clock.EntryOf(hugeTurn, 7);
        Assert.InRange(entry, 0, 6);

        Int128 expected = (hugeTurn - (1 * (((Int128)hugeTurn * 3600) / 86400))) % 7;
        Assert.Equal((int)(expected < 0 ? expected + 7 : expected), entry);
    }

    [Fact]
    public void Map_condition_clock_entry_of_handles_negative_turns_and_round_trips_start_of()
    {
        MapConditionClock clock = new(TimeSpan.FromHours(1), DailyShift: 1, UtcOffset: TimeSpan.FromHours(2));

        Assert.InRange(clock.EntryOf(-1, 5), 0, 4);
        Assert.InRange(clock.EntryOf(-25, 5), 0, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.EntryOf(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => clock.EntryOf(0, -3));

        DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        long turn = clock.TurnAt(now);
        long start = clock.StartOf(turn);
        Assert.True(start <= now.ToUnixTimeSeconds());
        Assert.True(start + clock.TurnSeconds > now.ToUnixTimeSeconds());
    }

    [Fact]
    public void Map_condition_rotations_names_deduplicates_and_excludes_nulls()
    {
        MapConditionRotations rotations = new(
            Regular: [null, "NightRaid", "Storm"],
            Optional: ["Storm", null, "Bunker"],
            OffRotation: ["NightRaid", "Special"]);

        Assert.Equal(["NightRaid", "Storm", "Bunker", "Special"], rotations.Names);
    }
}
