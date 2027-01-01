using Ares.Common.GameData;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads the legs of a giant: the setup its style names, applied to the bones of its skeleton. A leg is a bone whose name starts
/// as the setup says, and every other bone of the leg ends in what follows that.
/// </summary>
internal sealed class ArcGaitLimbReader
{
    /// <summary>The class of a style's setup of its legs.</summary>
    public const string SetupClass = "/Script/Angelscript.ProceduralGaitLimbStyleSetupComponent";

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;
    private readonly TraceProjectileReader _styles;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcGaitLimbReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
        _styles = new TraceProjectileReader(sources);
    }

    /// <summary>The legs of an ARC.</summary>
    /// <param name="classExport">The ARC's class.</param>
    /// <returns>Its legs, in the order of its skeleton.</returns>
    /// <exception cref="InvalidDataException">Its style names no setup, or a leg lacks a bone.</exception>
    public ArcGaitLimbs Read(ExportRef classExport)
    {
        ExportRef style = _blueprints.StyleClass(classExport);
        ExportRef component = _blueprints.Template(style, SetupClass) ?? throw new InvalidDataException($"{style.Path} has no setup of its legs");
        ExportRef setup = _blueprints.ScriptHolder(component, "SetupData") is ({ } holder, { } package)
            && _sources.Packages.Reference(package, holder.Get<ObjectReference>("SetupData").Value) is { } named
            ? named
            : throw new InvalidDataException($"{component.Path} names no setup");
        PropertyBag values = _blueprints.ScriptMembers(setup);
        PropertyBag[] grounds = [.. values.Get<object[]>("GroundAlignmentDefinitions").Cast<PropertyBag>()];
        (ExportRef mesh, IReadOnlyList<SkeletalSocket> sockets) = _styles.Style(classExport);
        Rest rest = new(ReferenceSkeletonReader.Read(mesh.Package, mesh.Export), sockets);

        string prefix = values.Get("LimbSharedIdentifierPrefix", "Foot_01");
        string upper = values.Get("IKUpperLegPrefix", "UpperLeg_01");
        string lower = values.Get("IKLowerLegPrefix", "LowerLeg_01");
        string[] ignored = [.. values.Get<object[]>("IgnoreSubstrings", []).Cast<string>()];
        return new ArcGaitLimbs(
            ArcDamageModelReader.Number(values, "BodyPlatformRadius", 700),
            ArcDamageModelReader.Number(values, "BodyPlatformStandardLegRestHeightCalculationBasis", 700),
            ArcDamageModelReader.Number(values, "UpperLegThickness", 25),
            ArcDamageModelReader.Number(values, "MaxLegExtensionFraction", 0.97),
            [.. grounds.Select(Sole)],
            [.. values.Get<object[]>("FootDisallowedAreaSpheres", []).Cast<PropertyBag>().Select(TransformMath.Read).Select(sphere => new ArcGaitSphere(sphere.Translation, sphere.Scale3D.X))],
            [
                .. from bone in rest.Bones
                   where bone.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !ignored.Any(part => bone.Contains(part, StringComparison.OrdinalIgnoreCase))
                   let leg = bone[prefix.Length..]
                   select new ArcGaitLimb(rest.Bone(upper + leg), rest.Bone(lower + leg), rest.Place(upper + leg).Translation, rest.Place(lower + leg).Translation,
                       [.. grounds.Select(ground => Footing(ground, leg, rest, rest.Place(upper + leg).Translation))]),
            ]);
    }

    private static ArcGaitSole Sole(PropertyBag ground)
    {
        PropertyBag? capacity = ground.Get<PropertyBag?>("CapacityMultipliers", null);
        return new ArcGaitSole(ArcDamageModelReader.Number(ground, "FootRadius", 0),
            new ArcGaitCapacity(Share("LegStrengthFraction"), Share("MaxReachableHeightMultiplier"), Share("MaxComfortableHeightMultiplier"), Share("MinComfortableHeightMultiplier"),
                Share("PanicGroundHeightMultiplier"), Share("StanceStickinessMultiplier"), Share("LegSpeedMultiplier")));

        double Share(string member) => capacity is null ? 1 : ArcDamageModelReader.Number(capacity, member, 1);
    }

    private static ArcGaitFooting Footing(PropertyBag ground, string leg, Rest rest, Vector3D hip)
    {
        string end = ground.Get("EndEffectorPrefix", "") + leg;
        Transform part = rest.Place(rest.PartOf(end));
        Transform own = Inside(rest.Place(end), part);
        Transform moved = ground.Get<PropertyBag?>("ComfortableOffset", null) is { } offset ? TransformMath.Compose(own, TransformMath.Read(offset)) : own;
        Vector3D place = TransformMath.Compose(moved, part).Translation;

        // A leg that stands on something without a foot keeps that above the ground by its size.
        string aligned = ground.Get("GroundAlignmentPartPrefix", "");
        string contact = ground.Get("GroundContactPrefix", "") + leg;
        return new ArcGaitFooting(place, aligned.Length > 0 && rest.Has(contact)
            ? Seen(rest.Place(end).Translation, rest.Place(contact).Translation, hip)
            : new Vector3D(0, 0, ArcDamageModelReader.Number(ground, "FootRadius", 0)),
            [.. ground.Get<object[]>("RequiredWholePartsPrefixes", []).Cast<string>().Select(needed => rest.Bone(needed + leg))]);
    }

    // Where a place is seen from another one, in the level frame that looks away from the hip.
    private static Vector3D Seen(Vector3D place, Vector3D from, Vector3D hip)
    {
        (double x, double y) = (from.X - hip.X, from.Y - hip.Y);
        double length = Math.Sqrt((x * x) + (y * y));
        (x, y) = length > 0 ? (x / length, y / length) : (1, 0);
        Vector3D apart = new(place.X - from.X, place.Y - from.Y, place.Z - from.Z);
        return new Vector3D((apart.X * x) + (apart.Y * y), (apart.Y * x) - (apart.X * y), apart.Z);
    }

    // A place in the space of another one, both of size one.
    private static Transform Inside(Transform place, Transform parent)
    {
        Quaternion back = new(-parent.Rotation.X, -parent.Rotation.Y, -parent.Rotation.Z, parent.Rotation.W);
        return TransformMath.Compose(new Transform(place.Rotation,
            new Vector3D(place.Translation.X - parent.Translation.X, place.Translation.Y - parent.Translation.Y, place.Translation.Z - parent.Translation.Z), Vector3D.One),
            new Transform(back, default, Vector3D.One));
    }

    /// <summary>The bones and sockets of a skeleton at rest, in the space of its first bone's parent.</summary>
    private sealed class Rest
    {
        private readonly IReadOnlyList<SkeletonBone> _skeleton;
        private readonly Dictionary<string, int> _bones;
        private readonly Dictionary<string, SkeletalSocket> _sockets;
        private readonly Transform[] _places;

        public Rest(IReadOnlyList<SkeletonBone> skeleton, IReadOnlyList<SkeletalSocket> sockets)
        {
            _skeleton = skeleton;
            _bones = Enumerable.Range(0, skeleton.Count).ToDictionary(bone => skeleton[bone].Name, StringComparer.OrdinalIgnoreCase);
            _sockets = sockets.DistinctBy(socket => socket.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(socket => socket.Name, StringComparer.OrdinalIgnoreCase);
            _places = new Transform[skeleton.Count];
            for (int bone = 0; bone < skeleton.Count; bone++)
            {
                _places[bone] = skeleton[bone].Parent < 0 ? skeleton[bone].Pose : TransformMath.Compose(skeleton[bone].Pose, _places[skeleton[bone].Parent]);
            }
        }

        public IEnumerable<string> Bones => _skeleton.Select(bone => bone.Name);

        public bool Has(string name) => _bones.ContainsKey(name) || _sockets.ContainsKey(name);

        public int Bone(string name) => _bones.TryGetValue(name, out int bone) ? bone : throw new InvalidDataException($"The skeleton has no bone {name}");

        /// <summary>The bone a bone or socket belongs to: itself, or the one the socket is on.</summary>
        public string PartOf(string name) => _bones.ContainsKey(name) ? name : Socket(name).Bone;

        public Transform Place(string name) => _bones.TryGetValue(name, out int bone) ? _places[bone] : TransformMath.Compose(Socket(name).Transform, _places[Bone(Socket(name).Bone)]);

        private SkeletalSocket Socket(string name) => _sockets.GetValueOrDefault(name) ?? throw new InvalidDataException($"The skeleton has no bone or socket {name}");
    }
}
