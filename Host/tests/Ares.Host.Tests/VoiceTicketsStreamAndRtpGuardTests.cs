using Ares.Host.Services.Voice;
using Ares.Host.Services.Voice.Media;

namespace Ares.Host.Tests;

public sealed class VoiceTicketsStreamAndRtpGuardTests
{
    [Fact]
    public void VoiceTickets_ThrowsOnNullTimeProvider()
    {
        Assert.Throws<ArgumentNullException>(() => new VoiceTickets(null!));
    }

    [Fact]
    public void VoiceTickets_RejectsInvalidIssueArguments_AndExpiresStaleTokens()
    {
        MutableTimeProvider time = new(DateTimeOffset.UnixEpoch);
        VoiceTickets tickets = new(time);

        Assert.Throws<ArgumentException>(() => tickets.Issue(" ", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => tickets.Issue("room-a", 0));

        string token = tickets.Issue("room-a", 42);
        Assert.NotNull(tickets.Find(token));

        time.Advance(TimeSpan.FromHours(7));
        Assert.Null(tickets.Find(token));
        Assert.Null(tickets.Find(" "));
    }

    [Fact]
    public void ReservedStream_GuardsNullSpeakerAndTime_AndHandlesBackwardsClock()
    {
        ReservedStream stream = new(0x12345678);
        Assert.Throws<ArgumentNullException>(() => stream.Assign(null!));
        Assert.Throws<ArgumentNullException>(() => stream.Map(1, 100, 0, null!));

        MutableTimeProvider time = new(DateTimeOffset.UnixEpoch);
        (ushort seq1, uint ts1) = stream.Map(10, 1000, time.GetTimestamp(), time);
        stream.Assign(new VoiceParticipant(null!, null!, "speaker-2", 0));
        // Force a backwards timestamp delta on rebase; must clamp gap to FrameSamples rather than wrap uint.
        long earlier = time.GetTimestamp() - (TimeSpan.TicksPerSecond * 5);
        (ushort seq2, uint ts2) = stream.Map(1, 500, earlier, time);

        Assert.Equal((ushort)(seq1 + 1), seq2);
        Assert.Equal(ts1 + (60u * 48u), ts2);
    }

    [Fact]
    public void Rtp_GuardsShortPacketsInIsRtcpAudioLevelAndRewrite()
    {
        byte[] shortPacket = [0x80, 200];
        Assert.False(Rtp.IsRtcp(shortPacket));
        Assert.Null(Rtp.AudioLevel(shortPacket));
        Assert.Equal(-1, Rtp.HeaderLength(shortPacket));
        Assert.Equal(0, Rtp.PayloadLength(shortPacket));
        Assert.Throws<ArgumentOutOfRangeException>(() => Rtp.Rewrite(shortPacket, 1, 2, 3, 4));

        // 12-byte RTP header with CC=2 requires 20 bytes; 12 bytes must throw rather than slice out of range.
        byte[] truncatedCsrc = new byte[12];
        truncatedCsrc[0] = 0x82;
        Assert.Throws<ArgumentOutOfRangeException>(() => Rtp.Rewrite(truncatedCsrc, 1, 2, 3, 4));
    }

    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public override long GetTimestamp() => _now.UtcTicks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public void Advance(TimeSpan delta) => _now += delta;
    }
}
