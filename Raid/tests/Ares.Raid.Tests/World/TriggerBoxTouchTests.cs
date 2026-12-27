using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class TriggerBoxTouchTests
{
    private static readonly Rotator s_identity = new(0, 0, 0);

    [Fact]
    public void Box_ball_touch_handles_inside_boundary_and_outside()
    {
        TriggerBox box = new(new Vector3D(0, 0, 0), s_identity, new Vector3D(100, 100, 100));

        Assert.True(box.Touches(new Vector3D(0, 0, 0), 1));
        Assert.True(box.Touches(new Vector3D(150, 0, 0), 50));
        Assert.False(box.Touches(new Vector3D(150.1, 0, 0), 50));
    }

    [Fact]
    public void Rotated_box_ball_touch_respects_orientation()
    {
        Rotator yaw45 = new(0, 45, 0);
        TriggerBox box = new(new Vector3D(0, 0, 0), yaw45, new Vector3D(200, 10, 10));

        // Along rotated X axis: clearly inside.
        Assert.True(box.Touches(new Vector3D(100, 100, 0), 1));
        // Along unrotated X axis at 150: far outside rotated thin box.
        Assert.False(box.Touches(new Vector3D(150, 0, 0), 1));
    }

    [Fact]
    public void Box_body_touch_detects_overlap_with_upper_and_lower_capsule()
    {
        PlayerStartCapsule body = new(Radius: 30, HalfHeight: 90);
        TriggerBox overhead = new(new Vector3D(0, 0, 175), s_identity, new Vector3D(50, 50, 10));
        TriggerBox farAbove = new(new Vector3D(0, 0, 200), s_identity, new Vector3D(50, 50, 10));

        Assert.True(overhead.Touches(new Vector3D(0, 0, 0), body));
        Assert.False(farAbove.Touches(new Vector3D(0, 0, 0), body));
    }

    [Fact]
    public void Capsule_body_touch_respects_radius_and_half_length()
    {
        PlayerStartCapsule body = new(Radius: 20, HalfHeight: 80);
        TriggerCapsule capsule = new(new Vector3D(0, 0, 100), s_identity, HalfLength: 50, Radius: 30);

        Assert.True(capsule.Touches(new Vector3D(49, 0, 0), body));
        Assert.False(capsule.Touches(new Vector3D(51, 0, 0), body));
    }
}
