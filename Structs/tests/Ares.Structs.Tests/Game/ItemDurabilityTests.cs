using Ares.Structs.Game.Inventory;

namespace Ares.Structs.Tests.Game;

public sealed class ItemDurabilityTests
{
    [Theory]
    [InlineData(0, -128)]
    [InlineData(0.001, -128)]
    [InlineData(0.0058, -128)]
    [InlineData(0.0059, -127)]
    [InlineData(0.142501, -93)]
    [InlineData(0.162501, -87)]
    [InlineData(0.344501, -41)]
    [InlineData(0.3625, -36)]
    [InlineData(0.5, -1)]
    [InlineData(0.8625, 92)]
    [InlineData(0.9, 101)]
    [InlineData(0.975, 121)]
    [InlineData(0.9875, 124)]
    [InlineData(0.997, 126)]
    [InlineData(1, 127)]
    public void Durability_spans_the_whole_signed_byte(double durability, int quantized) =>
        Assert.Equal(quantized, ItemDurability.Quantize(durability));

    /// <summary>A gun that loses 433 of 65535 with every shot, as its node holds it.</summary>
    [Fact]
    public void A_gun_wears_shot_by_shot_through_the_steps() =>
        Assert.Equal(
            [255, 253, 252, 250, 248, 247, 245, 243, 241, 240, 238, 236, 235, 233, 231, 230],
            Enumerable.Range(0, 16).Select(shots => ItemDurability.Quantize((65535.0 - (433 * shots)) / 65535) - sbyte.MinValue));
}
