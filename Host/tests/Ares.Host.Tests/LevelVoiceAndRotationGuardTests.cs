using Ares.Common.Game.Raids;
using Ares.Common.Logging;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Voice;
using Ares.Structs.Backend.Voice;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="VoiceCredentials"/>
/// and <see cref="MapConditionTurns"/> input and boundary guards.
/// </summary>
public sealed class LevelVoiceAndRotationGuardTests
{
    [Fact]
    public void VoiceCredentials_Issue_rejects_invalid_inputs_and_ignores_whitespace_names()
    {
        VoiceTickets tickets = new(new FixedTimeProvider(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero)));
        JsonEventLog log = new(TextWriter.Null);
        VoiceChatCredentialsRequest all = new("   ", Party: true, Squad: true, Proximity: true);

        Assert.ThrowsAny<ArgumentException>(() => VoiceCredentials.Issue("   ", tickets, 1, null, all, log));
        Assert.Throws<ArgumentOutOfRangeException>(() => VoiceCredentials.Issue("wss://voice.local", tickets, 0, null, all, log));

        VoiceChatCredentials issued = VoiceCredentials.Issue("wss://voice.local", tickets, 42, "   ", all, log);
        Assert.NotNull(issued.Party);
        Assert.Equal("party-vc-42", issued.Party.RoomId);
        Assert.Null(issued.Squad);
        Assert.Null(issued.Proximity);
    }

    [Fact]
    public void MapConditionTurns_rejects_empty_or_null_arguments()
    {
        MapConditionClock clock = new(TimeSpan.FromHours(1), 0, TimeSpan.Zero);

        Assert.Throws<ArgumentNullException>(() => new MapConditionTurns(null!, clock));
        Assert.Throws<ArgumentNullException>(() => new MapConditionTurns([null!], null!));
        Assert.Throws<ArgumentException>(() => new MapConditionTurns([], clock));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
