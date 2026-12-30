using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>Where a raider can put a barricade up. They look down at 45 degrees from 160 cm, so they aim at a place 160 cm ahead.</summary>
public sealed class BarricadeSiteTests
{
    private const double Eyes = 160;

    private static readonly Rotator s_down = new(-45, 0, 0);

    [Fact]
    public void It_stands_upright_where_the_raider_aims_and_faces_the_same_way()
    {
        DeployPlacement place = Assert.NotNull(new Site(World(Ground())).Find(default, s_down with { Yaw = 90 }));

        Assert.InRange(ArcRoutesDistance(place.Location, new Vector3D(0, Eyes, 0)), 0, 0.1);
        Assert.Equal(new Rotator(0, 90, 0), place.Rotation);
    }

    [Theory]
    [InlineData(380, true)]
    [InlineData(360, false)]
    public void It_needs_room_above_it(double ceiling, bool found) =>
        Assert.Equal(found, new Site(World(Ground(), new Slab(new Vector3D(Eyes, 0, ceiling + 1), new Vector3(20, 200, 1)))).Find(default, s_down) is not null);

    /// <summary>A narrow ledge needs ground a metre before and behind it, which may be far below.</summary>
    [Theory]
    [InlineData(120, 0, true)]
    [InlineData(80, 0, false)]
    [InlineData(80, 6000, true)]
    [InlineData(80, 7000, false)]
    public void It_does_not_stand_over_the_edge_of_an_abyss(double half, double below, bool found)
    {
        Slab ledge = new(new Vector3D(Eyes, 0, -20), new Vector3((float)half, 500, 20));
        CollisionWorld world = below > 0 ? World(ledge, Ground(-below)) : World(ledge);

        Assert.Equal(found, new Site(world).Find(default, s_down) is not null);
    }

    [Fact]
    public void One_next_to_another_lines_up_with_it()
    {
        Site site = new(World(Ground()));
        RaidBarricade standing = site.Put(new DeployPlacement(new Vector3D(Eyes, 0, 0), default));

        DeployPlacement place = Assert.NotNull(site.Find(new Vector3D(20, 350, 0), s_down with { Yaw = 10 }));

        // Their feet meet, whichever way the new one faces.
        Assert.Equal(10, place.Rotation.Yaw, 3);
        Vector3D theirs = Foot(new DeployPlacement(standing.Location, standing.Rotation), 1);
        Assert.InRange(ArcRoutesDistance(Foot(place, 0), theirs), 0, 0.1);
        Assert.InRange(ArcRoutesDistance(place.Location, standing.Location), 300, 320);
    }

    [Fact]
    public void One_that_is_not_near_another_stays_where_the_raider_aims()
    {
        Site site = new(World(Ground()));
        site.Put(new DeployPlacement(new Vector3D(Eyes, 0, 0), default));

        DeployPlacement place = Assert.NotNull(site.Find(new Vector3D(0, 600, 0), s_down));
        Assert.InRange(ArcRoutesDistance(place.Location, new Vector3D(Eyes, 600, 0)), 0, 0.1);
    }

    [Fact]
    public void It_does_not_go_on_top_of_another()
    {
        Site site = new(World(Ground()));
        site.Put(default);
        Vector3D above = new(0, 0, 500);

        Assert.Null(site.Find(above, new Rotator(-90, 0, 0)));
        Assert.NotNull(new Site(World(Ground(370))).Find(above, new Rotator(-90, 0, 0)));
    }

    [Fact]
    public void Of_two_raiders_who_hold_for_the_same_place_only_the_first_gets_it()
    {
        Site site = new(World(Ground()));
        DeployPlacement place = Assert.NotNull(site.Find(default, s_down));
        Assert.True(site.StillAllowed(place, default));

        site.Put(place);

        Assert.False(site.StillAllowed(place, default));
    }

    [Fact]
    public void It_does_not_go_into_an_arc()
    {
        CollisionWorld world = World(Ground());
        DeployPlacement place = Assert.NotNull(new Site(world).Find(default, s_down));
        Site taken = new(world) { Arcs = (there, box) => there == place && box == WorldBarricadesTests.Definition.Fit.Room };

        Assert.Null(taken.Find(default, s_down));
        Assert.False(taken.StillAllowed(place, default));
        Assert.NotNull(taken.Find(new Vector3D(500, 0, 0), s_down));
    }

    /// <summary>While the button is held, the raider may back off a metre more than the reach.</summary>
    [Theory]
    [InlineData(590, true)]
    [InlineData(610, false)]
    public void The_place_stays_as_long_as_the_raider_is_near(double away, bool allowed)
    {
        Site site = new(World(Ground()));
        DeployPlacement place = Assert.NotNull(site.Find(default, s_down));

        Assert.Equal(allowed, site.StillAllowed(place, new Vector3D(Eyes - away, 0, 0)));
    }

