using System.Collections.Immutable;
using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Where the objects raiders carry come to rest inside a Harvester, on the maps that have one.</summary>
public sealed class CarryableRestTests
{
    private const double CapsuleRadius = 30;
    private const double CapsuleHalfHeight = 90;
    private const double LongestFallSeconds = 15;

    // Collision meshes touch a surface to about this much, in centimetres.
    private const double Contact = 2;

    [RealDataTheory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.BlueGate)]
    public void Every_object_dropped_in_a_harvester_comes_to_rest_on_its_floor(string map)
    {
        // The power cells lie around the core: whoever carries one there lets go of it at such a place.
        MapData data = RealGameData.Data.Map(map);
        ImmutableArray<string> accepted = data.Harvesters[0].Core.Sectors[0].Box.Drop.Accepts;
        string cell = RealGameData.Data.Carryables.Single(carryable => accepted.Any(carryable.Has)).Class;
        DynamicLootSpawner[] spawners = [.. data.CarryableSpawners.Where(spawner => spawner.Classes.Any(entry => entry.Class == cell))];
        CollisionWorld world = new(RealMaps.Trees(map), [spawners[0].DataLayer!]);
        PickupRelease[] places = [.. spawners.SelectMany(spawner => spawner.Points).SelectMany(point => Around(world, point.Location)).Take(6)];
        Assert.True(places.Length > 3, $"{places.Length} places on {map}");

        foreach (CarryableDefinition carryable in RealGameData.Data.Carryables)
        {
            foreach (PickupRelease place in places)
            {
                CarryRelease release = new(place, 0, default, false);
                PickupFall fall = PickupFall.Throw(world, carryable.Body, place, release.Hands, release.Throw);
                fall.Advance(LongestFallSeconds, int.MaxValue);
                Assert.True(fall.Resting);
                AssertAboveFloor(world, carryable, fall);
            }
        }
    }

    // The middle of the object is above what lies under it, and none of its points far below that.
    private static void AssertAboveFloor(CollisionWorld world, CarryableDefinition carryable, PickupFall fall)
    {
        PickupBody body = carryable.Body!;
        Vector3D center = fall.Rotation.Rotate(body.CenterOfMass);
        Vector3D middle = new(fall.Location.X + center.X, fall.Location.Y + center.Y, fall.Location.Z + center.Z);
        Vector3D above = middle with { Z = middle.Z + body.BoundsRadius };
        CollisionHit floor = Assert.NotNull(world.Raycast(above, -Vector3.UnitZ, 1000, CollisionChannel.WorldDynamic, CollisionComplexity.Simple));
        Assert.True(middle.Z > floor.Point.Z - Contact, $"{body.Item} lies {floor.Point.Z - middle.Z:F0} cm under the floor at {middle}");
        Assert.InRange(middle.Z - floor.Point.Z, -Contact, body.BoundsRadius + Contact);
    }

    // Where a raider can stand a metre around a place, looking at it.
    private static IEnumerable<PickupRelease> Around(CollisionWorld world, Vector3D place)
    {
        foreach (double yaw in (double[])[0, 90, 180, 270])
        {
            (double sine, double cosine) = Math.SinCos(yaw * Math.PI / 180);
            Vector3D above = new(place.X - (100 * cosine), place.Y - (100 * sine), place.Z + 100);
            if (world.SweepSphere(above, above with { Z = above.Z - 300 }, CapsuleRadius, CollisionChannel.Pawn, CollisionComplexity.Simple) is { StartPenetrating: false } ground)
            {
                yield return new PickupRelease(above with { Z = above.Z - ground.Distance - CapsuleRadius }, CapsuleHalfHeight, yaw);
            }
        }
    }
}
