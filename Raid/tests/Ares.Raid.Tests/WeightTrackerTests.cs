using Ares.Raid.World.Inventory;

namespace Ares.Raid.Tests;

/// <summary>Tests for <see cref="WeightTracker"/> immediate recalculation and zero drift.</summary>
public sealed class WeightTrackerTests
{
    [Fact]
    public void Recalculates_immediately_on_pickup_mod_attach_detach_and_drop()
    {
        WeightTracker tracker = new();

        Assert.Equal(3.5, tracker.Pickup(itemId: 1, unitWeight: 3.5), precision: 10);
        Assert.True(tracker.AttachMod(parentItemId: 1, modId: 10, modWeight: 0.4));
        Assert.Equal(3.9, tracker.TotalWeight, precision: 10);

        Assert.Equal(4.9, tracker.Pickup(itemId: 2, unitWeight: 0.25, quantity: 4), precision: 10);
        Assert.True(tracker.DetachMod(parentItemId: 1, modId: 10));
        Assert.Equal(4.5, tracker.TotalWeight, precision: 10);

        Assert.Equal(1.0, tracker.Drop(itemId: 1), precision: 10);
        Assert.Equal(0.0, tracker.Drop(itemId: 2), precision: 10);
    }

    [Fact]
    public void Dropping_parent_item_removes_attached_mod_weight()
    {
        WeightTracker tracker = new();
        tracker.Pickup(itemId: 1, unitWeight: 2.0);
        tracker.AttachMod(parentItemId: 1, modId: 100, modWeight: 0.3);
        tracker.AttachMod(parentItemId: 1, modId: 101, modWeight: 0.2);

        Assert.Equal(2.5, tracker.TotalWeight, precision: 10);
        Assert.Equal(0.0, tracker.Drop(itemId: 1), precision: 10);
        Assert.Equal(0, tracker.ItemCount);
    }

    [Fact]
    public void Repeated_attach_detach_cycles_have_zero_drift()
    {
        WeightTracker tracker = new();
        tracker.Pickup(itemId: 1, unitWeight: 1.0);

        for (int i = 0; i < 1000; i++)
        {
            tracker.AttachMod(parentItemId: 1, modId: 99, modWeight: 0.1);
            tracker.DetachMod(parentItemId: 1, modId: 99);
        }

        Assert.Equal(1.0, tracker.TotalWeight);
    }
}
