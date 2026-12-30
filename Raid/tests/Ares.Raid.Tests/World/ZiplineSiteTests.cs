using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.Tests.World;

/// <summary>Where a raider can put a zipline up. They stand at the origin with their eyes 160 cm above it and look along X.</summary>
public sealed class ZiplineSiteTests
{
    private const double Eyes = 160;

    // They look at the floor about 20 m ahead.
    private const double Far = 2000;

    private static readonly Rotator s_ahead = At(Far, 0);

    [Fact]
    public void The_near_anchor_stands_in_front_of_the_raider_and_the_far_one_where_they_look()
    {
        ZiplinePlace place = Assert.IsType<ZiplinePlace>(Find(World(Ground()), s_ahead));

        AssertNear(new Vector3D(120, 0, 0), place.Span.Start.Location, 1);
        AssertNear(new Vector3D(Far, 0, 0), place.Span.End.Location, 1);
        AssertNear(new Vector3D(1, 0, 0), place.Span.Start.Rotation.Rotate(new Vector3D(1, 0, 0)), 0.01);
        AssertNear(new Vector3D(-1, 0, 0), place.Span.End.Rotation.Rotate(new Vector3D(1, 0, 0)), 0.01);
        Assert.Equal([0], place.On);
    }

    /// <summary>The cable is 500 to 6000 cm long, and the raider looks no farther than 6000 cm.</summary>
    [Theory]
    [InlineData(600, false)]
    [InlineData(800, true)]
    [InlineData(5900, true)]
    public void It_is_neither_too_short_nor_too_long(double far, bool found) => Assert.Equal(found, Find(World(Ground()), At(far, 0)) is not null);

    /// <summary>A raider who looks over the ground gets the anchor on the ground at the end of their reach.</summary>
    [Fact]
    public void Looking_over_the_ground_finds_the_ground_below()
    {
        ZiplinePlace place = Assert.IsType<ZiplinePlace>(Find(World(Ground()), default));

        Assert.InRange(place.Span.End.Location.X, 5500, 6000);
        Assert.InRange(place.Span.End.Location.Z, -1, 1);
    }

    [Fact]
    public void There_has_to_be_something_in_reach_to_stand_on()
    {
        Assert.Null(Find(World(Ground()), new Rotator(30, 0, 0)));
        Assert.Null(Find(World(new Slab(new Vector3D(Far, 0, -20), new Vector3(300, 300, 20))), s_ahead));
    }

    /// <summary>Something between the anchors blocks the cable, which hangs about three metres up, not the view below it.</summary>
    [Theory]
    [InlineData(300, false)]
    [InlineData(500, true)]
    public void The_way_of_the_cable_has_to_be_free(double height, bool found) =>
        Assert.Equal(found, Find(World(Ground(), new Slab(new Vector3D(Far / 2, 0, height), new Vector3(20, 200, 20))), s_ahead) is not null);

    [Theory]
    [InlineData(320, true)]
    [InlineData(200, false)]
    public void An_anchor_needs_room_above_it(double ceiling, bool found) =>
        Assert.Equal(found, Find(World(Ground(), new Slab(new Vector3D(Far + 40, 0, ceiling + 1), new Vector3(60, 60, 1))), s_ahead) is not null);

    [Fact]
    public void Looking_at_a_low_wall_puts_the_anchor_on_top_of_it()
    {
        ZiplinePlace place = Assert.IsType<ZiplinePlace>(Find(World(Ground(), Wall(200)), At(Far, 120)));

        AssertNear(new Vector3D(Far + 10, 0, 200), place.Span.End.Location, 1);
        AssertNear(new Vector3D(0, 0, 1), Up(place.Span.End), 0.01);
    }

