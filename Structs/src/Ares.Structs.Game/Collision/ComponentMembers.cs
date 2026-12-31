using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.Collision;

/// <summary>
/// Members of the <c>USceneComponent</c> part of a component's unversioned property chain. A component's chain lists
/// its own class's members first and its parents' after them, so the scene part starts at a class-specific index
/// (<c>ScenePart</c> of each component class); the indices here are relative to that start.
/// </summary>
public static class SceneComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.SceneComponent";

    /// <summary>Index of the scene part in this class's own chain.</summary>
    public const int ScenePart = 0;

    /// <summary><c>AttachParent</c>: export reference (4 bytes, 0 for none).</summary>
    public const int AttachParent = 1;

    /// <summary><c>AttachSocketName</c>: name (8 bytes).</summary>
    public const int AttachSocketName = 2;

    /// <summary>Unknown member, 2 bytes.</summary>
    public const int Unknown3 = 3;

    /// <summary><c>AttachChildren</c>: array of export references.</summary>
    public const int AttachChildren = 4;

    /// <summary><c>ClientAttachedChildren</c>: array of export references.</summary>
    public const int ClientAttachedChildren = 5;

    /// <summary><c>RelativeLocation</c>: vector of three doubles.</summary>
    public const int RelativeLocation = 6;

    /// <summary><c>RelativeRotation</c>: rotator of three doubles (pitch, yaw, roll).</summary>
    public const int RelativeRotation = 7;

    /// <summary><c>RelativeScale3D</c>: vector of three doubles.</summary>
    public const int RelativeScale3D = 8;

    /// <summary>Unknown member, 24 bytes.</summary>
    public const int Unknown9 = 9;

    /// <summary><c>bAbsoluteLocation</c>: one byte.</summary>
    public const int AbsoluteLocation = 11;

    /// <summary><c>bAbsoluteRotation</c>: one byte.</summary>
    public const int AbsoluteRotation = 12;

    /// <summary><c>bAbsoluteScale</c>: one byte.</summary>
    public const int AbsoluteScale = 13;

    /// <summary><c>bVisible</c>: one byte.</summary>
    public const int Visible = 14;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown21 = 21;

    /// <summary><c>Mobility</c>: one byte.</summary>
    public const int Mobility = 29;

    /// <summary>Unknown member: a small struct of one-byte members, framed by its own unversioned header.</summary>
    public const int Unknown32 = 32;

    /// <summary><c>ComponentTags</c>: array of names.</summary>
    public const int ComponentTags = 33;

    /// <summary>Unknown member, 8 bytes.</summary>
    public const int Unknown34 = 34;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown36 = 36;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown38 = 38;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown39 = 39;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown48 = 48;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown50 = 50;

    /// <summary>Unknown member: a delegate, an array of the functions bound to it (<see cref="BoundFunctionSize"/> bytes each).</summary>
    public const int Unknown51 = 51;

    /// <summary>Bytes of a location, rotation or scale value.</summary>
    public const int VectorSize = 24;

    /// <summary>Bytes of an export reference.</summary>
    public const int ReferenceSize = 4;

    /// <summary>Bytes of a name.</summary>
    public const int NameSize = 8;

    /// <summary>Bytes of a function bound to a delegate: the export it is called on and its name.</summary>
    public const int BoundFunctionSize = ReferenceSize + NameSize;

    /// <summary>
    /// Bytes of the value of a fixed-size scene member other than the location, rotation, scale, attach parent and
    /// socket name; <see langword="null"/> for arrays, structs and unknown members.
    /// </summary>
    public static int? FixedValueSize(int member) => member switch
    {
        Unknown3 => 2,
        Unknown9 => VectorSize,
        AbsoluteLocation or AbsoluteRotation or AbsoluteScale or Visible or Unknown21 or Mobility => 1,
        Unknown34 => 8,
        Unknown36 or Unknown38 or Unknown39 or Unknown48 or Unknown50 => 1,
        _ => null,
    };
}

