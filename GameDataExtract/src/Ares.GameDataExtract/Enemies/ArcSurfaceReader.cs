using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.GameDataExtract.Enemies;

/// <summary>Reads the points on the parts of an ARC that explosions look at, from the skeletal mesh component of its style.</summary>
internal sealed class ArcSurfaceReader
{
    private const string PointsMember = "PartIdToSurfacePoints";

    /// <summary>The native base class of a skeletal mesh style component, up to the points.</summary>
    private static readonly StructSchema s_skeletalMeshParts = new("ConstructableSkeletalMeshStyleComponent",
    [
        new PropertyField("CSSC_File", PropertyType.Object),
        null,
        null,
        null,
        new PropertyField("VirtualPartBones", PropertyType.SetOf(PropertyType.Name)),
        null,
        null,
        null,
        new PropertyField("DestroyedParts", PropertyType.StructOf(new StructSchema("UnknownPartBits", [null, new PropertyField("UnknownCount", PropertyType.Int32)]))),
        null,
        null,
        new PropertyField("SocketGroups", PropertyType.MapOf(PropertyType.Int32, Holder("UnknownSocketGroups", "UnknownGroups",
            PropertyType.MapOf(PropertyType.Name, Holder("ConstructableSkeletalMeshStyleIDContainer", "IDs", PropertyType.ArrayOf(PropertyType.Name)))))),
        new PropertyField("SocketIDs", PropertyType.MapOf(PropertyType.Int32, Holder("ConstructableSkeletalMeshStylePartSocketIDContainer", "Items",
            PropertyType.MapOf(PropertyType.Name, PropertyType.StructOf(new StructSchema("ConstructableSkeletalMeshStylePartSocketID",
                [new PropertyField("SocketID", PropertyType.Int32), new PropertyField("PartName", PropertyType.Name)])))))),
        new PropertyField(PointsMember, PropertyType.MapOf(PropertyType.Int32, Holder("ConstructableSkeletalMeshStylePartSurfacePointsContainer", "Points",
            PropertyType.ArrayOf(PropertyType.StructOf(EngineStructs.Vector))))),
    ]);

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcSurfaceReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
    }

    /// <summary>The points on the parts of a style.</summary>
    /// <param name="styleClass">The style class.</param>
    /// <returns>The points of each part that has any, by part id, in the space of the part's own bone.</returns>
    /// <exception cref="InvalidDataException">The style has no skeletal mesh component, or none of its parts has points.</exception>
    public IReadOnlyList<(int PartId, Vector3D[] Points)> Read(ExportRef styleClass)
    {
        ExportRef component = _blueprints.Template(styleClass, ArcDebrisReader.StyleComponentClass) ?? throw new InvalidDataException($"{styleClass.Path} has no skeletal mesh component");
        foreach (ExportRef archetype in _sources.Defaults.Archetypes(component))
        {
            StructSchema script = _sources.ChainOf(archetype);
            PropertyBag own = PropertyReader.ReadPrefix(archetype.Package, CookedPackage.StartOf(archetype.Export), new StructSchema(script.Name, script.Members, s_skeletalMeshParts), out _);
            if (own.Contains(PointsMember))
            {
                return
                [
                    .. from part in own.Get<KeyValuePair<object, object>[]>(PointsMember)
                       let points = ((PropertyBag)part.Value).Get<object[]>("Points", []).Cast<Vector3D>().ToArray()
                       where points.Length > 0
                       orderby (int)part.Key
                       select ((int)part.Key, points),
                ];
            }
        }

        throw new InvalidDataException($"{component.Path} has no points on its parts");
    }

    private static PropertyType Holder(string name, string member, PropertyType type) => PropertyType.StructOf(new StructSchema(name, [new PropertyField(member, type)]));
}
