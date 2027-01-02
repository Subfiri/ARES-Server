using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Tests;

/// <summary>The bodies of the ARCs that walk on legs.</summary>
public sealed class ArcWalkersTests
{
    private const string Arc = "/Game/Arcs/C_Walker.C_Walker_C";

    [Fact]
    public void A_walker_is_found_by_its_class()
    {
        ArcWalker walker = Walker();

        Assert.Same(walker, new ArcWalkers([walker], Damage()).ByClass[Arc]);
    }

    [Fact]
    public void A_walker_whose_bodies_are_not_its_parts_is_refused()
    {
        ArcWalker walker = Walker();
        (ArcWalkerBody body, ArcWalkerBody leg) = (walker.Bodies[0], walker.Bodies[1]);

        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { ArcClass = "/Game/Other.Other_C" }], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { Bodies = [leg, body] }], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { Bodies = [body, leg with { Bone = "Other" }] }], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { Bodies = [body, leg with { Foot = null }] }], Damage()));
    }

    [Fact]
    public void A_walker_with_a_body_without_size_or_a_spring_that_pushes_away_is_refused()
    {
        ArcWalker walker = Walker();
        (ArcWalkerBody body, ArcWalkerBody leg) = (walker.Bodies[0], walker.Bodies[1]);

        Assert.NotNull(new ArcWalkers([With(new ArcJointSpring(500, 40, null), 200)], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([With(null, 0)], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([With(new ArcJointSpring(-1, 40, null), 200)], Damage()));
        return;

        ArcWalker With(ArcJointSpring? spring, double radius) => walker with { Bodies = [body, leg with { BallRadius = radius, Joint = leg.Joint! with { Spring = spring } }] };
    }

    [Fact]
    public void A_walker_that_carries_a_part_it_does_not_have_is_refused()
    {
        ArcWalker walker = Walker();
        Dictionary<string, ArcDamageModel> damage = Damage();
        damage[Arc] = damage[Arc] with { Parts = [.. damage[Arc].Parts, Part(2, "Armor", 0)] };
        ArcWalkerPart armor = new(2, 0, new Vector3D(50, 20, 10));

        Assert.Empty(new ArcWalkers([walker with { Carried = null }], damage).ByClass[Arc].Carried);
        Assert.Equal([armor], new ArcWalkers([walker with { Carried = [armor] }], damage).ByClass[Arc].Carried);
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { Carried = [armor with { PartId = 3 }] }], damage));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { Carried = [armor with { PartId = 1 }] }], damage));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { Carried = [armor with { BodyPartId = 2 }] }], damage));
    }

    [Fact]
    public void A_walker_with_a_shape_that_is_not_on_it_is_refused()
    {
        ArcWalker walker = Walker();
        ArcBodyShape shape = new(1, 1, [new Vector3D(0, 0, 0), new Vector3D(100, 0, 0), new Vector3D(0, 20, 0)]);

        Assert.Empty(new ArcWalkers([walker with { Shapes = null }], Damage()).ByClass[Arc].Shapes);
        Assert.Equal([shape], new ArcWalkers([walker with { Shapes = [shape] }], Damage()).ByClass[Arc].Shapes);
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { Shapes = [shape with { PartId = 2 }] }], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { Shapes = [shape with { BodyPartId = 2 }] }], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { Shapes = [shape with { Points = [] }] }], Damage()));
    }

    [Fact]
    public void A_walker_with_points_that_are_not_on_it_is_refused()
    {
        ArcWalker walker = Walker();
        ArcSurfacePoints points = new(1, 1, [new Vector3D(0, 20, 0)]);

        Assert.Empty(new ArcWalkers([walker with { SurfacePoints = null }], Damage()).ByClass[Arc].SurfacePoints);
        Assert.Equal([points], new ArcWalkers([walker with { SurfacePoints = [points] }], Damage()).ByClass[Arc].SurfacePoints);
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { SurfacePoints = [points, points] }], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { SurfacePoints = [points with { PartId = 2 }] }], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { SurfacePoints = [points with { BodyPartId = 2 }] }], Damage()));
        Assert.Throws<GameDataException>(() => new ArcWalkers([walker with { SurfacePoints = [points with { Points = [] }] }], Damage()));
    }

    internal static ArcWalker Walker()
    {
        ArcJointFrame frame = new(default, new Vector3D(1, 0, 0), new Vector3D(0, 1, 0));
        return new ArcWalker(Arc,
        [
            new ArcWalkerBody(0, "Body", null, Quaternion.Identity, null),
            new ArcWalkerBody(1, "Leg", new ArcWalkerJoint(0, frame, frame, 0, 0, 40), Quaternion.Identity, new Vector3D(100, 0, 0)),
        ]);
    }

    internal static Dictionary<string, ArcDamageModel> Damage() =>
        new(StringComparer.Ordinal) { [Arc] = new ArcDamageModel(Arc, 0, [Part(0, "Body", -1), Part(1, "Leg", 0)], [new ArcHealthGroup([0], -1, 1)], [], CanFly: false) };

    private static ArcDamagePart Part(int id, string bone, int parent) => new(id, bone, [], ArcResistanceGroup.Normal, parent, 100, false, false, false, false);
}
