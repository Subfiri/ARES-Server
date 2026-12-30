using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Abilities;

namespace Ares.Raid.Tests.World;

public sealed class ArcMultiTargetLaserTests
{
    private static readonly ArcLaserMultiTarget s_deadEye = new(9, null, 0.25, 0.8, 0.15, null, null, null, null);

    [Fact]
    public void Dead_eye_staggers_windups_and_shots_from_decoded_timings()
    {
        IReadOnlyList<ArcMultiTargetLaserSlot> slots = ArcMultiTargetLaser.Schedule(s_deadEye, [10, 20, 30]);

        Assert.Equal(3, slots.Count);
        Assert.Equal((10UL, 0.0, 1.3), (slots[0].Target, Math.Round(slots[0].WindUpOffsetSeconds, 6), Math.Round(slots[0].FireOffsetSeconds, 6)));
        Assert.Equal((20UL, 0.25, 1.45), (slots[1].Target, Math.Round(slots[1].WindUpOffsetSeconds, 6), Math.Round(slots[1].FireOffsetSeconds, 6)));
        Assert.Equal((30UL, 0.5, 1.6), (slots[2].Target, Math.Round(slots[2].WindUpOffsetSeconds, 6), Math.Round(slots[2].FireOffsetSeconds, 6)));
    }

    [Fact]
    public void Schedule_deduplicates_skips_zero_and_caps_at_max_num_targets()
    {
        ulong[] candidates = [0, 1, 2, 1, 3, 4, 5, 6, 7, 8, 9, 10, 11];
        IReadOnlyList<ArcMultiTargetLaserSlot> slots = ArcMultiTargetLaser.Schedule(s_deadEye, candidates);

        Assert.Equal(9, slots.Count);
        Assert.Equal([1UL, 2UL, 3UL, 4UL, 5UL, 6UL, 7UL, 8UL, 9UL], slots.Select(slot => slot.Target));
        Assert.Equal(2.8, Math.Round(slots[0].FireOffsetSeconds, 6));
        Assert.Equal(4.0, Math.Round(slots[^1].FireOffsetSeconds, 6));
    }

    [Fact]
    public void Empty_or_zero_only_targets_produce_no_slots()
    {
        Assert.Empty(ArcMultiTargetLaser.Schedule(s_deadEye, [0, 0]));
    }
}
