using Ares.Common.Game.Experience;
using Ares.Common.Game.Raids;
using Ares.Common.Logging;
using Ares.Host.Services.Content;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Voice;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Backend.Voice;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="LevelTracks"/>, <see cref="VoiceCredentials"/>,
/// and <see cref="MapConditionTurns"/> input and boundary guards.
/// </summary>
public sealed class LevelVoiceAndRotationGuardTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void LevelTracks_rejects_non_positive_experience_asset_id(long invalidAssetId)
    {
        ExperienceLevels curve = new([100, 300]);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new LevelTracks(curve, invalidAssetId, new OfferRewardPackage([])));
    }

    [Fact]
    public void LevelTracks_States_and_PlayerLevel_clamp_out_of_range_values()
    {
        LevelTracks tracks = new(new ExperienceLevels([100, 300]), 1001, new OfferRewardPackage([]));

        IReadOnlyList<LevelState> low = tracks.States(-50, -3);
        Assert.Equal(0, low[0].CurrentXp);
        Assert.Equal(0, low[1].CurrentXp);
        Assert.Equal(0, low[1].CurrentLevel);

        IReadOnlyList<LevelState> high = tracks.States(long.MaxValue, 10);
        Assert.Equal(10, high[0].CurrentXp);
        Assert.Equal(LevelTracks.MaximumAmount, high[1].CurrentXp);
        Assert.Equal(2, high[1].CurrentLevel);

        Assert.Equal((0, 100L), tracks.PlayerLevel(-10));
        Assert.Equal((2, null), tracks.PlayerLevel(long.MaxValue));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void LevelTracks_ExperienceAt_rejects_out_of_range_levels(int invalidLevel)
    {
        LevelTracks tracks = new(new ExperienceLevels([100, 300]), 1001, new OfferRewardPackage([]));

        Assert.Throws<ArgumentOutOfRangeException>(() => tracks.ExperienceAt(invalidLevel));
    }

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
