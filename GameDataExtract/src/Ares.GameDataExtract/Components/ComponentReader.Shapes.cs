using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Components;

/// <summary>
/// Shape components (box, sphere and capsule components). Their size members lead the class's own chain; each comes
/// from the component or the nearest template that stores it, else from the engine class default.
/// </summary>
internal sealed partial class ComponentReader
{
    private const int ShapeFloatSize = sizeof(float);

    /// <summary>The shape of the box, sphere or capsule component <paramref name="export"/>.</summary>
    /// <param name="package">The component's package.</param>
    /// <param name="export">The component.</param>
    /// <param name="kind">Its kind.</param>
    /// <param name="scriptDefault">The sizes the script class of its actor gives it, for those nothing stores; null for the engine's.</param>
    /// <exception cref="InvalidDataException">
    /// The component or a template cannot be decoded, or its template chain ends at a class default whose sizes are not known.
    /// </exception>
    public ComponentShape Shape(CookedPackage package, ZenExport export, CollisionComponentKind kind, ComponentShape? scriptDefault = null)
    {
        Vector3D? extent = null;
        double? radius = null;
        double? halfHeight = null;
        CookedPackage current = package;
        ZenExport level = export;
        for (int depth = 0; ; depth++)
        {
            UnversionedHeader header = UnversionedHeader.Read(current.Data, CookedPackage.StartOf(level));
            switch (kind)
            {
                case CollisionComponentKind.Box:
                    extent ??= BoxExtent(current, header, 0);
                    break;
                case CollisionComponentKind.Sphere:
                    radius ??= ReadShapeFloat(current, header, SphereComponentMembers.SphereRadius);
                    break;
                case CollisionComponentKind.Capsule:
                    halfHeight ??= ReadShapeFloat(current, header, CapsuleComponentMembers.CapsuleHalfHeight);
                    radius ??= ReadShapeFloat(current, header, CapsuleComponentMembers.CapsuleRadius);
                    break;
                case CollisionComponentKind.StaticMesh:
                case CollisionComponentKind.SplineMesh:
                case CollisionComponentKind.Brush:
                default:
                    throw new InvalidDataException($"A {kind} component has no shape");
            }

            PackageObjectIndex template = level.Template;
            if (template.Kind == PackageObjectKind.ScriptImport)
            {
                string defaultObject = _packages.ScriptPath(template) ?? template.ToString();
                return ShapeWithDefaults(kind, defaultObject, extent ?? scriptDefault?.BoxExtent, radius ?? scriptDefault?.Radius, halfHeight ?? scriptDefault?.HalfHeight);
            }

            if (template.IsNull)
            {
                throw new InvalidDataException("The component has no template");
            }

            if (depth + 1 > SceneResolver.MaxTemplateDepth)
            {
                throw new InvalidDataException("The component's template chain is too long");
            }

            ExportRef next = _packages.Resolve(current, template) ?? throw new InvalidDataException("The component's template cannot be resolved");
            if (next.Export.Class != level.Class)
            {
                throw new InvalidDataException("The component's template has another class");
            }

            (current, level) = (next.Package, next.Export);
        }
    }

    /// <summary>
    /// Half the size of the box component <paramref name="export"/> of a script class that adds only bools to the engine's
    /// box component, along each component axis: from the component or the nearest template that stores it, else the class's
    /// own default.
    /// </summary>
    /// <param name="package">The component's package.</param>
    /// <param name="export">The component.</param>
    /// <param name="scriptBools">How many bools the script class adds; they lead the chain.</param>
    /// <param name="defaultExtent">The script class default's extent on every axis.</param>
    /// <exception cref="InvalidDataException">The component or a template cannot be decoded.</exception>
    public Vector3D ScriptBoxExtent(CookedPackage package, ZenExport export, int scriptBools, double defaultExtent)
    {
        ExportRef? level = new ExportRef(package, export);
        for (int depth = 0; level is { } current; depth++)
        {
            if (depth > SceneResolver.MaxTemplateDepth)
            {
                throw new InvalidDataException("The component's template chain is too long");
            }

            if (BoxExtent(current.Package, UnversionedHeader.Read(current.Package.Data, CookedPackage.StartOf(current.Export)), scriptBools) is { } extent)
            {
                return extent;
            }

            level = Scenes.Template(current.Package, current.Export);
        }

        return new Vector3D(defaultExtent, defaultExtent, defaultExtent);
    }

    /// <summary>The box extent a box component stores itself, behind <paramref name="scriptBools"/> bools of its script class; else <see langword="null"/>.</summary>
    private static Vector3D? BoxExtent(CookedPackage package, UnversionedHeader header, int scriptBools)
    {
        int index = scriptBools + BoxComponentMembers.BoxExtent;
        if (!header.Contains(index))
        {
            return null;
        }

        return header.IsNonZero(index) ? package.ReadVector(ValueOffset(header, index, member => member < scriptBools ? sizeof(bool) : ShapeFloatSize)) : default;
    }

    /// <summary>
    /// The float member <paramref name="index"/> of a shape's own chain when the header stores it (0 when stored as
    /// zero), else <see langword="null"/>.
    /// </summary>
    private static double? ReadShapeFloat(CookedPackage package, UnversionedHeader header, int index)
    {
        if (!header.Contains(index))
        {
            return null;
        }

        return header.IsNonZero(index) ? package.ReadSingle(ShapeMemberOffset(header, index)) : 0;
    }

    /// <summary>Offset of a shape size member's value; the members before it are the shape's 4-byte size members.</summary>
    private static int ShapeMemberOffset(UnversionedHeader header, int index) => ValueOffset(header, index, _ => ShapeFloatSize);

    internal static void ValidateCapsuleShape(double radius, double halfHeight)
    {
        if (!double.IsFinite(radius) || radius < 0 || !double.IsFinite(halfHeight) || halfHeight < 0)
        {
            throw new InvalidDataException($"Invalid capsule dimensions: radius={radius}, halfHeight={halfHeight}");
        }
    }

    private static ComponentShape ShapeWithDefaults(CollisionComponentKind kind, string defaultObject, Vector3D? extent, double? radius, double? halfHeight)
    {
        const double BoxDefault = BoxComponentMembers.DefaultBoxExtent;
        (string knownDefault, bool complete, ComponentShape shape) = kind switch
        {
            CollisionComponentKind.Box => (BoxComponentMembers.DefaultObject, extent is not null,
                new ComponentShape(extent ?? new Vector3D(BoxDefault, BoxDefault, BoxDefault), 0, 0)),
            CollisionComponentKind.Sphere => (SphereComponentMembers.DefaultObject, radius is not null,
                new ComponentShape(default, radius ?? SphereComponentMembers.DefaultSphereRadius, 0)),
            _ => (CapsuleComponentMembers.DefaultObject, radius is not null && halfHeight is not null,
                new ComponentShape(default, radius ?? CapsuleComponentMembers.DefaultCapsuleRadius, halfHeight ?? CapsuleComponentMembers.DefaultCapsuleHalfHeight)),
        };
        if (!complete && defaultObject != knownDefault && defaultObject != OnboardingClasses.CheckpointBoxDefault)
        {
            throw new InvalidDataException($"The shape sizes of class default {defaultObject} are not known");
        }

        if (kind == CollisionComponentKind.Capsule)
        {
            ValidateCapsuleShape(shape.Radius, shape.HalfHeight);
        }

        return shape;
    }
}
