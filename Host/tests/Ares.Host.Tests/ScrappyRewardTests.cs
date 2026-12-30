using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>Verifies Scrappy's 6-minute payout threshold and <c>transactionsDeleted</c> changeset handling.</summary>
public sealed class ScrappyRewardTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Six_minute_payout_threshold_applies_at_360_seconds(bool extracted)
    {
        ScrappyContent scrappy = TestCatalog.Content.Scrappy;
        long level = scrappy.Levels[0];

        Assert.Null(scrappy.Find(level, 59.9, extracted));

        long? oneMinute = scrappy.Find(level, 60.0, extracted);
        long? justUnderSix = scrappy.Find(level, 359.9, extracted);
        long? atSix = scrappy.Find(level, 360.0, extracted);

        Assert.NotNull(oneMinute);
        Assert.Equal(oneMinute, justUnderSix);
        Assert.Equal(60, scrappy.Offer(oneMinute.Value).DurationInSeconds);

        Assert.NotNull(atSix);
        Assert.NotEqual(oneMinute, atSix);
        Assert.Equal(360, scrappy.Offer(atSix.Value).DurationInSeconds);
    }

    [Fact]
    public void Empty_changeset_has_no_deleted_transactions()
    {
        Assert.Empty(Changeset.Empty.Offers.TransactionsDeleted);
        Assert.Empty(Changeset.Empty.Offers.TransactionsCreated);
        Assert.Empty(Changeset.Empty.Offers.TransactionsUpdated);
    }

    [Fact]
    public void Offer_changes_round_trips_transactions_deleted_json()
    {
        OfferChanges empty = new([], [], []);
        string emptyJson = JsonSerializer.Serialize(empty);
        Assert.Contains("\"transactionsDeleted\":[]", emptyJson, StringComparison.Ordinal);
        OfferChanges? roundTrippedEmpty = JsonSerializer.Deserialize<OfferChanges>(emptyJson);
        Assert.NotNull(roundTrippedEmpty);
        Assert.Empty(roundTrippedEmpty.TransactionsDeleted);

        const string WithDeletionJson = """{"transactionsCreated":[],"transactionsUpdated":[],"transactionsDeleted":[{}]}""";
        OfferChanges? parsed = JsonSerializer.Deserialize<OfferChanges>(WithDeletionJson);
        Assert.NotNull(parsed);
        Assert.Single(parsed.TransactionsDeleted);

        string serialized = JsonSerializer.Serialize(parsed);
        Assert.Contains("\"transactionsDeleted\":[{}]", serialized, StringComparison.Ordinal);
    }
}