/// <summary>Members of the <c>UPrimitiveComponent</c> part of a component's chain, which comes right before the scene part.</summary>
public static class PrimitiveComponentMembers
{
    /// <summary><c>BodyInstance</c> (an <c>FBodyInstance</c> struct) is this many members before the scene part.</summary>
    public const int BodyInstanceBeforeScenePart = 16;

    /// <summary><c>OnComponentBeginOverlap</c>, who listens for something entering it, is this many members before the scene part.</summary>
    public const int BeginOverlapBeforeScenePart = 14;

    /// <summary><c>OnComponentEndOverlap</c>, who listens for something leaving it, is this many members before the scene part.</summary>
    public const int EndOverlapBeforeScenePart = 13;
}

/// <summary>Members of a <c>UStaticMeshComponent</c>'s own chain (its own, mesh and primitive members, then the scene part).</summary>
public static class StaticMeshComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.StaticMeshComponent";

    /// <summary>Unknown member, 4 bytes.</summary>
    public const int Unknown0 = 0;

    /// <summary><c>WireframeColorOverride</c>: a colour, 4 bytes.</summary>
    public const int WireframeColorOverride = 3;

    /// <summary><c>StaticMesh</c>: object reference (4 bytes).</summary>
    public const int StaticMesh = 4;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown11 = 11;

    /// <summary><c>bUseDefaultCollision</c>: one byte; when set the mesh's own body setup decides the collision.</summary>
    public const int UseDefaultCollision = 24;

    /// <summary>
    /// <c>StreamingTextureData</c>: array of <c>FStreamingTextureBuildInfo</c> structs, each framed by its own unversioned
    /// header (see <see cref="StreamingTextureBuildInfoMembers"/>).
    /// </summary>
    public const int StreamingTextureData = 45;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown48 = 48;

    /// <summary>Unknown member, 4 bytes.</summary>
    public const int Unknown49 = 49;

    /// <summary>
    /// <c>OverrideMaterials</c>: array of object references, the materials that replace the mesh's materials slot by slot
    /// (a null entry keeps the mesh's).
    /// </summary>
    public const int OverrideMaterials = 51;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown63 = 63;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown66 = 66;

    /// <summary>Unknown member, one byte.</summary>
    public const int Unknown101 = 101;

    /// <summary>Index of the scene part.</summary>
    public const int ScenePart = 173;

    /// <summary>Index of <c>BodyInstance</c>.</summary>
    public const int BodyInstance = ScenePart - PrimitiveComponentMembers.BodyInstanceBeforeScenePart;

    /// <summary>Bytes of the value of a fixed-size member before <see cref="BodyInstance"/>; <see langword="null"/> when unknown.</summary>
    public static int? FixedValueSize(int member) => member switch
    {
        Unknown0 or WireframeColorOverride or StaticMesh => 4,
        Unknown11 or UseDefaultCollision or Unknown48 or Unknown63 or Unknown66 or Unknown101 => 1,
        Unknown49 => 4,
        _ => null,
    };
}

/// <summary>Members of the unversioned <c>FStreamingTextureBuildInfo</c> struct.</summary>
public static class StreamingTextureBuildInfoMembers
{
    /// <summary>Members of the struct's chain.</summary>
    public const int MemberCount = 3;

    /// <summary>Bytes of each member's value (a packed box, a texture index and a texel factor).</summary>
    public const int ValueSize = 4;
}

