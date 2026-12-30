using Ares.Common.Game.Enemies;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests.World;

/// <summary>Tests for <see cref="ArcScanner"/> sweep, focus tracking, and non-finite input guards.</summary>
public sealed class ArcScannerTests
{
    private static readonly ArcScanProfile s_profile = new(
        ConeAngle: 30,
        DegreesPerSecond: 90,
        Circles: 3,
        CircleSize: 0.5,
        Response: 4,
        StampPerSecond: 1);

    [Fact]
    public void Sweeps_ground_when_unfocused_and_holds_aim_point_while_following()
    {
        ArcScanner scanner = new(s_profile, height: 1000);
        ArcPose pose = new(new Vector3D(0, 0, 1000), new Vector3D(200, 0, 0), Yaw: 0, Pitch: 0, Flying: true);

        scanner.Update(1.0, pose, height: 1000, focus: null, follows: false);
        Assert.NotNull(scanner.Gaze);
        Assert.Equal(scanner.Gaze.Value, scanner.AimPoint);

        Vector3D heldAim = scanner.AimPoint;
        Vector3D target = new(500, 500, 0);
        scanner.Update(2.0, pose, height: 1000, focus: target, follows: true);
        Assert.Equal(target, scanner.Gaze!.Value);
        Assert.Equal(heldAim, scanner.AimPoint);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Ignores_non_finite_time_height_and_focus_without_poisoning_gaze(double badValue)
    {
        ArcScanner scanner = new(s_profile, height: 1000);
        ArcPose pose = new(new Vector3D(0, 0, 1000), default, Yaw: 0, Pitch: 0, Flying: true);

        scanner.Update(badValue, pose, height: 1000, focus: null, follows: false);
        Assert.Null(scanner.Gaze);

        scanner.Update(1.0, pose, height: 1000, focus: null, follows: false);
        Vector3D initial = Assert.NotNull(scanner.Gaze);

        // Non-finite time must not overwrite _last or Gaze.
        scanner.Update(badValue, pose, height: 500, focus: new Vector3D(100, 0, 0), follows: false);
        Assert.Equal(initial, scanner.Gaze!.Value);

        // Non-finite height and focus must fall back cleanly to valid finite gaze.
        scanner.Update(2.0, pose, height: badValue, focus: new Vector3D(badValue, 0, 0), follows: false);
        Vector3D next = scanner.Gaze!.Value;
        Assert.True(double.IsFinite(next.X) && double.IsFinite(next.Y) && double.IsFinite(next.Z));
    }
}