    [Fact]
    public void An_anchor_sticks_out_of_a_high_wall_and_hangs_from_a_ceiling()
    {
        ZiplinePlace wall = Assert.IsType<ZiplinePlace>(Find(World(Ground(), Wall(3000)), At(Far, 700)));
        ZiplinePlace ceiling = Assert.IsType<ZiplinePlace>(Find(World(Ground(), new Slab(new Vector3D(Far, 0, 1020), new Vector3(500, 500, 20))), At(Far, 1000)));

        AssertNear(new Vector3D(Far, 0, 700), wall.Span.End.Location, 1);
        AssertNear(new Vector3D(-1, 0, 0), Up(wall.Span.End), 0.01);
        AssertNear(new Vector3D(Far, 0, 1000), ceiling.Span.End.Location, 1);
        AssertNear(new Vector3D(0, 0, -1), Up(ceiling.Span.End), 0.01);
    }

    [Fact]
    public void It_goes_neither_on_what_the_item_leaves_out_nor_past_an_arc()
    {
        CollisionWorld world = World(Ground());

        Assert.Null(new ZiplineSite(world, WorldPlacedZiplinesTests.Definition, hit => hit.Point.X > 1000, (_, _) => false).Find(new Vector3D(0, 0, Eyes), s_ahead, default));
        Assert.Null(new ZiplineSite(world, WorldPlacedZiplinesTests.Definition, _ => false, (from, to) => from.X < 1000 && to.X > 1000).Find(new Vector3D(0, 0, Eyes), s_ahead, default));
    }

    [Fact]
    public void It_knows_what_it_stands_on()
    {
        CollisionWorld world = World(Ground());
        IReadOnlyList<int> bodies = world.Raise(WorldBarricadesTests.Definition.ActorPackage, new Vector3D(Far, 0, 0), default);

        // The near anchor stands on the floor.
        ZiplinePlace place = Assert.IsType<ZiplinePlace>(Find(world, At(Far, 100)));
        Assert.Equal([0, .. bodies], place.On);
    }

    // The rotation of a raider who looks at a place this far ahead and this high.
    private static Rotator At(double ahead, double height) => new(double.RadiansToDegrees(Math.Atan2(height - Eyes, ahead)), 0, 0);

    private static ZiplinePlace? Find(CollisionWorld world, Rotator aim) =>
        new ZiplineSite(world, WorldPlacedZiplinesTests.Definition, _ => false, (_, _) => false).Find(new Vector3D(0, 0, Eyes), aim, default);

    private static Vector3D Up(DeployPlacement anchor) => anchor.Rotation.Rotate(new Vector3D(0, 0, 1));

    private static void AssertNear(Vector3D expected, Vector3D actual, double tolerance) =>
        Assert.True((Double3.From(expected) - Double3.From(actual)).Length() <= tolerance, $"{actual} is not at {expected}");

    private static Slab Ground() => new(new Vector3D(0, 0, -20), new Vector3(9000, 9000, 20));

    // A thick wall whose front is where the raider looks.
    private static Slab Wall(float height) => new(new Vector3D(Far + 200, 0, height / 2), new Vector3(200, 500, height / 2));

    // Boxes that block sight, and the shapes of a barricade that does.
    private static CollisionWorld World(params Slab[] slabs)
    {
        PlacementFlags sight = CollisionChannelMask.Of(CollisionChannel.Visibility);
        MapCollisionBuilder map = SyntheticMaps.Builder();
        int cell = map.AddCell("/Game/Cell", []);
        foreach (Slab slab in slabs)
        {
            map.AddPlacement(map.AddBody(Body($"slab {slab}", slab.HalfExtents)), cell, SyntheticMaps.At(slab.Center.X, slab.Center.Y, slab.Center.Z), sight);
        }

        MapCollisionBuilder shapes = SyntheticMaps.Builder();
        shapes.AddPlacement(shapes.AddBody(Body("barricade", new Vector3(20, 160, 100))), shapes.AddCell(WorldBarricadesTests.Definition.ActorPackage, []), SyntheticMaps.At(0, 0, 100), sight);
        return new CollisionWorld(new CollisionTrees(map.Build(), shapes.Build()));

        static CollisionBody Body(string name, Vector3 half) => SyntheticMaps.Body(name, boxes: [SyntheticMaps.Box(half)]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
    }

    private readonly record struct Slab(Vector3D Center, Vector3 HalfExtents);
}
