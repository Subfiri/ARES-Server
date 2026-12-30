using System.Collections.Immutable;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the ziplines of the catalogue that raiders put up (<see cref="DeployableZiplineDefinition"/>). How long one can be and
/// where it goes is in the item class, the room its anchors need in the actors that show them before they stand, and what then
/// stands there in the first anchor's class.
/// </summary>
/// <param name="sources">The game's assets.</param>
/// <param name="classes">The item classes.</param>
internal sealed class DeployableZiplineReader(ItemSources sources, ItemClasses classes)
{
    private const string ItemScript = "UZiplineItem";
    private const string DataAssetScript = "UItemDataAsset";
    private const string AnchorScript = "AZiplineAnchorActor";
    private const string PreviewScript = "AZiplinePreview";
    private const string LineScript = "AZippableLine";
    private const string LimitMember = "ZiplinesDistanceLimit";
    private const string BlockedMember = "BlockedPlacementClasses";
    private const string CableMember = "CableOffset";
    private const string TemplateSuffix = "_GEN_VARIABLE";

    private readonly ArcBlueprints _blueprints = new(sources);
    private readonly ComponentReader _components = new(sources.Packages);

    /// <summary>Every zipline of the catalogue that raiders put up, ordered by technical name (ordinal).</summary>
    /// <param name="items">The catalogue.</param>
    /// <returns>The ziplines.</returns>
    /// <exception cref="InvalidDataException">A zipline does not decode as expected.</exception>
    public ImmutableArray<DeployableZiplineDefinition> Read(IEnumerable<ItemAsset> items) =>
    [
        .. items.Where(item => sources.Derives(item.Class.ScriptClass, ItemScript)).OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal).Select(Definition),
    ];

    private DeployableZiplineDefinition Definition(ItemAsset item)
    {
        PropertyBag values = classes.Defaults(item.Class);
        PropertyBag limit = sources.Struct(values, ItemScript, LimitMember) ?? throw new InvalidDataException($"{item.Class.Path} has no {LimitMember}");
        ExportRef start = Class(item.Class.DefaultObject, "ZiplineAnchorClass");
        ExportRef deployed = ArcBlueprints.ClassDefault(start);
        ExportRef line = Class(deployed, "ZippableLineClass");
        return new DeployableZiplineDefinition(
            item.Row.TechnicalName,
            item.Class.Path,
            sources.Flag(item.Values, DataAssetScript, "bConsumedOnUse", HealingItemDefaults.ConsumedOnUse),
            sources.Number(values, ItemScript, "MaxDistanceFromPlayerToPlace"),
            Convert.ToDouble(limit.Get<object>("Min"), null),
            Convert.ToDouble(limit.Get<object>("Max"), null),
            Anchor(start, Class(item.Class.DefaultObject, "FirstPreviewClass")),
            Anchor(Class(deployed, "RemoteAnchorClass"), Class(item.Class.DefaultObject, "SecondPreviewClass")),
            line.Path,
            sources.Number(_blueprints.ScriptMembers(deployed), AnchorScript, "DeploymentTime", DeployableZiplines.DeploymentTime),
            sources.Number(_blueprints.ScriptMembers(ArcBlueprints.ClassDefault(line)), LineScript, ZiplineDefaultMembers.ForcedTravelDirectionThresholdHome, ZiplineClasses.LaunchedThresholdHome),
            BlockedOn(item));
    }

    private DeployableZiplineAnchor Anchor(ExportRef anchor, ExportRef preview)
    {
        PropertyBag shown = _blueprints.ScriptMembers(ArcBlueprints.ClassDefault(preview));
        return new DeployableZiplineAnchor(
            anchor.Path,
            sources.Number(shown, PreviewScript, "HeightRequired"),
            Rounded(shown.Get<Vector3D>(CableMember)),
            Rounded(Place(anchor.Package, ConstructionNodes.Attachments(anchor.Package), DeployableZiplines.LinePoint, 0).Translation));
    }

    // Where a component of an anchor is once the anchor stands. What hangs on something the class does not add hangs on the root.
    private Transform Place(CookedPackage anchor, IReadOnlyDictionary<string, ComponentAttachment> attachments, string component, int depth)
    {
        ZenExport own = Template(component) ?? throw new InvalidDataException($"{anchor.Name} has no component {component}");
        Transform place = _components.Scenes.WorldTransform(anchor, own);
        if (!attachments.TryGetValue(component, out ComponentAttachment on) || Template(on.Parent) is not { } parent)
        {
            return place;
        }

        Transform under = depth < attachments.Count ? Place(anchor, attachments, on.Parent, depth + 1) : throw new InvalidDataException($"{anchor.Name}: {component} hangs on itself");
        return TransformMath.Compose(place,
            on.Socket is { } socket && _components.Scenes.SocketTransform(anchor, parent, socket) is { } offset ? TransformMath.Compose(offset, under) : under);

        ZenExport? Template(string name) => anchor.Exports.FirstOrDefault(export => export.Name == name + TemplateSuffix);
    }

    // Which of what comes down in raids no anchor stands on. The other classes the item names have no shapes on the server.
    private ImmutableArray<string> BlockedOn(ItemAsset item)
    {
        if (_blueprints.ScriptHolder(item.Class.DefaultObject, BlockedMember) is not ({ } own, { } package))
        {
            return [];
        }

        string[] blocked =
        [
            .. own.Get<object[]>(BlockedMember).Cast<ObjectReference>()
                .Where(reference => package.IsImportReference(reference.Value) && package.Header.Imports[-reference.Value - 1].Kind == PackageObjectKind.ScriptImport)
                .Select(reference => ActorName(sources.Packages.ScriptPath(package.Header.Imports[-reference.Value - 1]))),
        ];
        return
        [
            .. new[] { ExtractorClasses.ExtractorPackage, MultiProbeClasses.CapsulePackage }.Concat(LandedProbeClasses.Blueprints).Concat(CrashedArcClasses.Blueprints)
                .Where(arrival => ActorName(_blueprints.ScriptClass(_blueprints.Export($"{arrival}.{arrival[(arrival.LastIndexOf('/') + 1)..]}_C"))) is var script
                    && blocked.Any(name => sources.Derives(script, name)))
                .Order(StringComparer.Ordinal),
        ];

        string ActorName(string? path) => path is not null && sources.Layouts.NameOf(path, "A", "U") is { } name
            ? name
            : throw new InvalidDataException($"{item.Class.Path}: {path ?? "a class"} of {BlockedMember} is not known");
    }

    // The Blueprint class a member of a class default names.
    private ExportRef Class(ExportRef target, string member) =>
        _blueprints.ScriptHolder(target, member) is ({ } own, { } package) && sources.Packages.Reference(package, own.Get(member, default(ObjectReference)).Value) is { } type
            ? type
            : throw new InvalidDataException($"{target.Path} names no Blueprint as its {member}");

    private static Vector3D Rounded(Vector3D place) => new(Rounded(place.X), Rounded(place.Y), Rounded(place.Z));

    // Adding zero turns a negative one into a plain one.
    private static double Rounded(double value) => Math.Round(value, 2) + 0.0;
}
