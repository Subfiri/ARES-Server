using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads the bodies of the ARCs that walk on legs, which are the classes with a component that chooses or controls a gait. Its bodies
/// are the ones of its mesh's physics asset that are not kinematic, with the joints between them; its feet are the bones the
/// tag config marks as feet, and what they carry the other bones it marks as searched and those too large for clients to let
/// them fall by themselves (<see cref="ArcDebris"/>). Physics moves nothing of an ARC whose
/// gait is controlled: its bodies are the ones that hang from joints, down to the lower part of each leg, which ends at the
/// ankle. Any other class gets no walker.
/// </summary>
internal sealed class ArcWalkerReader
{
    private const string GaitsClass = "/Script/Angelscript.MLTickableMultiPolicyComponentAS";
    private const string GaitControlClass = "/Script/Angelscript.ProceduralGaitControlService";
    private const string PhysicsAssetClass = "/Script/Engine.PhysicsAsset";
    private const string BodyClass = "/Script/Engine.SkeletalBodySetup";
    private const string JointClass = "/Script/Engine.PhysicsConstraintTemplate";
    private const string FootTag = "ML.Observed.Foot";
    private const string SearchedTag = "Part.Decorator.Group.Scavenge";

    // Engine values: a body that physics does not move, and the ways a joint's axis can move.
    private const byte Kinematic = 1;
    private const byte Free = 0;
    private const byte Limited = 1;
    private const byte Locked = 2;
    private const double DefaultLimit = 45;
    private const double FreeLimit = 180;

    // How many joints the lower part of a leg hangs from. The next one is the ankle.
    private const int LowerLegJoints = 2;

