using System.Numerics;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;
using static Ares.Raid.Tests.World.Collision.SyntheticMaps;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.Tests.World.Collision;

/// <summary>What of a wall of ice is in the way.</summary>
public sealed class IceWallCollisionTests
{
    private const string Cell = "/Game/Cell";
    private const PlacementFlags Pawn = PlacementFlags.BlocksPawn;

    // Low enough to pass under the upper part of a made-up wall, and high enough to run into it.
    private const double Low = 100;
    private const double High = 300;

    private static readonly PlayerStartCapsule s_raider = PlayerStartCapsule.Group;

    [Fact]
    public void A_wall_is_in_the_way_whole_then_with_its_upper_part_and_then_not_at_all()
    {
        (CollisionWorld world, IceBlockerStates walls) = Doorway(known: true);
        AssertBlocked(world, low: true, high: true);

        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 60, 0));
        AssertBlocked(world, low: false, high: true);
        Assert.Equal([0], world.TakeGone());

        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 60, 0));
        AssertBlocked(world, low: false, high: false);
        Assert.Equal([1], world.TakeGone());

        // Frozen again, it is in the way again, also for ARCs in the air.
        walls.Advance(2 * IceBlockerClasses.DefaultRefreezeDelay);
        AssertBlocked(world, low: true, high: true);
    }

    /// <summary>A wall the raid has no state of stays as the map places it.</summary>
    [Fact]
    public void A_wall_without_a_state_stays_whole()
    {
        (CollisionWorld world, _) = Doorway(known: false);
        AssertBlocked(world, low: true, high: true);
        Assert.Equal([true, false], Enumerable.Range(0, 2).Select(world.Doors!.Stands));
    }

    /// <summary>What stands in the doorway of a wall that freezes again is pushed out of it, as out of anything else.</summary>
    [Fact]
    public void Who_stands_in_a_wall_that_freezes_again_is_pushed_out()
    {
        (CollisionWorld world, IceBlockerStates walls) = Doorway(known: true);
        Vector3D inside = new(10, 0, Low);
        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 100, 0));
        Assert.Null(world.ComputePenetration(inside, Quaternion.Identity, s_raider.Radius, s_raider.HalfHeight, Pawn));

        walls.Advance(2 * IceBlockerClasses.DefaultRefreezeDelay);
        Vector3D push = Assert.NotNull(world.ComputePenetration(inside, Quaternion.Identity, s_raider.Radius, s_raider.HalfHeight, Pawn));
        Assert.Equal((0.0, 0.0), (push.Y, push.Z));
        Assert.Equal(s_raider.Radius, push.X, 0.1);
    }

    [Fact]
    public void A_wall_stays_whole_when_hurt_with_zero_damage()
    {
        (CollisionWorld world, IceBlockerStates walls) = Doorway(known: true);
        Assert.False(walls.Hurt(0, ArcDamageType.Explosive, 0, 0));
        AssertBlocked(world, low: true, high: true);
        Assert.Empty(world.TakeGone());
    }

    /// <summary>Every wall of the real map: whole it stops a raider in its doorway, damaged only what is as high as its upper part, and broken nothing.</summary>
    [RealDataFact]
    public void Every_wall_of_the_map_opens_its_doorway()
    {
        MapCollision map = RealMaps.Collision(GameNames.Maps.PendolaPass);
        IceBlockerStates walls = new(RealMaps.Game(GameNames.Maps.PendolaPass).Map.IceBlockers);
        Assert.SkipWhen(walls.Count == 0, "The game data was extracted before it held the walls of ice.");
        Assert.Equal(14, walls.Count);
        DoorCollision parts = new(map, [], new DoorStates([], []), walls: walls);
        CollisionWorld world = new(RealMaps.Trees(GameNames.Maps.PendolaPass)) { Doors = parts };
        for (int wall = 0; wall < walls.Count; wall++)
        {
            IReadOnlyList<int> whole = parts.Wall(wall, IceBlockerCollision.Full);
            IReadOnlyList<int> half = parts.Wall(wall, IceBlockerCollision.Half);
            Assert.Equal((2, 1), (whole.Count, half.Count));
            Vector3D foot = walls.Design(wall).Location;
            Vector3D top = world.Middle(half);
            (Vector3D start, Vector3D end) = Through(map, whole[0], foot);

            // A raider's feet at the foot of the wall are clear of its upper part.
            Assert.True(map.Placements[half[0]].WorldMinimum.Z > foot.Z + (2 * s_raider.HalfHeight));
            Assert.Equal((true, true), Stops());
            Assert.True(walls.Hurt(wall, ArcDamageType.Explosive, 50, 0));
            Assert.Equal((false, true), Stops());
            Assert.True(walls.Hurt(wall, ArcDamageType.Explosive, 50, 0));
            Assert.Equal((false, false), Stops());
            continue;

            // Whether a raider who walks through the doorway and a ball that flies through its upper part run into the wall.
            (bool Raider, bool Ball) Stops() => (
                world.SweepCapsule(start, end, s_raider.Radius, s_raider.HalfHeight, Pawn) is { } walked && (whole.Contains(walked.Index) || half.Contains(walked.Index)),
                world.SweepSphere(start with { Z = top.Z }, end with { Z = top.Z }, 5, Pawn) is { } flown && (whole.Contains(flown.Index) || half.Contains(flown.Index)));
        }
    }

    /// <summary>The way of a raider through the doorway a wall fills: across the thinnest side of its box, a little above the floor.</summary>
    /// <param name="map">The map's collision.</param>
    /// <param name="whole">The placement of the whole wall.</param>
    /// <param name="foot">Where the map places the wall.</param>
    /// <returns>The middle of the raider on one side of the wall and on the other.</returns>
    internal static (Vector3D From, Vector3D To) Through(MapCollision map, int whole, Vector3D foot)
    {
        (int body, _, Vector3D centre, Quaternion rotation, Vector3 scale, _, _) = map.Placements[whole];
        Vector3 size = map.Bodies[body].Boxes[0].HalfExtents * Vector3.Abs(scale);
        Vector3 across = Vector3.Transform(size.X < size.Y ? Vector3.UnitX : Vector3.UnitY, rotation);
        float reach = Math.Min(size.X, size.Y) + 60;
        double height = foot.Z + s_raider.HalfHeight + 15;
        return (new Vector3D(centre.X - (across.X * reach), centre.Y - (across.Y * reach), height), new Vector3D(centre.X + (across.X * reach), centre.Y + (across.Y * reach), height));
    }

    private static void AssertBlocked(CollisionWorld world, bool low, bool high)
    {
        foreach (CollisionWorld seen in (CollisionWorld[])[world, world.WithoutFoliage])
        {
            Assert.Equal((low, high), (Blocks(seen, Low), Blocks(seen, High)));
        }

        return;

        static bool Blocks(CollisionWorld world, double height) => world.Raycast(new Vector3D(-200, 0, height), Vector3.UnitX, 400, Pawn) is not null;
    }

    // A wall 20 cm thick and 400 cm high, whose upper part starts at 220 cm.
    private static (CollisionWorld World, IceBlockerStates Walls) Doorway(bool known)
    {
        MapCollisionBuilder builder = Builder();
        int cell = builder.AddCell(Cell, []);
        builder.AddPlacement(builder.AddBody(Body("whole", boxes: [Box(new Vector3(10, 100, 200))])), cell, At(0, 0, 200), Pawn);
        builder.MakeDoorPart("Wall", DoorPartKind.WholeIceWall);
        builder.AddPlacement(builder.AddBody(Body("half", boxes: [Box(new Vector3(10, 100, 90))])), cell, At(0, 0, 310), Pawn);
        builder.MakeDoorPart("Wall", DoorPartKind.HalfIceWall);
        MapCollision map = builder.Build();
        IceBlockerStates walls = new([IceBlockerStatesTests.Wall(known ? "Wall" : "Other") with { Cell = Cell }]);
        return (new CollisionWorld(map) { Doors = new DoorCollision(map, [], new DoorStates([], []), walls: walls) }, walls);
    }
}