/// <summary>
/// Members of a <c>USplineMeshComponent</c> (a static mesh component bent along a spline): its own members come first,
/// then the static mesh component's from <see cref="StaticMeshPart"/>. Own members not listed here are not decoded.
/// </summary>
public static class SplineMeshComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.SplineMeshComponent";

    /// <summary><c>SplineParams</c>: an <c>FSplineMeshParams</c> struct (see <see cref="SplineMeshParamsMembers"/>).</summary>
    public const int SplineParams = 0;

    /// <summary><c>CachedMeshBodySetupGuid</c>: a GUID (16 bytes).</summary>
    public const int CachedMeshBodySetupGuid = 3;

    /// <summary>Unknown member, a float.</summary>
    public const int Unknown4 = 4;

    /// <summary><c>BodySetup</c>: object reference (4 bytes) to the component's own body setup.</summary>
    public const int BodySetup = 5;

    /// <summary>Index where the static mesh component part (<see cref="StaticMeshComponentMembers"/>) starts.</summary>
    public const int StaticMeshPart = 12;

    /// <summary>Index of the scene part.</summary>
    public const int ScenePart = StaticMeshPart + StaticMeshComponentMembers.ScenePart;

    /// <summary>The class default's up direction of the spline frame.</summary>
    public static Vector3D DefaultSplineUpDirection => new(0, 0, 1);

    /// <summary>Bytes of the value of a fixed-size own member; <see langword="null"/> for the struct member and unknown members.</summary>
    public static int? FixedValueSize(int member) => member switch
    {
        CachedMeshBodySetupGuid => 16,
        Unknown4 or BodySetup => 4,
        _ => null,
    };
}

/// <summary>
/// Members of the unversioned <c>FSplineMeshParams</c> struct: the cubic Hermite segment a spline mesh follows (in
/// component space) and the scale, roll and offset of the mesh at both ends. Vectors are three doubles, 2D vectors two
/// doubles, rolls floats in radians.
/// </summary>
public static class SplineMeshParamsMembers
{
    public const int StartPosition = 0;
    public const int StartTangent = 1;
    public const int StartScale = 2;
    public const int StartRoll = 3;
    public const int EndRoll = 4;
    public const int StartOffset = 5;
    public const int EndPosition = 6;
    public const int EndScale = 7;
    public const int EndTangent = 8;
    public const int EndOffset = 9;

    /// <summary>Members of the struct's chain.</summary>
    public const int MemberCount = 10;

    /// <summary>
    /// The class default's value of a member, which a component that does not store the member keeps: a segment of
    /// length 100 along X with unit scale, no roll and no offset.
    /// </summary>
    public static IReadOnlyList<double> DefaultValue(int member) => member switch
    {
        StartTangent or EndPosition or EndTangent => [100, 0, 0],
        StartScale or EndScale => [1, 1],
        StartPosition => [0, 0, 0],
        StartOffset or EndOffset => [0, 0],
        StartRoll or EndRoll => [0],
        _ => throw new ArgumentOutOfRangeException(nameof(member)),
    };

    /// <summary>Bytes of a member's value.</summary>
    public static int ValueSize(int member) => member switch
    {
        StartPosition or StartTangent or EndPosition or EndTangent => 3 * sizeof(double),
        StartScale or StartOffset or EndScale or EndOffset => 2 * sizeof(double),
        StartRoll or EndRoll => sizeof(float),
        _ => throw new ArgumentOutOfRangeException(nameof(member)),
    };
}

/// <summary>Chain facts of a <c>UBrushComponent</c> (the collision of volumes such as blocking volumes).</summary>
public static class BrushComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.BrushComponent";

    /// <summary>Index of the scene part.</summary>
    public const int ScenePart = 119;
}

/// <summary>Chain facts of a <c>UBoxComponent</c>.</summary>
public static class BoxComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.BoxComponent";

    /// <summary>Path of the class default object, which the default extent below belongs to.</summary>
    public const string DefaultObject = "/Script/Engine.Default__BoxComponent";

    /// <summary><c>BoxExtent</c>: half the box size along each component axis, a vector of three doubles.</summary>
    public const int BoxExtent = 0;

    /// <summary>The class default's <c>BoxExtent</c> on every axis.</summary>
    public const double DefaultBoxExtent = 32;

    /// <summary>Index of the scene part.</summary>
    public const int ScenePart = 126;
}

/// <summary>Chain facts of a <c>USphereComponent</c>.</summary>
public static class SphereComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.SphereComponent";

    /// <summary>Path of the class default object, which the default radius below belongs to.</summary>
    public const string DefaultObject = "/Script/Engine.Default__SphereComponent";

    /// <summary><c>SphereRadius</c>: float.</summary>
    public const int SphereRadius = 0;

    /// <summary>The class default's <c>SphereRadius</c>.</summary>
    public const float DefaultSphereRadius = 32;

    /// <summary>Index of the scene part.</summary>
    public const int ScenePart = 126;
}

