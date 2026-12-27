using Ares.Raid.World.Movement;

namespace Ares.Raid.Tests.World;

public sealed class FrameChangesTests
{
    [Fact]
    public void Returns_initial_value_before_first_change_and_holds_latest_at_or_before_frame()
    {
        FrameChanges<int> changes = new(initial: 10);

        Assert.Equal(10, changes.At(0));
        Assert.Equal(10, changes.At(5));

        changes.Set(5, 20);
        changes.Set(10, 30);

        Assert.Equal(10, changes.At(4));
        Assert.Equal(20, changes.At(5));
        Assert.Equal(20, changes.At(9));
        Assert.Equal(30, changes.At(10));
        Assert.Equal(30, changes.At(50));
    }

    [Fact]
    public void Setting_same_frame_replaces_previous_value()
    {
        FrameChanges<string> changes = new("idle");
        changes.Set(7, "walk");
        changes.Set(7, "sprint");

        Assert.Equal("idle", changes.At(6));
        Assert.Equal("sprint", changes.At(7));
    }

    [Fact]
    public void Copy_is_independent_and_forget_before_keeps_latest_applicable_change()
    {
        FrameChanges<int> original = new(0);
        original.Set(2, 20);
        original.Set(5, 50);
        original.Set(12, 120);

        FrameChanges<int> copy = original.Copy();
        original.ForgetBefore(6);
        original.Set(20, 200);

        Assert.Equal(0, original.At(0));
        Assert.Equal(50, original.At(5));
        Assert.Equal(50, original.At(6));
        Assert.Equal(120, original.At(12));
        Assert.Equal(200, original.At(20));

        Assert.Equal(0, copy.At(1));
        Assert.Equal(20, copy.At(2));
        Assert.Equal(120, copy.At(20));
    }
}
