using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Ares.Raid.Tests;

public sealed class LoopTimesTests
{
    [Fact]
    public void Empty_summary_reports_zeros()
    {
        LoopTimes times = new();
        JsonObject summary = times.Take();

        Assert.Equal(0, (int)summary["runs"]!);
        Assert.Equal(0.0, (double)summary["total"]!);
        Assert.Equal(0.0, (double)summary["average"]!);
        Assert.Equal(0.0, (double)summary["max"]!);
        Assert.Equal(0, (int)summary["slow"]!);
    }

    [Fact]
    public void Add_records_runs_slow_count_and_take_resets_state()
    {
        LoopTimes times = new();
        long slowStart = Stopwatch.GetTimestamp() - (long)(Stopwatch.Frequency * 0.05);
        long fastStart = Stopwatch.GetTimestamp();

        times.Add(slowStart);
        times.Add(fastStart);

        JsonObject first = times.Take();
        Assert.Equal(2, (int)first["runs"]!);
        Assert.Equal(1, (int)first["slow"]!);
        Assert.True((double)first["total"]! >= 40.0);
        Assert.True((double)first["max"]! >= 40.0);
        Assert.True((double)first["average"]! > 0.0);

        JsonObject second = times.Take();
        Assert.Equal(0, (int)second["runs"]!);
        Assert.Equal(0.0, (double)second["total"]!);
        Assert.Equal(0.0, (double)second["average"]!);
        Assert.Equal(0.0, (double)second["max"]!);
        Assert.Equal(0, (int)second["slow"]!);
    }
}