/// <summary>Chain facts of a <c>UCapsuleComponent</c>: a capsule along the component's Z axis.</summary>
public static class CapsuleComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.CapsuleComponent";

    /// <summary>Path of the class default object, which the default sizes below belong to.</summary>
    public const string DefaultObject = "/Script/Engine.Default__CapsuleComponent";

    /// <summary><c>CapsuleHalfHeight</c>: float, half the capsule's height including its caps.</summary>
    public const int CapsuleHalfHeight = 0;

    /// <summary><c>CapsuleRadius</c>: float.</summary>
    public const int CapsuleRadius = 1;

    /// <summary>The class default's <c>CapsuleHalfHeight</c>.</summary>
    public const float DefaultCapsuleHalfHeight = 44;

    /// <summary>The class default's <c>CapsuleRadius</c>.</summary>
    public const float DefaultCapsuleRadius = 22;

    /// <summary>Index of the scene part.</summary>
    public const int ScenePart = 127;
}

/// <summary>
/// Chain facts of a <c>USplineComponent</c> (a parent that spline meshes attach to, or a path's spline): its own members
/// come first, the scene part follows.
/// </summary>
public static class SplineComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.SplineComponent";

    /// <summary>
    /// <c>Spline</c>, the first member: a struct with a native serializer, one byte that is zero when it holds no data. The
    /// curves are then those of <see cref="SplineCurves"/>.
    /// </summary>
    public const string Spline = "Spline";

    /// <summary><c>SplineCurves</c>, the second member: <see cref="SplineCurvesMembers.Schema"/>.</summary>
    public const string SplineCurves = "SplineCurves";

    /// <summary><c>bClosedLoop</c>: a bool, whether the spline's last point joins its first (false by default).</summary>
    public const int ClosedLoop = 9;

    /// <summary>Index of the scene part.</summary>
    public const int ScenePart = 135;

    /// <summary>The class's chain up to <see cref="SplineCurves"/>.</summary>
    public static StructSchema Schema { get; } = new("SplineComponent",
    [
        new PropertyField(Spline, PropertyType.Opaque(1)),
        new PropertyField(SplineCurves, PropertyType.StructOf(SplineCurvesMembers.Schema)),
    ]);
}

/// <summary>Chain facts of a <c>ULandscapeSplinesComponent</c>.</summary>
public static class LandscapeSplinesComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Landscape.LandscapeSplinesComponent";

    /// <summary>Index of the scene part.</summary>
    public const int ScenePart = 120;
}

/// <summary>Chain facts of a <c>ULevelInstanceComponent</c> (the root of a placed level instance).</summary>
public static class LevelInstanceComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.LevelInstanceComponent";

    /// <summary>Index of the scene part.</summary>
    public const int ScenePart = 0;
}

/// <summary>
/// Members of a <c>UInstancedStaticMeshComponent</c>'s chain: its own members, then the
/// <see cref="StaticMeshComponentMembers"/> chain. The instances are native data after the properties.
/// </summary>
public static class InstancedStaticMeshComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.InstancedStaticMeshComponent";

    /// <summary>Number of the class's own members before the static mesh component chain.</summary>
    public const int OwnMembers = 20;

    /// <summary>
    /// Bytes of one element of the native per-instance data array (<c>PerInstanceSMData</c>): an <c>FMatrix</c> of 16
    /// doubles in component space, rows X, Y and Z axes then the origin.
    /// </summary>
    public const int InstanceDataElementSize = 128;
}

/// <summary>
/// Members of a <c>UHierarchicalInstancedStaticMeshComponent</c>'s chain: its own members, then the
/// <see cref="InstancedStaticMeshComponentMembers"/> chain.
/// </summary>
public static class HierarchicalInstancedStaticMeshComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/Engine.HierarchicalInstancedStaticMeshComponent";

    /// <summary>Number of the class's own members before the instanced static mesh component chain.</summary>
    public const int OwnMembers = 13;

    /// <summary><c>SortedInstances</c>: array of int32, one per instance.</summary>
    public const int SortedInstances = 2;

    /// <summary>Members before the static mesh component chain.</summary>
    public const int StaticMeshComponentChainStart = OwnMembers + InstancedStaticMeshComponentMembers.OwnMembers;
}

