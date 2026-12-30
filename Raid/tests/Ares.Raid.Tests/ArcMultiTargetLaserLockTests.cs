using Ares.Raid.World.Enemies;

namespace Ares.Raid.Tests;

/// <summary>Tests for <see cref="ArcMultiTargetLaserLock"/> target pruning and slot retargeting.</summary>
public sealed class ArcMultiTargetLaserLockTests
{
    [Fact]
    public void Drops_dead_downed_and_smoke_occluded_targets_and_retargets_freed_slots()
    {
        ArcMultiTargetLaserLock tracker = new(maxLocks: 3);

        ArcMultiTargetLaserLockUpdate initial = tracker.Update(
        [
            new ArcLaserLockCandidate(1, 100, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(2, 200, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(3, 300, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(4, 400, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
        ]);

        Assert.Equal([1, 2, 3], initial.LockedTargets);
        Assert.Empty(initial.DroppedTargets);
        Assert.Equal([1, 2, 3], initial.AcquiredTargets);

        // 1 dies, 2 goes down, 3 enters smoke; 4 and 5 should immediately take freed slots.
        ArcMultiTargetLaserLockUpdate updated = tracker.Update(
        [
            new ArcLaserLockCandidate(1, 100, IsAlive: false, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(2, 200, IsAlive: true, IsDowned: true, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(3, 300, IsAlive: true, IsDowned: false, IsSmokeOccluded: true),
            new ArcLaserLockCandidate(4, 450, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(5, 350, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
        ]);

        Assert.Equal([5, 4], updated.LockedTargets);
        Assert.Equal(3, updated.DroppedTargets.Count);
        Assert.Contains(1, updated.DroppedTargets);
        Assert.Contains(2, updated.DroppedTargets);
        Assert.Contains(3, updated.DroppedTargets);
        Assert.Equal([5, 4], updated.AcquiredTargets);
    }

    [Fact]
    public void Keeps_existing_valid_locks_even_when_a_closer_target_appears()
    {
        ArcMultiTargetLaserLock tracker = new(maxLocks: 2);
        tracker.Update(
        [
            new ArcLaserLockCandidate(10, 500, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(20, 600, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
        ]);

        ArcMultiTargetLaserLockUpdate updated = tracker.Update(
        [
            new ArcLaserLockCandidate(10, 500, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(20, 600, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(30, 100, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
        ]);

        Assert.Equal([10, 20], updated.LockedTargets);
        Assert.Empty(updated.DroppedTargets);
        Assert.Empty(updated.AcquiredTargets);
    }

    [Fact]
    public void Drops_locked_target_that_disappears_from_candidates()
    {
        ArcMultiTargetLaserLock tracker = new(maxLocks: 1);
        tracker.Update([new ArcLaserLockCandidate(1, 200, IsAlive: true, IsDowned: false, IsSmokeOccluded: false)]);

        ArcMultiTargetLaserLockUpdate updated = tracker.Update(
        [
            new ArcLaserLockCandidate(2, 400, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
        ]);

        Assert.Equal([1], updated.DroppedTargets);
        Assert.Equal([2], updated.AcquiredTargets);
        Assert.Equal([2], updated.LockedTargets);
    }

    [Fact]
    public void Clear_removes_all_locked_targets_and_exposes_max_locks()
    {
        ArcMultiTargetLaserLock tracker = new(maxLocks: 2);
        Assert.Equal(2, tracker.MaxLocks);

        tracker.Update([new ArcLaserLockCandidate(1, 150, IsAlive: true, IsDowned: false, IsSmokeOccluded: false)]);
        Assert.Equal([1], tracker.LockedTargets);

        tracker.Clear();
        Assert.Empty(tracker.LockedTargets);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1.0)]
    public void Rejects_non_finite_and_negative_distance_candidates_and_drops_existing_locks(double invalidDistance)
    {
        ArcMultiTargetLaserLock tracker = new(maxLocks: 2);
        tracker.Update(
        [
            new ArcLaserLockCandidate(1, 100, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(2, 200, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
        ]);

        ArcMultiTargetLaserLockUpdate updated = tracker.Update(
        [
            new ArcLaserLockCandidate(1, invalidDistance, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(2, 200, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(3, invalidDistance, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
            new ArcLaserLockCandidate(4, 300, IsAlive: true, IsDowned: false, IsSmokeOccluded: false),
        ]);

        Assert.Equal([1], updated.DroppedTargets);
        Assert.Equal([4], updated.AcquiredTargets);
        Assert.Equal([2, 4], updated.LockedTargets);
    }
}
