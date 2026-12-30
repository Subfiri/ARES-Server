using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Items;
using Ares.Structs.Core.Geometry;

namespace Ares.GameDataExtract.Tests;

/// <summary>Which broken parts of an ARC the server moves.</summary>
public sealed class ArcDebrisTests
{
    private const string Armor = "Part.Decorator.ID.Armor";
    private const string Head = "Part.Decorator.ID.Head";
    private const string Glass = "Part.Decorator.ID.Glass";

    [Theory]
    [InlineData(400, 201, 20, true)]
    [InlineData(20, 400, 201, true)]
    [InlineData(400, 199, 20, false)]
    [InlineData(200, 400, 200, false)]
    public void The_middle_side_of_a_part_decides(double x, double y, double z, bool moved)
    {
        ArcDebris debris = new(200, null, [new ArcDebrisRule(null, true, false)]);

        Assert.Equal(moved, debris.IsMoved([Armor], [Box(x, y, z)]));
    }

    [Fact]
    public void All_shapes_of_a_part_count_together()
    {
        ArcDebris debris = new(200, null, []);

        Assert.False(debris.IsMoved([Armor], [Box(400, 150, 20)]));
        Assert.True(debris.IsMoved([Armor], [Box(400, 150, 20), [new Vector3D(0, 300, 0)]]));
        Assert.False(debris.IsMoved([Armor], []));
    }

    [Fact]
    public void A_part_that_vanishes_or_stays_on_is_not_moved()
    {
        // The first rule for a part counts.
        ArcDebris debris = new(200, Of(Glass), [new ArcDebrisRule(Of(Head), false, true), new ArcDebrisRule(Of(Head), false, false), new ArcDebrisRule(null, false, true), new ArcDebrisRule(null, true, false)]);

        Assert.False(debris.IsMoved([Glass], [Box(400, 400, 400)]));
        Assert.False(debris.IsMoved([Head], [Box(400, 400, 400)]));
        Assert.True(debris.IsMoved([Armor], [Box(400, 400, 400)]));
    }

    private static Vector3D[] Box(double x, double y, double z) => [new(-x / 2, -y / 2, -z / 2), new(x / 2, y / 2, z / 2)];

    // Any of one tag.
    private static GameplayTagQuery Of(string tag) => new([tag], [0, 1, 1, 1, 0]);
}