    [Fact]
    public void It_does_not_go_on_a_steep_slope()
    {
        PlacementFlags sight = CollisionChannelMask.Of(CollisionChannel.Visibility);
        MapCollisionBuilder map = SyntheticMaps.Builder();
        int cell = map.AddCell("/Game/Cell", []);
        CollisionBody body = SyntheticMaps.Body("steep", boxes: [SyntheticMaps.Box(new Vector3(3000, 3000, 20))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        map.AddPlacement(map.AddBody(body), cell, SyntheticMaps.At(Eyes, 0, 0, SyntheticMaps.Rotation(60, 0, 1, 0)), sight);
        MapCollisionBuilder shapes = SyntheticMaps.Builder();
        CollisionBody barricadeBody = SyntheticMaps.Body("barricade", boxes: [SyntheticMaps.Box(new Vector3(20, 160, 185))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        shapes.AddPlacement(shapes.AddBody(barricadeBody), shapes.AddCell(WorldBarricadesTests.Definition.ActorPackage, []), SyntheticMaps.At(0, 0, 185), sight);
        CollisionWorld world = new(new CollisionTrees(map.Build(), shapes.Build()));

        Assert.Null(new Site(world).Find(default, s_down));
    }

    [Fact]
    public void It_does_not_go_on_a_capsule_arrival()
    {
        const string CapsulePackage = "/Game/Arrivals/Capsule";
        PlacementFlags sight = CollisionChannelMask.Of(CollisionChannel.Visibility);
        MapCollisionBuilder map = SyntheticMaps.Builder();
        int mapCell = map.AddCell("/Game/Cell", []);
        CollisionBody ground = SyntheticMaps.Body("ground", boxes: [SyntheticMaps.Box(new Vector3(3000, 3000, 20))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        map.AddPlacement(map.AddBody(ground), mapCell, SyntheticMaps.At(0, 0, -20), sight);

        MapCollisionBuilder arrivals = SyntheticMaps.Builder();
        int capsuleCell = arrivals.AddCell(CapsulePackage, []);
        CollisionBody capsuleBody = SyntheticMaps.Body("capsule", boxes: [SyntheticMaps.Box(new Vector3(200, 200, 20))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        arrivals.AddPlacement(arrivals.AddBody(capsuleBody), capsuleCell, SyntheticMaps.At(0, 0, -19), sight);
        CollisionBody barricadeBody = SyntheticMaps.Body("barricade", boxes: [SyntheticMaps.Box(new Vector3(20, 160, 185))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        arrivals.AddPlacement(arrivals.AddBody(barricadeBody), arrivals.AddCell(WorldBarricadesTests.Definition.ActorPackage, []), SyntheticMaps.At(0, 0, 185), sight);

        CollisionWorld world = new(new CollisionTrees(map.Build(), arrivals.Build()), [], [new Arrival(CapsulePackage, new Vector3D(Eyes, 0, 0), default, () => true)]);
        _ = world.TakeGone();

        Assert.Null(new Site(world).Find(default, s_down));
    }

    [Fact]
    public void It_does_not_go_on_a_lift_part()
    {
        PlacementFlags sight = CollisionChannelMask.Of(CollisionChannel.Visibility);
        MapCollisionBuilder map = SyntheticMaps.Builder();
        int cell = map.AddCell("/Game/Cell", []);
        CollisionBody liftBody = SyntheticMaps.Body("lift", boxes: [SyntheticMaps.Box(new Vector3(3000, 3000, 20))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        map.AddPlacement(map.AddBody(liftBody), cell, SyntheticMaps.At(0, 0, -20), sight);
        map.MakeDoorPart("Lift_01", DoorPartKind.LoweredLift);

        MapCollisionBuilder shapes = SyntheticMaps.Builder();
        CollisionBody barricadeBody = SyntheticMaps.Body("barricade", boxes: [SyntheticMaps.Box(new Vector3(20, 160, 185))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        shapes.AddPlacement(shapes.AddBody(barricadeBody), shapes.AddCell(WorldBarricadesTests.Definition.ActorPackage, []), SyntheticMaps.At(0, 0, 185), sight);

        MapCollision built = map.Build();
        CollisionWorld world = new(new CollisionTrees(built, shapes.Build()))
        {
            Doors = new DoorCollision(built, [], new DoorStates([], [])),
        };

        Assert.Null(new Site(world).Find(default, s_down));
    }

    private static double ArcRoutesDistance(Vector3D from, Vector3D to) => (Double3.From(from) - Double3.From(to)).Length();

    // Where a socket of the made-up barricade is.
    private static Vector3D Foot(DeployPlacement place, int socket) =>
        (Double3.From(place.Location) + Double3.From(place.Rotation.Rotate(WorldBarricadesTests.Definition.Fit.Sockets[socket]))).ToVector3D();

    private static Slab Ground(double height = 0) => new(new Vector3D(0, 0, height - 20), new Vector3(3000, 3000, 20));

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
        shapes.AddPlacement(shapes.AddBody(Body("barricade", new Vector3(20, 160, 185))), shapes.AddCell(WorldBarricadesTests.Definition.ActorPackage, []), SyntheticMaps.At(0, 0, 185), sight);
        return new CollisionWorld(new CollisionTrees(map.Build(), shapes.Build()));

        static CollisionBody Body(string name, Vector3 half) => SyntheticMaps.Body(name, boxes: [SyntheticMaps.Box(half)]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
    }

    private readonly record struct Slab(Vector3D Center, Vector3 HalfExtents);

    // The rule over a world, for a raider whose feet are at a place.
    private sealed class Site(CollisionWorld world)
    {
        private readonly WorldBarricades _barricades = new(world, 8, (_, _) => false);

        internal Func<DeployPlacement, LocalBox, bool> Arcs { get; init; } = (_, _) => false;

        private BarricadeSite Rule => new(world, WorldBarricadesTests.Definition, [.. _barricades.Live], [], Arcs);

        internal RaidBarricade Put(DeployPlacement place) => _barricades.Place(new RoundShooter(1, 1, 0, default, false), WorldBarricadesTests.Definition, place, 0);

        internal DeployPlacement? Find(Vector3D feet, Rotator aim) => Rule.Find(feet with { Z = feet.Z + Eyes }, aim);

        internal bool StillAllowed(DeployPlacement place, Vector3D feet) => Rule.StillAllowed(place, feet with { Z = feet.Z + Eyes });
    }
}
