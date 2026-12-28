using Ares.Structs.Backend.Progression;

namespace Ares.Structs.Tests.Backend;

public sealed class RewardPassTrackingItemsTests
{
    [Fact]
    public void Decoded_asset_ids_are_distinct_non_zero_and_match_pak_values()
    {
        long[] ids =
        [
            RewardPassTrackingItems.BattlePassPoints,
            RewardPassTrackingItems.BaseRewardPassPoints,
            RewardPassTrackingItems.LegacyRewardPassPoints,
            RewardPassTrackingItems.FrozenTrailRewardPassPoints,
            RewardPassTrackingItems.FlickeringFlamesRewardPassPoints,
            RewardPassTrackingItems.MilestonePoints,
            RewardPassTrackingItems.ExpeditionReward,
        ];

        Assert.Equal(7, ids.Length);
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id => Assert.NotEqual(0L, id));
        Assert.All(ids, id => Assert.Equal((int)id, id));

        Assert.Equal(1979925731L, RewardPassTrackingItems.BattlePassPoints);
        Assert.Equal(-1430705425L, RewardPassTrackingItems.BaseRewardPassPoints);
        Assert.Equal(-691510602L, RewardPassTrackingItems.LegacyRewardPassPoints);
        Assert.Equal(-1739142570L, RewardPassTrackingItems.FrozenTrailRewardPassPoints);
        Assert.Equal(-1416133629L, RewardPassTrackingItems.FlickeringFlamesRewardPassPoints);
        Assert.Equal(1210921538L, RewardPassTrackingItems.MilestonePoints);
        Assert.Equal(-265967374L, RewardPassTrackingItems.ExpeditionReward);
    }

    [Fact]
    public void Reward_pass_asset_ids_do_not_collide_with_synced_level_tracking_items()
    {
        long[] ids =
        [
            RewardPassTrackingItems.BattlePassPoints,
            RewardPassTrackingItems.BaseRewardPassPoints,
            RewardPassTrackingItems.LegacyRewardPassPoints,
            RewardPassTrackingItems.FrozenTrailRewardPassPoints,
            RewardPassTrackingItems.FlickeringFlamesRewardPassPoints,
            RewardPassTrackingItems.MilestonePoints,
            RewardPassTrackingItems.ExpeditionReward,
        ];

        Assert.DoesNotContain(SyncedLevelTrackingItems.RoundsPlayed, ids);
    }
}
