using System.Collections.Frozen;
using System.Collections.Immutable;
using Ares.Common.Game.Players;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory.Handling;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class CarryableDetectorAndSpreadBlendEdgeTests
{
    private const long Raider = 1;
    private const string Crate = "/Game/Test/BP_Crate.BP_Crate_C";
    private const string CellTag = "Carryable.Cell";

    private static WorldCarryables CreateCarryables()
    {
        ImmutableArray<Vector3D> corners =
        [
            .. from x in new[] { -20.0, 20.0 } from y in new[] { -20.0, 20.0 } from z in new[] { -20.0, 20.0 } select new Vector3D(x, y, z),
        ];
        PickupBody body = new("crate", 20 * Math.Sqrt(3), default, corners);
        CarryRelease release = new(new PickupRelease(default, 90, 0), 0, default, false);
        return new WorldCarryables([new CarryableDefinition(Crate, [CellTag], body)], new CarryingRules(0.2, 1000, FrozenSet<string>.Empty), collision: null)
        {
            Carrier = id => id == Raider ? release : null,
        };
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldCarryables_rejects_non_finite_world_seconds(double bad)
    {
        WorldCarryables carryables = CreateCarryables();

        Assert.Throws<ArgumentOutOfRangeException>(() => carryables.Place(Crate, default, default, default, bad));
        Assert.Empty(carryables.All);

        WorldCarryable? placed = carryables.Place(Crate, new Vector3D(50, 0, 0), default, default, worldSeconds: 1);
        Assert.NotNull(placed);
        Assert.True(carryables.PickUp(placed!.Index, Raider));

        Assert.Throws<ArgumentOutOfRangeException>(() => carryables.PutDown(Raider, bad));
        Assert.False(carryables.Hands(Raider).Dropping);

        Assert.Throws<ArgumentOutOfRangeException>(() => carryables.LetGo(Raider, bad));
        Assert.Equal(placed.Index, carryables.Hands(Raider).Object);

        Assert.Throws<ArgumentOutOfRangeException>(() => carryables.Advance(bad));
        Assert.Throws<ArgumentOutOfRangeException>(() => carryables.DropFrom([0], bad));

        Assert.True(carryables.PutDown(Raider, worldSeconds: 2));
        Assert.True(carryables.Hands(Raider).Dropping);
        Assert.Equal(2.2, carryables.Hands(Raider).LetsGoAt);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SpreadBlend_ignores_non_finite_target_value_and_share(double bad)
    {
        StoredRange range = new(0, 10);
        SpreadBlend initial = new(range, From: 1, To: 5, Current: 3);

        SpreadBlend afterToward = initial.Toward(bad);
        Assert.Equal(3, afterToward.From);
        Assert.Equal(3, afterToward.To);
        Assert.Equal(3, afterToward.Current);

        SpreadBlend afterSet = initial.Set(bad);
        Assert.Equal(initial, afterSet);

        SpreadBlend afterAt = initial.At(bad);
        Assert.Equal(initial, afterAt);
    }

    [Fact]
    public void SpreadBlend_interpolates_finite_values_normally()
    {
        StoredRange range = new(0, 10);
        SpreadBlend blend = new SpreadBlend(range).Set(2).Toward(8);

        Assert.Equal(2, blend.From);
        Assert.Equal(8, blend.To);
        Assert.Equal(5, blend.At(0.5).Current, 0.01);
        Assert.Equal(8, blend.At(1).Current, 0.01);
    }
}
