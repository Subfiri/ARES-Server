using Ares.Host.Services.Voice;

namespace Ares.Host.Tests;

/// <summary>Focused unit tests for <see cref="ReservedStream"/>.</summary>
public sealed class ReservedStreamTests
{
    private const uint FrameSamples = 60 * 48;

    private sealed class ManualTime : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _timestamp;

        public void Advance(TimeSpan delta) => _timestamp += delta.Ticks;
    }

    [Fact]
    public void Assign_and_Release_update_Speaker_and_preserve_Ssrc()
    {
        ReservedStream stream = new(12345);
        Assert.Equal(12345u, stream.Ssrc);
        Assert.Null(stream.Speaker);

        stream.Assign(null!);
        Assert.Null(stream.Speaker);

        stream.Release();
        Assert.Null(stream.Speaker);
    }

    [Fact]
    public void Map_continues_sequence_and_enforces_minimum_timestamp_gap_across_speaker_changes()
    {
        ManualTime time = new();
        ReservedStream stream = new(999);

        long t0 = time.GetTimestamp();
        (ushort s1, uint ts1) = stream.Map(sequence: 10, timestamp: 1000, t0, time);
        (ushort s2, uint ts2) = stream.Map(sequence: 11, timestamp: 1000 + FrameSamples, t0, time);

        Assert.Equal((ushort)(s1 + 1), s2);
        Assert.Equal(ts1 + FrameSamples, ts2);

        // Simulate a speaker change with an arbitrary new sequence/timestamp only 10 ms later.
        stream.Assign(null!);
        time.Advance(TimeSpan.FromMilliseconds(10));
        long t1 = time.GetTimestamp();
        (ushort s3, uint ts3) = stream.Map(sequence: 500, timestamp: 90000, t1, time);

        Assert.Equal((ushort)(s2 + 1), s3);
        Assert.Equal(ts2 + FrameSamples, ts3);
    }

    [Fact]
    public void Map_uses_elapsed_time_when_silence_exceeds_one_frame()
    {
        ManualTime time = new();
        ReservedStream stream = new(777);

        long t0 = time.GetTimestamp();
        (_, uint ts1) = stream.Map(sequence: 1, timestamp: 100, t0, time);

        // Rebase after 200 ms: 200 * 48 = 9600 samples (> 2880 frame minimum).
        stream.Assign(null!);
        time.Advance(TimeSpan.FromMilliseconds(200));
        long t1 = time.GetTimestamp();
        (_, uint ts2) = stream.Map(sequence: 40, timestamp: 5000, t1, time);

        Assert.Equal(ts1 + 9600u, ts2);
    }

    [Fact]
    public void Map_does_not_regress_high_water_mark_on_out_of_order_packets()
    {
        ManualTime time = new();
        ReservedStream stream = new(555);

        long t0 = time.GetTimestamp();
        (ushort s1, uint ts1) = stream.Map(sequence: 10, timestamp: 1000, t0, time);
        (ushort s2, uint ts2) = stream.Map(sequence: 12, timestamp: 1000 + (2 * FrameSamples), t0, time);
        // Late packet for sequence 11 arrives after 12.
        (ushort sLate, uint tsLate) = stream.Map(sequence: 11, timestamp: 1000 + FrameSamples, t0, time);

        Assert.Equal((ushort)(s1 + 2), s2);
        Assert.Equal((ushort)(s1 + 1), sLate);
        Assert.Equal(ts1 + FrameSamples, tsLate);

        // Next speaker must continue after s2/ts2, not after sLate/tsLate.
        stream.Assign(null!);
        (ushort sNext, uint tsNext) = stream.Map(sequence: 1, timestamp: 0, t0, time);
        Assert.Equal((ushort)(s2 + 1), sNext);
        Assert.Equal(ts2 + FrameSamples, tsNext);
    }

    [Fact]
    public void Map_wraps_sequence_numbers_cleanly_at_ushort_boundary()
    {
        ManualTime time = new();
        ReservedStream stream = new(321);

        long t0 = time.GetTimestamp();
        (ushort s1, _) = stream.Map(sequence: ushort.MaxValue, timestamp: 0, t0, time);
        (ushort s2, _) = stream.Map(sequence: 0, timestamp: FrameSamples, t0, time);

        Assert.Equal((ushort)(s1 + 1), s2);
    }
}