/// <summary>Chain facts of the scatter tool's <c>UScatterMeshComponent</c>: a hierarchical instanced static mesh component without own members.</summary>
public static class ScatterMeshComponentMembers
{
    /// <summary>Script path of the class.</summary>
    public const string ClassPath = "/Script/EmbarkScatter.ScatterMeshComponent";
}

/// <summary>
/// Schemas of <c>UActorComponent</c>, <c>FActorComponentTickFunction</c>, and <c>UEmbarkActorComponent</c> used when
/// decoding native component chains.
/// </summary>
public static class ActorComponentMembers
{
    /// <summary>Native schema name of <c>UActorComponent</c>.</summary>
    public const string NativeName = "UActorComponent";

    /// <summary>Native schema name of <c>UEmbarkActorComponent</c>.</summary>
    public const string EmbarkNativeName = "UEmbarkActorComponent";

    /// <summary>Schema of <c>FActorComponentTickFunction</c>.</summary>
    public static StructSchema TickFunction { get; } = new("ActorComponentTickFunction",
    [
        new PropertyField("TickGroup", PropertyType.ByteEnum),
        new PropertyField("EndTickGroup", PropertyType.ByteEnum),
        new PropertyField("bTickEvenWhenPaused", PropertyType.Bool),
        new PropertyField("bCanEverTick", PropertyType.Bool),
        new PropertyField("bStartWithTickEnabled", PropertyType.Bool),
        new PropertyField("bAllowTickOnDedicatedServer", PropertyType.Bool),
        new PropertyField("TickInterval", PropertyType.Float),
    ]);

    /// <summary>Schema of <c>UActorComponent</c>.</summary>
    public static StructSchema Schema { get; } = new("ActorComponent",
    [
        new PropertyField("PrimaryComponentTick", PropertyType.StructOf(TickFunction)),
        new PropertyField("ComponentTags", PropertyType.ArrayOf(PropertyType.Name)),
        new PropertyField("AssetUserData", PropertyType.ArrayOf(PropertyType.Object)),
        new PropertyField("UCSSerializationIndex", PropertyType.Int32),
        new PropertyField("bNetAddressable", PropertyType.Bool),
        new PropertyField("bReplicateUsingRegisteredSubObjectList", PropertyType.Bool),
        new PropertyField("bReplicates", PropertyType.Bool),
        new PropertyField("bUseRepKeyForReplication", PropertyType.Bool),
        new PropertyField("bUsePushModelSkipUndirty", PropertyType.Bool),
        new PropertyField("bUseRepKeyForSubobjectReplication", PropertyType.Bool),
        new PropertyField("bUserRepKeyOnlyForSkipOwner", PropertyType.Bool),
        new PropertyField("bAutoActivate", PropertyType.Bool),
        new PropertyField("bOnlyAllowBackgroundTickIfOwnerDoes", PropertyType.Bool),
        new PropertyField("bAllowBackgroundTick", PropertyType.Bool),
        new PropertyField("bIsActive", PropertyType.Bool),
        new PropertyField("bEditableWhenInherited", PropertyType.Bool),
        new PropertyField("bCanEverAffectNavigation", PropertyType.Bool),
        new PropertyField("bIsEditorOnly", PropertyType.Bool),
        new PropertyField("CreationMethod", PropertyType.ByteEnum),
        new PropertyField("OnComponentActivated", PropertyType.MulticastDelegate),
        new PropertyField("OnComponentDeactivated", PropertyType.MulticastDelegate),
        new PropertyField("OnComponentDestroyedEvent", PropertyType.MulticastDelegate),
    ]);

    /// <summary>Schema of <c>UEmbarkActorComponent</c>.</summary>
    public static StructSchema EmbarkSchema { get; } = new("EmbarkActorComponent", [], Schema);
}
