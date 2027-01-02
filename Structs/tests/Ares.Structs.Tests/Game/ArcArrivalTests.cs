using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Tests.Game;

/// <summary>The smoke trail an arriving ARC comes with.</summary>
public sealed class ArcArrivalTests
{
    [Fact]
    public void Its_component_opens_with_the_place_it_falls_to()
    {
        Vector3D place = new(440300, 561700, -39922.7);
        ActorContentBlock block = ArcArrivals.SplineContent(place);

        Assert.True(block.HasRepLayout);
        Assert.Equal(209, block.PayloadBits);
        string bits = Bits(block);
        Assert.Equal("000110000", bits[..9]);
        Assert.Equal("00000000", bits[^8..]);
        BitReader reader = new(block.Payload, block.PayloadBits);
        reader.ReadBits(9);
        Assert.Equal(place, new Vector3D(Double(reader), Double(reader), Double(reader)));
    }

    [Fact]
    public void Its_start_names_the_seconds_until_it_hits()
    {
        ActorContentBlock block = ArcArrivals.Start(5);

        Assert.False(block.HasRepLayout);
        Assert.Equal(77, block.PayloadBits);
        Assert.StartsWith("0101010000011", Bits(block), StringComparison.Ordinal);
        Assert.Equal(5, ArcArrivals.StartSeconds(block));
        Assert.Throws<InvalidPacketException>(() => ArcArrivals.Start(double.NaN));
    }

    [Fact]
    public void Only_heavy_arcs_have_the_heavy_trail()
    {
        ArcClass[] heavy = [Arcs.Rocketeer, Arcs.Vaporizer, Arcs.Turbine];
        Assert.All(heavy, arc => Assert.Equal(ArcArrivals.HeavyTrail, ArcArrivals.TrailOf(arc)));
        Assert.All(Arcs.All.Except(heavy), arc => Assert.Equal(ArcArrivals.Trail, ArcArrivals.TrailOf(arc)));
    }

    // The bits in the order they are sent.
    private static string Bits(ActorContentBlock block)
    {
        BitReader reader = new(block.Payload, block.PayloadBits);
        return string.Concat(Enumerable.Range(0, (int)block.PayloadBits).Select(_ => reader.ReadBit() ? '1' : '0'));
    }

    private static double Double(BitReader reader) => BitConverter.UInt64BitsToDouble(reader.ReadBits(64));
}
