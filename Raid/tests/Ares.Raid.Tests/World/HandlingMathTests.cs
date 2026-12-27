using Ares.Raid.World.Inventory.Handling;
using Ares.Structs.Core.Assets;

namespace Ares.Raid.Tests.World;

public sealed class HandlingMathTests
{
    [Fact]
    public void Left_returns_zero_for_non_positive_duration()
    {
        Assert.Equal(0, HandlingMath.Left(0, 0));
        Assert.Equal(0, HandlingMath.Left(0.5, -1));
    }

    [Fact]
    public void Left_eases_cubically_from_one_to_zero_and_clamps_time()
    {
        Assert.Equal(1, HandlingMath.Left(-1, 2), precision: 9);
        Assert.Equal(1, HandlingMath.Left(0, 2), precision: 9);
        Assert.Equal(0.5, HandlingMath.Left(1, 2), precision: 9);
        Assert.Equal(0, HandlingMath.Left(2, 2), precision: 9);
        Assert.Equal(0, HandlingMath.Left(5, 2), precision: 9);

        // First half: 1 - (0.5^3 / 2) = 0.9375; second half: -((-0.5)^3 / 2) = 0.0625
        Assert.Equal(0.9375, HandlingMath.Left(0.5, 2), precision: 9);
        Assert.Equal(0.0625, HandlingMath.Left(1.5, 2), precision: 9);
    }

    [Fact]
    public void Lerp_interpolates_and_extrapolates_linearly()
    {
        Assert.Equal(10, HandlingMath.Lerp(10, 20, 0), precision: 9);
        Assert.Equal(12.5, HandlingMath.Lerp(10, 20, 0.25), precision: 9);
        Assert.Equal(20, HandlingMath.Lerp(10, 20, 1), precision: 9);
        Assert.Equal(25, HandlingMath.Lerp(10, 20, 1.5), precision: 9);
    }

    [Fact]
    public void First_and_last_return_zero_for_empty_curve_and_endpoints_otherwise()
    {
        Assert.Equal(0, HandlingMath.First([]));
        Assert.Equal(0, HandlingMath.Last([]));

        FloatCurveKey[] keys =
        [
            new(0.25f, 1.0f, CurveInterpolation.Linear, 0, 0),
            new(1.5f, 2.0f, CurveInterpolation.Linear, 0, 0),
            new(3.75f, 0.5f, CurveInterpolation.Linear, 0, 0),
        ];

        Assert.Equal(0.25, HandlingMath.First(keys), precision: 6);
        Assert.Equal(3.75, HandlingMath.Last(keys), precision: 6);
    }
}
