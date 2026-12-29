using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Bodies;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Items;

/// <summary>Reads the shapes sprays (<c>UBaseSprayItem</c>) reach with: the actor that overlaps for them (<c>AOverlapper</c>).</summary>
/// <param name="sources">The game's assets.</param>
internal sealed class SprayShapes(ItemSources sources)
{
    private const string ShapeMember = "OverlapperShapeClass";
    private const string PartBallsMember = "PartOverlappers";

    // The component of AOverlapper whose mesh is the shape.
    private const string ShapeComponent = "StaticMeshComponent";
    private const int Decimals = 2;

    private readonly ArcBlueprints _blueprints = new(sources);
    private readonly ComponentReader _components = new(sources.Packages);
    private readonly BodyLibrary _bodies = new(sources.Packages, CollisionTraceFlag.UseDefault);

    /// <summary>Where a spray's shape is held and what it is made of.</summary>
    /// <param name="sources">The game's assets.</param>
    /// <param name="script">The script class of the spray.</param>
    /// <param name="values">The class default object of the spray.</param>
    /// <param name="balls">What the shape is made of.</param>
    /// <returns>The reach.</returns>
    /// <exception cref="InvalidDataException">A member holds a value of the wrong type.</exception>
    public static SprayReach Reach(ItemSources sources, string script, PropertyBag values, ImmutableArray<SprayBall> balls) => new(
        sources.Number(values, script, "SprayCollisionForwardsOffset", 110),
        sources.Number(values, script, "SprayCollisionUpwardsOffset", 60),
        sources.Number(values, script, "SprayCollisionScale", 2.5),
        balls);

    /// <summary>The balls a spray reaches characters with: the collision of its shape.</summary>
    /// <param name="type">The item class of the spray.</param>
    /// <returns>The balls, before they are scaled.</returns>
    /// <exception cref="InvalidDataException">The class names no shape, or one that is not made of balls only.</exception>
    public ImmutableArray<SprayBall> Balls(ItemClass type)
    {
        ExportRef shape = Shape(type);
        ExportRef component = _blueprints.Component(shape, ShapeComponent) ?? throw new InvalidDataException($"{shape.Path} has no {ShapeComponent}");
        string mesh = _components.StaticMesh(component.Package, component.Export)?.Path ?? throw new InvalidDataException($"{component.Path} has no mesh");
        if (_bodies.GetMeshBody(mesh).Body is not { ConvexHulls: [], Boxes: [], Capsules: [], Spheres: { IsEmpty: false } spheres })
        {
            throw new InvalidDataException($"{mesh} is not made of balls only");
        }

        SceneMembers part = ScenePart.Read(component.Package, component.Export, StaticMeshComponentMembers.ScenePart, NativeTail.StaticMesh);
        (Vector3D location, Rotator rotation, Vector3D scale) = (part.Location ?? default, part.Rotation ?? default, part.Scale ?? Vector3D.One);
        double size = Math.Min(Math.Abs(scale.X), Math.Min(Math.Abs(scale.Y), Math.Abs(scale.Z)));
        return [.. spheres.Select(sphere => new SprayBall(Placed(sphere), Rounded(sphere.Radius * size)))];

        Vector3D Placed(CollisionSphere sphere)
        {
            Vector3D turned = rotation.Rotate(new Vector3D(sphere.Center.X * scale.X, sphere.Center.Y * scale.Y, sphere.Center.Z * scale.Z));
            return Rounded3(new Vector3D(turned.X + location.X, turned.Y + location.Y, turned.Z + location.Z));
        }
    }

    /// <summary>The balls a spray looks for the parts of an ARC with (<c>PartOverlappers</c>).</summary>
    /// <param name="type">The item class of the spray.</param>
    /// <returns>The balls, before they are scaled.</returns>
    /// <exception cref="InvalidDataException">The class names no shape, or one without such balls.</exception>
    public ImmutableArray<SprayBall> PartBalls(ItemClass type)
    {
        ExportRef shape = Shape(type);
        return _blueprints.ScriptHolder(ArcBlueprints.ClassDefault(shape), PartBallsMember) is ({ } own, _) && own.Get<object[]>(PartBallsMember, []) is { Length: > 0 } stored
            ? [.. stored.Cast<(Vector3D Centre, double Radius)>().Select(ball => new SprayBall(Rounded3(ball.Centre), Rounded(ball.Radius)))]
            : throw new InvalidDataException($"{shape.Path} has no {PartBallsMember}");
    }

    private ExportRef Shape(ItemClass type) =>
        sources.Holder(type.DefaultObject, ShapeMember) is ({ } own, { } package)
            ? sources.Packages.Reference(package, own.Get<ObjectReference>(ShapeMember).Value) ?? throw new InvalidDataException($"{type.Path} names no {ShapeMember}")
            : throw new InvalidDataException($"{type.Path} names no {ShapeMember}");

    private static Vector3D Rounded3(Vector3D value) => new(Rounded(value.X), Rounded(value.Y), Rounded(value.Z));

    private static double Rounded(double value) => Math.Round(value, Decimals) + 0.0;
}
