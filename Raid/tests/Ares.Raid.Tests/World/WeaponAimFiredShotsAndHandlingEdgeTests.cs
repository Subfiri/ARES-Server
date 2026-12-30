using System.Runtime.CompilerServices;
using Ares.Common.Game.Inventory;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Inventory.Handling;
using Ares.Structs.Core.Geometry;
using static Ares.Raid.Tests.World.HandlingRig;

namespace Ares.Raid.Tests.World;

public sealed class WeaponAimFiredShotsAndHandlingEdgeTests
{
    private static readonly Vector3D s_feet = new(0, 0, 0);
    private static readonly Vector3D s_barrel = new(50, 10, 150);
    private static readonly Vector3D s_camera = new(-100, 30, 170);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WeaponAim_Of_and_CameraPlace_and_Bash_remain_finite(double bad)
    {
        WeaponAim aim = WeaponAim.Of(s_feet, s_barrel, new Vector3D(bad, bad, bad), yaw: bad, pitch: bad, distance: bad, sway: (bad, bad));
        Assert.True(double.IsFinite(aim.From.X) && double.IsFinite(aim.From.Y) && double.IsFinite(aim.From.Z));
        Assert.True(double.IsFinite(aim.Target.X) && double.IsFinite(aim.Target.Y) && double.IsFinite(aim.Target.Z));
        Assert.True(double.IsFinite(aim.Direction.X) && double.IsFinite(aim.Direction.Y) && double.IsFinite(aim.Direction.Z));

        Vector3D cam = WeaponAim.CameraPlace(s_feet, new Vector3D(bad, 20, bad), bad);
        Assert.True(double.IsFinite(cam.X) && double.IsFinite(cam.Y) && double.IsFinite(cam.Z));
        Assert.Equal(20, cam.Y, 1e-9);

        Vector3D bash = WeaponAim.Bash(s_camera, originHeight: 100, yaw: bad, pitch: bad);
        Assert.True(double.IsFinite(bash.X) && double.IsFinite(bash.Y) && double.IsFinite(bash.Z));
    }

    [Fact]
    public void WeaponAim_Of_treats_negative_distance_as_zero()
    {
        WeaponAim negative = WeaponAim.Of(s_feet, s_barrel, s_camera, yaw: 0, pitch: 0, distance: -500);
        WeaponAim zero = WeaponAim.Of(s_feet, s_barrel, s_camera, yaw: 0, pitch: 0, distance: 0);
        Assert.Equal(zero.From, negative.From);
        Assert.Equal(zero.Target, negative.Target);
        Assert.Equal(zero.Direction, negative.Direction);
    }

    [Fact]
    public void FiredShot_Behind_and_Together_reject_negative_indices_and_non_positive_pellets()
    {
        FirearmStats stats = Gun();
        ShotDamage damage = (ShotDamage)RuntimeHelpers.GetUninitializedObject(typeof(ShotDamage));
        FiredShot shot = new(Number: 1, Firearm: "TestGun", Stats: stats, Damage: damage, Gun: Guid.NewGuid());

        Assert.Null(shot.Behind(-1));
        Assert.Null(shot.Behind(-100));
        Assert.Same(shot, shot.Behind(0));

        Assert.Null(shot.Together(pellets: 0, before: 0));
        Assert.Null(shot.Together(pellets: -2, before: 0));
        Assert.Null(shot.Together(pellets: 1, before: -1));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void HandlingMath_Left_and_Lerp_handle_non_finite_inputs(double bad)
    {
        Assert.Equal(0, HandlingMath.Left(time: 0.5, duration: bad));
        Assert.Equal(1, HandlingMath.Left(time: bad, duration: 2));
        Assert.Equal(0, HandlingMath.Left(time: 0.5, duration: 0));
        Assert.Equal(0, HandlingMath.Left(time: 0.5, duration: -1));

        Assert.Equal(3, HandlingMath.Lerp(from: 3, to: 10, share: bad));
        Assert.Equal(6.5, HandlingMath.Lerp(from: 3, to: 10, share: 0.5));
    }
}