    // The first two axes of a joint's end that stores none.
    private static readonly Vector3D s_primary = new(1, 0, 0);
    private static readonly Vector3D s_secondary = new(0, 1, 0);

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;
    private readonly ArcTrampleReader _trample;
    private readonly ArcBodyHitReader _bodyHits;
    private readonly ArcDebrisReader _debris;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcWalkerReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
        _trample = new ArcTrampleReader(sources);
        _bodyHits = new ArcBodyHitReader(sources);
        _debris = new ArcDebrisReader(sources);
    }

    /// <summary>The walkers among <paramref name="arcs"/>, ordered by class path (ordinal), with parts from the damage models <paramref name="models"/> (by class path).</summary>
    /// <exception cref="InvalidDataException">A walker has no damage model, or its data does not decode or is of a kind that is not known.</exception>
    public ImmutableArray<ArcWalker> Read(IEnumerable<ArchetypeClass> arcs, IReadOnlyDictionary<string, ArcDamageModel> models) =>
    [
        .. from arc in arcs.Select(arc => arc.Class).Order(StringComparer.Ordinal)
           let classExport = _blueprints.Export(arc)
           let controlled = _blueprints.Template(classExport, GaitControlClass) is not null
           where controlled || _blueprints.Template(classExport, GaitsClass) is not null
           select Walker(classExport, models.GetValueOrDefault(arc) ?? throw new InvalidDataException($"{arc} has no damage model"), controlled),
    ];

    private ArcWalker Walker(ExportRef classExport, ArcDamageModel model, bool controlled)
    {
        string arc = model.ArcClass;
        ExportRef styleClass = _blueprints.StyleClass(classExport);
        (ExportRef tagConfig, ExportRef mesh) = _blueprints.StyleAssets(styleClass) ?? throw new InvalidDataException($"{arc} walks but has no skeletal mesh");
        IReadOnlyList<SkeletonBone> skeleton = ReferenceSkeletonReader.Read(mesh.Package, mesh.Export);
        ILookup<string, string> tags = StyleTagConfigReader.Read(tagConfig.Package, tagConfig.Export).PartTags.SelectMany(part => part.Value, (part, tag) => (part.Key, tag))
            .ToLookup(entry => entry.Key, entry => entry.tag, StringComparer.Ordinal);
        CookedPackage asset = PhysicsAsset(mesh);
        PropertyBag[] setups = [.. Exports(asset, BodyClass).Select(export => PropertyReader.ReadPrefix(asset, CookedPackage.StartOf(export), PhysicsAssetStructs.SkeletalBodySetup, out _))];
        HashSet<string> simulated = [.. setups.Where(body => controlled || body.Get<byte>("PhysicsType", 0) != Kinematic).Select(body => body.Get<string>("BoneName"))];
        Dictionary<string, PropertyBag> joints = [];
        foreach (ZenExport export in Exports(asset, JointClass))
        {
            PropertyBag joint = PropertyReader.ReadPrefix(asset, CookedPackage.StartOf(export), PhysicsAssetStructs.ConstraintTemplate, out _).Get<PropertyBag>("DefaultInstance");
            string child = joint.Get<string>("ConstraintBone1");
            if (simulated.Contains(child) && simulated.Contains(joint.Get<string>("ConstraintBone2")) && !joints.TryAdd(child, joint))
            {
                throw new InvalidDataException($"{asset.Name}: {child} hangs from two joints");
            }
        }

        HashSet<string> feet = [.. tags.Where(tag => tag.Contains(FootTag)).Select(tag => tag.Key)];
        if (controlled)
        {
            feet = [.. joints.Keys.Where(bone => Joints(joints, bone) == LowerLegJoints + 1)];
            simulated = [skeleton[0].Name, .. joints.Keys.Where(bone => Joints(joints, bone) <= LowerLegJoints)];
        }

        // Bones come after their parents, so bodies do too.
        List<ArcWalkerBody> bodies = [];
        for (int bone = 0; bone < skeleton.Count; bone++)
        {
            if (simulated.Contains(skeleton[bone].Name))
            {
                bodies.Add(Body(asset, skeleton, feet, bone, joints.GetValueOrDefault(skeleton[bone].Name), simulated));
            }
        }

        if (bodies.Count != simulated.Count || bodies.Count(body => body.Joint is null) != 1)
        {
            throw new InvalidDataException($"{asset.Name}: the bodies do not hang together");
        }

        ArcDebris debris = _debris.Read(styleClass);
        HashSet<string> large = [.. setups.Select(body => (Bone: body.Get<string>("BoneName"), Shapes: ArcBodyHitReader.Shapes(body, every: true)))
            .Where(body => debris.IsMoved([.. tags[body.Bone]], body.Shapes)).Select(body => body.Bone)];
        return new ArcWalker(arc, bodies)
        {
            Carried =
            [
                .. from bone in Enumerable.Range(0, skeleton.Count)
                   let name = skeleton[bone].Name
                   let searched = tags[name].Contains(SearchedTag)
                   where !simulated.Contains(name) && (searched || large.Contains(name))
                   let body = Above(skeleton, simulated, bone) ?? throw new InvalidDataException($"{asset.Name}: {name} sits on no body")
                   let place = Relative(skeleton, bone, bodies[0].PartId)
                   select new ArcWalkerPart(bone, body, place.Translation) { Rotation = place.Rotation, Empty = !searched },
            ],
            Trample = _trample.Read(classExport),
            BodyHit = _bodyHits.Read(classExport, model, [.. setups.SelectMany(body => Shapes(skeleton, simulated, body))]),
            Shapes = [.. setups.SelectMany(body => Shapes(skeleton, simulated, body, traced: true))],
        };
    }

    // How many joints a bone hangs from, one below the other.
    private static int Joints(Dictionary<string, PropertyBag> joints, string bone)
    {
        int count = 0;
        for (string above = bone; joints.TryGetValue(above, out PropertyBag? joint) && count <= joints.Count; count++)
        {
            above = joint.Get<string>("ConstraintBone2");
        }

        return count;
    }

    // The shapes of a physics body, which move with the nearest moving body when it is not one itself; none for one that hangs from none.
    private static IEnumerable<ArcBodyShape> Shapes(IReadOnlyList<SkeletonBone> skeleton, HashSet<string> simulated, PropertyBag setup, bool traced = false)
    {
        string name = setup.Get<string>("BoneName");
        int bone = Enumerable.Range(0, skeleton.Count).First(index => skeleton[index].Name == name);
        if (simulated.Contains(name))
        {
            return ArcBodyHitReader.Shapes(setup, traced: traced).Select(points => new ArcBodyShape(bone, bone, points));
        }

        if (Above(skeleton, simulated, bone) is not { } body)
        {
            return [];
        }

        Transform place = Relative(skeleton, bone, body);
        return ArcBodyHitReader.Shapes(setup, traced: traced).Select(points => new ArcBodyShape(bone, body,
            [.. points.Select(point => TransformMath.Compose(new Transform(Quaternion.Identity, point, new Vector3D(1, 1, 1)), place).Translation)]));
    }

    private static ArcWalkerBody Body(CookedPackage asset, IReadOnlyList<SkeletonBone> skeleton, HashSet<string> footBones, int bone, PropertyBag? joint, HashSet<string> simulated)
    {
        string name = skeleton[bone].Name;
        int[] feet = [.. Enumerable.Range(0, skeleton.Count).Where(index => skeleton[index].Parent == bone && footBones.Contains(skeleton[index].Name))];
        if (feet.Length > 1)
        {
            throw new InvalidDataException($"{asset.Name}: the body {name} has {feet.Length} feet");
        }

        Vector3D? foot = feet.Length == 1 ? skeleton[feet[0]].Pose.Translation : null;
        if (joint is not null)
        {
            int parent = Enumerable.Range(0, skeleton.Count).First(index => skeleton[index].Name == joint.Get<string>("ConstraintBone2"));
            return new ArcWalkerBody(bone, name, Joint(asset, joint, parent), Relative(skeleton, bone, parent).Rotation, foot);
        }

        if (Above(skeleton, simulated, bone) is not { } above)
        {
            return new ArcWalkerBody(bone, name, null, Quaternion.Identity, foot);
        }

        // It hangs from a bone that physics does not move, and keeps its place on the body above that.
        Transform pose = Relative(skeleton, bone, above);
        ArcJointFrame place = new(pose.Translation, TransformMath.Rotate(pose.Rotation, s_primary), TransformMath.Rotate(pose.Rotation, s_secondary));
        return new ArcWalkerBody(bone, name, new ArcWalkerJoint(above, new ArcJointFrame(default, s_primary, s_secondary), place, 0, 0, 0), pose.Rotation, foot);
    }

    private static ArcWalkerJoint Joint(CookedPackage asset, PropertyBag joint, int parent)
    {
        PropertyBag? profile = joint.Get<PropertyBag?>("ProfileInstance", null);
        PropertyBag? cone = profile?.Get<PropertyBag?>("ConeLimit", null);
        PropertyBag? twist = profile?.Get<PropertyBag?>("TwistLimit", null);

        return new ArcWalkerJoint(parent, Frame(1), Frame(2), Limit(cone, "Swing1"), Limit(cone, "Swing2"), Limit(twist, "Twist"));

        // A joint that stores no limits moves freely.
        double Limit(PropertyBag? limits, string axis)
        {
            byte motion = limits?.Get($"{axis}Motion", Free) ?? Free;
            return motion switch
            {
                Free => FreeLimit,
                Limited => ArcDamageModelReader.Number(limits!, $"{axis}LimitDegrees", DefaultLimit),
                Locked => 0,
                _ => throw new InvalidDataException($"{asset.Name}: the joint {joint.Get<string>("JointName")} moves in an unknown way ({motion})"),
            };
        }

        ArcJointFrame Frame(int end) => new(joint.Get($"Pos{end}", default(Vector3D)), joint.Get($"PriAxis{end}", s_primary), joint.Get($"SecAxis{end}", s_secondary));
    }

    // The nearest moving body above a bone, or null for the first one.
    private static int? Above(IReadOnlyList<SkeletonBone> skeleton, HashSet<string> simulated, int bone)
    {
        for (int parent = skeleton[bone].Parent; parent >= 0; parent = skeleton[parent].Parent)
        {
            if (simulated.Contains(skeleton[parent].Name))
            {
                return parent;
            }
        }

        return null;
    }

    /// <summary>Where a bone is in the space of a bone above it, in the reference pose.</summary>
    private static Transform Relative(IReadOnlyList<SkeletonBone> skeleton, int bone, int above)
    {
        Transform pose = skeleton[bone].Pose;
        for (int parent = skeleton[bone].Parent; parent != above; parent = skeleton[parent].Parent)
        {
            if (parent < 0)
            {
                throw new InvalidDataException($"The bone {skeleton[bone].Name} does not hang from {skeleton[above].Name}");
            }

            pose = TransformMath.Compose(pose, skeleton[parent].Pose);
        }

        return pose;
    }

    private CookedPackage PhysicsAsset(ExportRef mesh)
    {
        CookedPackage[] assets = [.. mesh.Package.Header.ImportedPackageNames.Where(name => name.StartsWith("/Game/", StringComparison.Ordinal)).Select(_sources.Packages.Load)
            .OfType<CookedPackage>().Where(package => Exports(package, PhysicsAssetClass).Any())];
        return assets.Length == 1 ? assets[0] : throw new InvalidDataException($"{mesh.Path} has {assets.Length} physics assets");
    }

    private IEnumerable<ZenExport> Exports(CookedPackage package, string scriptClass) => package.Exports.Where(export => _sources.Packages.ScriptPath(export.Class) == scriptClass);
}
