using System.Text.Json;
using Ares.Common.Game.Experience;
using Ares.Common.Testing;
using Ares.Host.Services.Content;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>Covers XP level-bucket rollover, battle pass reconcile state tracking, and expired offer handling.</summary>
public sealed class ProgressionAndOffersTests
{
    private const long DailySeconds = 86_400;

    [Fact]
    public void Experience_rollover_advances_player_level_and_stops_next_total_at_cap()
    {
        ExperienceLevels curve = new([100, 300, 600]);
        LevelTracks tracks = new(curve, experienceItemAssetId: 9001, new OfferRewardPackage([]), ShippedContent.Value.Outpost, ShippedContent.Value.Trials);

        Assert.Equal(3, tracks.LastPlayerLevel);
        Assert.Equal(0, tracks.ExperienceAt(0));
        Assert.Equal(100, tracks.ExperienceAt(1));
        Assert.Equal(600, tracks.ExperienceAt(3));

        Assert.Equal((0, 100L), tracks.PlayerLevel(0));
        Assert.Equal((0, 100L), tracks.PlayerLevel(99));
        Assert.Equal((1, 300L), tracks.PlayerLevel(100));
        Assert.Equal((2, 600L), tracks.PlayerLevel(350));
        Assert.Equal((3, null), tracks.PlayerLevel(600));
        Assert.Equal((3, null), tracks.PlayerLevel(LevelTracks.MaximumAmount));

        IReadOnlyList<LevelState> states = tracks.States(experience: 350, raidsPlayed: 5, rooms: 0);
        Assert.Equal(3, states.Count);
        Assert.Equal(5, states[0].CurrentXp);
        Assert.Equal(2, states[1].CurrentLevel);
        Assert.Equal(350, states[1].CurrentXp);
    }

    [Fact]
    public void Battle_pass_reconcile_response_round_trips_states_and_changeset()
    {
        const string StateJson = """{"battlePassId":1,"isActive":true,"claimedEntries":[10],"claimedPages":[2],"isOwned":false,"ownedTier":"Standard"}""";
        const string Json = $$"""{"changeset":{"items":{"created":[],"updated":[],"deleted":[]},"quests":{"created":[],"updated":[],"createdObjectives":[],"updatedObjectives":[]},"stats":{"scopedPlayerStats":[]},"offers":{"transactionsCreated":[],"transactionsUpdated":[],"transactionsDeleted":[]},"projects":{"createdProjects":[],"updatedProjects":[],"createdGoals":[],"updatedGoals":[]},"notifications":[]},"battlePassStates":[{{StateJson}}]}""";
        BattlePassReconcileResponse? response = JsonSerializer.Deserialize<BattlePassReconcileResponse>(Json);

        Assert.NotNull(response);
        BattlePassState state = Assert.Single(response.BattlePassStates);
        Assert.Equal(1, state.BattlePassId);
        Assert.True(state.IsActive);
        Assert.Equal([10L], state.ClaimedEntries);
        Assert.Equal([2L], state.ClaimedPages);
        Assert.False(state.IsOwned);
        Assert.Equal("Standard", state.OwnedTier);
        Assert.Empty(response.Changeset.Offers.TransactionsDeleted);

        string roundTripped = JsonSerializer.Serialize(response);
        Assert.Contains(StateJson, roundTripped, StringComparison.Ordinal);
        Assert.Contains("\"transactionsDeleted\":[]", roundTripped, StringComparison.Ordinal);
    }

    [Fact]
    public void Expired_offer_transaction_no_longer_lasts_and_deleted_changes_serialize()
    {
        OfferDescription offer = new(
            OfferId: 77,
            OfferType: "shop",
            Title: "Daily Offer",
            LocalizedDescription: "Expires daily",
            OwnerGameAssetId: 0,
            DurationInSeconds: 0,
            IsVisible: true,
            RequiredItems: [],
            CostPackage: new OfferCostPackage([]),
            Cost: new ItemAmountsOfferCost([]),
            RewardPackage: new OfferRewardPackage([]),
            OrderIndex: 0,
            StartDate: OfferDescription.NoDate,
            EndDate: OfferDescription.NoDate,
            Limited: new OfferLimit(DailySeconds, MaxAmount: 1));

        IReadOnlyList<PlayerOfferTransaction>? bought = OfferStock.Buy([], offer, times: 1, now: 10);
        Assert.NotNull(bought);
        PlayerOfferTransaction tx = Assert.Single(bought);
        Assert.True(OfferStock.Lasts(tx, offer, DailySeconds - 1));
        Assert.Equal(1, OfferStock.Bought(tx, offer, DailySeconds - 1));

        // After period expiry, transaction no longer lasts and stock resets for the next period.
        Assert.False(OfferStock.Lasts(tx, offer, DailySeconds));
        Assert.Equal(0, OfferStock.Bought(tx, offer, DailySeconds));

        IReadOnlyList<PlayerOfferTransaction>? rebought = OfferStock.Buy(bought, offer, times: 1, now: DailySeconds + 5);
        Assert.NotNull(rebought);
        Assert.Equal(DailySeconds, Assert.Single(rebought).StartTime);

        OfferChanges deleted = new([], [], [new ChangedOfferTransaction("tx-1", 77, 1, 0)]);
        string json = JsonSerializer.Serialize(deleted);
        Assert.Contains("\"transactionsDeleted\":[", json, StringComparison.Ordinal);
    }
}
