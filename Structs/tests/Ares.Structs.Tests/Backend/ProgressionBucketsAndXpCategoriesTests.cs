using Ares.Structs.Backend.Progression;

namespace Ares.Structs.Tests.Backend;

public sealed class ProgressionBucketsAndXpCategoriesTests
{
    private static readonly long[] s_bucketIds =
    [
        ProgressionBucketTrackingItems.ArmorXp,
        ProgressionBucketTrackingItems.CareerXp,
        ProgressionBucketTrackingItems.FirearmXp,
        ProgressionBucketTrackingItems.LauncherXp,
        ProgressionBucketTrackingItems.SchematicXp,
        ProgressionBucketTrackingItems.SessionScore,
    ];

    private static readonly long[] s_categoryIds =
    [
        XpEventCategoryTrackingItems.DamageArc,
        XpEventCategoryTrackingItems.DamageRaider,
        XpEventCategoryTrackingItems.Explore,
        XpEventCategoryTrackingItems.Extract,
        XpEventCategoryTrackingItems.KillArc,
        XpEventCategoryTrackingItems.KillAssistArc,
        XpEventCategoryTrackingItems.KillAssistRaider,
        XpEventCategoryTrackingItems.KillRaider,
        XpEventCategoryTrackingItems.QuestObjective,
        XpEventCategoryTrackingItems.Scavenge,
        XpEventCategoryTrackingItems.TimeOnSurface,
        XpEventCategoryTrackingItems.XpPoints,
    ];

    [Fact]
    public void Decoded_asset_ids_are_distinct_non_zero_and_match_int32_range()
    {
        long[] all = [.. s_bucketIds, .. s_categoryIds];

        Assert.Equal(6, s_bucketIds.Length);
        Assert.Equal(12, s_categoryIds.Length);
        Assert.Equal(all.Length, all.Distinct().Count());
        Assert.All(all, id => Assert.NotEqual(0L, id));
        Assert.All(all, id => Assert.Equal((int)id, id));
    }

    [Fact]
    public void Decoded_asset_ids_match_pak_values_and_do_not_collide_with_synced_tracking_items()
    {
        long[] all = [.. s_bucketIds, .. s_categoryIds];

        Assert.Equal(-1083540236L, ProgressionBucketTrackingItems.ArmorXp);
        Assert.Equal(-431251557L, ProgressionBucketTrackingItems.CareerXp);
        Assert.Equal(732183126L, ProgressionBucketTrackingItems.SessionScore);
        Assert.Equal(855087851L, XpEventCategoryTrackingItems.DamageArc);
        Assert.Equal(1416318030L, XpEventCategoryTrackingItems.KillArc);
        Assert.Equal(547312144L, XpEventCategoryTrackingItems.Extract);
        Assert.Equal(1672558715L, XpEventCategoryTrackingItems.XpPoints);
        Assert.DoesNotContain(SyncedLevelTrackingItems.RoundsPlayed, all);
    }
}
