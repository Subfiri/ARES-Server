using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests;

public sealed class ClientVelocityClampTests
{
    [Fact]
    public void Normal_velocity_delta_within_limit_passes_through()
    {
        Vector3D prev = new(100, 0, 0);
        Vector3D next = new(200, 0, 0);

        Vector3D result = ClientVelocityClamp.ClampDelta(prev, next, deltaSeconds: 0.1);

        Assert.Equal(next, result);
    }

    [Fact]
    public void Extreme_normal_velocity_spike_is_clamped()
    {
        Vector3D prev = new(0, 0, 0);
        Vector3D spike = new(5000, 0, 0);

        Vector3D result = ClientVelocityClamp.ClampDelta(prev, spike, deltaSeconds: 0.1);

        Assert.Equal(250.0, result.X, precision: 6);
        Assert.Equal(0.0, result.Y, precision: 6);
        Assert.Equal(0.0, result.Z, precision: 6);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void Grapple_zipline_and_knockback_allow_impulse_headroom(bool grappling, bool ziplining, bool knockback)
    {
        Vector3D prev = new(0, 0, 0);
        Vector3D impulse = new(900, 0, 0);

        Vector3D result = ClientVelocityClamp.ClampDelta(
            prev,
            impulse,
            deltaSeconds: 0.1,
            isGrappling: grappling,
            isZiplining: ziplining,
            isKnockback: knockback);

        Assert.Equal(impulse, result);
    }

    [Fact]
    public void Non_finite_velocity_components_are_sanitized()
    {
        Vector3D result = ClientVelocityClamp.ClampDelta(
            new Vector3D(10, double.NaN, 0),
            new Vector3D(double.PositiveInfinity, 20, 0),
            deltaSeconds: 0.1);

        Assert.True(double.IsFinite(result.X));
        Assert.True(double.IsFinite(result.Y));
        Assert.True(double.IsFinite(result.Z));
    }
}
