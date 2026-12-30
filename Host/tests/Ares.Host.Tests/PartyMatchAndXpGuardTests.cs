using Ares.Common.Logging;
using Ares.Host.Services.Content;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Synthetic unit tests for <see cref="PartyMatches"/> / <see cref="PartyMatch"/> confirmation and start guards,
/// and <see cref="InventoryRules.GiveQuestReward"/> experience bounds.
/// </summary>
public sealed class PartyMatchAndXpGuardTests : IDisposable
{
    private static readonly JsonEventLog s_log = new(TextWriter.Null);
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-party-match-xp-" + Guid.NewGuid().ToString("N"));
    private readonly InventoryCatalog _catalog;
    private readonly InventoryRules _rules;

    public PartyMatchAndXpGuardTests()
    {
        _catalog = SyntheticHost.Catalog(_directory);
        _rules = new InventoryRules(_catalog);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void PartyMatches_Start_rejects_blank_ticket_id(string? ticketId)
    {
        PartyMatches matches = new(raids: null, s_log, maxPartySize: 3, TimeSpan.FromSeconds(10));
        PartyRoster roster = new("party-1", 1, [new PartyRosterMember(1, true)]);

        PartyMatch? started = matches.Start(ticketId!, "TheDam", null, "eu", roster, DateTimeOffset.UnixEpoch);

        Assert.Null(started);
    }

    [Fact]
    public void PartyMatches_Start_rejects_empty_roster()
    {
        PartyMatches matches = new(raids: null, s_log, maxPartySize: 3, TimeSpan.FromSeconds(10));
        PartyRoster roster = new("party-1", 1, []);

        PartyMatch? started = matches.Start("ticket-1", "TheDam", null, "eu", roster, DateTimeOffset.UnixEpoch);

        Assert.Null(started);
    }

    [Fact]
    public void PartyMatch_Confirm_rejects_non_member()
    {
        PartyMatch match = CreateMatch([1, 2], DateTimeOffset.UnixEpoch);

        Assert.False(match.Confirm(999));
        Assert.False(match.AllConfirmed);
        Assert.Equal([1L], match.View().ConfirmedPartyMemberIds);
    }

    [Fact]
    public async Task PartyMatch_Confirm_and_Unconfirmed_stop_after_cancellation()
    {
        DateTimeOffset start = DateTimeOffset.UnixEpoch;
        PartyMatch match = CreateMatch([1, 2], start);

        Assert.Equal(2L, match.Unconfirmed(start.AddSeconds(15), TimeSpan.FromSeconds(10)));
        Assert.True(await match.CancelAsync(1));

        Assert.False(match.Confirm(2));
        Assert.Null(match.Unconfirmed(start.AddSeconds(15), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void PartyMatch_Confirm_marks_member_confirmed_and_clears_unconfirmed()
    {
        DateTimeOffset start = DateTimeOffset.UnixEpoch;
        PartyMatch match = CreateMatch([1, 2], start);

        Assert.Null(match.Unconfirmed(start.AddSeconds(5), TimeSpan.FromSeconds(10)));
        Assert.True(match.Confirm(2));
        Assert.True(match.AllConfirmed);
        Assert.Null(match.Unconfirmed(start.AddSeconds(15), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void GiveQuestReward_clamps_negative_experience_and_caps_at_maximum()
    {
        long xpAsset = _catalog.Levels.ExperienceItemAssetId;
        PlayerInventory baseInv = new(1, new PlayerStash(SyntheticHost.FirstTier, []),
            new PlayerLoadoutState(null, null, null, null, new PlayerItemContainer([]), new PlayerItemContainer([]), new PlayerItemContainer([])))
        {
            Experience = 500,
        };

        PlayerInventory? afterNegative = _rules.GiveQuestReward(baseInv,
            new QuestRewardPackage([new OfferRewardedItem(xpAsset, -250, OwnedItem.FullDurability, [], "", 0, false)]), "etag", 1);
        Assert.NotNull(afterNegative);
        Assert.Equal(500, afterNegative.Experience);

        PlayerInventory? afterOverflow = _rules.GiveQuestReward(baseInv with { Experience = LevelTracks.MaximumAmount - 10 },
            new QuestRewardPackage([new OfferRewardedItem(xpAsset, 100, OwnedItem.FullDurability, [], "", 0, false)]), "etag", 2);
        Assert.NotNull(afterOverflow);
        Assert.Equal(LevelTracks.MaximumAmount, afterOverflow.Experience);
    }

    private static PartyMatch CreateMatch(IReadOnlyList<long> userIds, DateTimeOffset start)
    {
        List<MatchMember> members = [.. userIds.Select(id => new MatchMember(id, null!, null!,
            new NotificationStream(s_log, TimeProvider.System, TimeSpan.FromSeconds(30))))];
        return new PartyMatch("ticket-1", "TheDam", null, "eu", "party-1", members, start, s_log, TimeProvider.System);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
