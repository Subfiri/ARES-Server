using System.Numerics;
using Ares.Structs.Game.Inventory;

namespace Ares.Structs.Tests.Game;

public sealed class QuantizedDirectionTests
{
    [Fact]
    public void Zero_direction_compresses_to_zero_angles()
    {
        (sbyte pitch, sbyte yaw) = QuantizedDirection.Compress(Vector3.Zero);

        Assert.Equal((sbyte)0, pitch);
        Assert.Equal((sbyte)0, yaw);
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, 1)]
    [InlineData(0, 0, -1)]
    [InlineData(1, 1, 1)]
    [InlineData(-3, 2, -1)]
    public void Round_trip_preserves_unit_direction_within_quantization_error(float x, float y, float z)
    {
        Vector3 expected = Vector3.Normalize(new Vector3(x, y, z));

        (sbyte pitch, sbyte yaw) = QuantizedDirection.Compress(new Vector3(x, y, z));
        Vector3 actual = QuantizedDirection.Decompress((pitch, yaw));

        Assert.InRange(actual.Length(), 0.999f, 1.001f);
        // Step size is 360 / 254 ≈ 1.42 degrees; worst-case component error stays below ~0.03.
        Assert.True(Vector3.Distance(expected, actual) < 0.03f, $"Expected {expected}, got {actual}");
    }

    [Fact]
    public void Decompress_zero_angles_returns_positive_x_unit_vector()
    {
        Vector3 direction = QuantizedDirection.Decompress((0, 0));

        Assert.Equal(1f, direction.X, 4);
        Assert.Equal(0f, direction.Y, 4);
        Assert.Equal(0f, direction.Z, 4);
    }
}
