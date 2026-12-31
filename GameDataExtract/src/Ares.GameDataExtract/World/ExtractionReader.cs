using System.Collections.Immutable;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.GameDataExtract.World;

/// <summary>The extraction tables of a map (see <see cref="ExtractionReader"/>).</summary>
/// <param name="Models">What the extraction points of each kind the map places share, ordered by kind.</param>
/// <param name="Points">The placed extraction points, ordered by cell and actor name (ordinal).</param>
internal sealed record ExtractionData(ImmutableArray<ExtractionPointModel> Models, ImmutableArray<ExtractionPointPlacement> Points);

/// <summary>
/// Reads the extraction points placed in a map's levels: actors of the <see cref="ExtractionClasses.All"/> Blueprints, with
/// their data asset and root transform. They must keep their Blueprint's buttons and zone trigger as they are. Read the
/// persistent level and every cell with <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
internal sealed class ExtractionReader
{
    private const string SceneComponentClass = "USceneComponent";

    private static readonly Dictionary<string, ExtractionPointClass> s_classes =
        ExtractionClasses.All.ToDictionary(type => type.Blueprint.Class, StringComparer.Ordinal);

    // Who listens for players entering or leaving the zone, which a placed one may have of its own.
    private static readonly int[] s_zoneListeners =
    [
        BoxComponentMembers.ScenePart - PrimitiveComponentMembers.BeginOverlapBeforeScenePart,
        BoxComponentMembers.ScenePart - PrimitiveComponentMembers.EndOverlapBeforeScenePart,
    ];

    private static readonly HashSet<string> s_packages = [.. ExtractionClasses.All.Select(type => type.Package)];

    private readonly MapRuleSources _sources;
    private readonly SceneResolver _scenes;
    private readonly List<ExtractionPointPlacement> _points = [];

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    /// <exception cref="InvalidDataException">The extraction-state or interaction-type enum differs.</exception>
    public ExtractionReader(MapRuleSources sources, SceneResolver scenes)
    {
        _sources = sources;
        _scenes = scenes;
        sources.CheckEnum(ExtractionClasses.StateEnum);
        sources.CheckEnum(new EnumDefinition(
            ScriptLayouts.ScriptPackage + ExtractionClasses.InteractionTypeEnum, Enum.GetValues<StandardInteractionType>().Length, Enum.GetNames<StandardInteractionType>()));
    }

    /// <summary>Reads the extraction points placed in the level package <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">An extraction point does not decode as expected.</exception>
    public void ReadLevel(string cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package))
        {
            if (Class(package, actor.Class) is not { } type)
            {
                continue;
            }

            ExportRef placed = new(package, actor);
            try
            {
                _points.Add(Point(type, cell, placed));
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{placed.Path}: {error.Message}", error);
            }
        }
    }

    /// <summary>The extraction points read so far, and what each of their kinds shares.</summary>
    /// <exception cref="InvalidDataException">Two extraction points share a data asset, or a Blueprint does not decode as expected.</exception>
    public ExtractionData Build()
    {
        if (_points.GroupBy(point => point.DataAsset, StringComparer.Ordinal).FirstOrDefault(points => points.Count() > 1) is { } shared)
        {
            throw new InvalidDataException($"Extraction points {string.Join(", ", shared.Select(point => point.Actor))} share data asset {shared.Key}");
        }

        return new ExtractionData(
            [.. _points.Select(point => point.Kind).Distinct().Order().Select(kind => ExtractionModelReader.Read(_sources, _scenes, ExtractionClasses.Of(kind)))],
            [.. _points.OrderBy(point => point.Cell, StringComparer.Ordinal).ThenBy(point => point.Actor, StringComparer.Ordinal)]);
    }

    /// <summary>The root component of the placed extraction point <paramref name="placed"/>: what its zone trigger is attached to.</summary>
    /// <exception cref="InvalidDataException">The zone trigger is attached to nothing of the extraction point, or to something that is scaled.</exception>
    public static ExportRef Root(SceneResolver scenes, ExportRef placed)
    {
        CookedPackage map = placed.Package;
        int parent = scenes.Scene(map, Component(map, placed.Export, ExtractionMembers.ExtractionZoneTrigger)).Parent ?? 0;
        return parent > 0 && parent <= map.Exports.Count && map.Exports[parent - 1] is { } root
            && root.Outer == PackageObjectIndex.FromExport(placed.Export.Index) && scenes.Scene(map, root).Scale is null
            ? new ExportRef(map, root)
            : throw new InvalidDataException("the zone trigger is attached to no root component");
    }

    private static ZenExport Component(CookedPackage map, ZenExport actor, string name) =>
        map.Child(actor.Index, name) ?? throw new InvalidDataException($"no {name}");

    private static string TableKey(PropertyBag texts, string member, ExportRef asset)
    {
        return texts.Get<TextValue>(member) is { History: TextHistory.StringTableEntry, Key.Length: > 0 } text
            ? text.Key
            : throw new InvalidDataException($"{asset.Path}: {member} is not a string-table entry");
    }

    private ExtractionPointClass? Class(CookedPackage package, PackageObjectIndex index)
    {
        return index.Kind == PackageObjectKind.PackageImport
            && index.ImportedPackageIndex < package.Header.ImportedPackageNames.Count
            && s_packages.Contains(package.Header.ImportedPackageNames[index.ImportedPackageIndex])
            && _sources.Packages.Resolve(package, index) is { } type
                ? s_classes.GetValueOrDefault(type.Path)
                : null;
    }

    private ExtractionPointPlacement Point(ExtractionPointClass type, string cell, ExportRef placed)
    {
        CookedPackage map = placed.Package;
        foreach (ExtractionButtonClass button in type.Buttons)
        {
            if (!KeepsItsTemplate(new ExportRef(map, Component(map, placed.Export, button.Component))))
            {
                throw new InvalidDataException($"{button.Component} does not keep the settings and the place of its template");
            }
        }

        ZenExport zone = Component(map, placed.Export, ExtractionMembers.ExtractionZoneTrigger);
        if (UnversionedHeader.Read(map.Data, CookedPackage.StartOf(zone)).Members.Where(member => !s_zoneListeners.Contains(member.Index)).ToArray()
            is not [{ Index: BoxComponentMembers.ScenePart + SceneComponentMembers.AttachParent, IsNonZero: true }])
        {
            throw new InvalidDataException("the zone trigger sets more than its attach parent");
        }

        (Vector3D location, Rotator rotation) = PlacedRoot.Read(_scenes, Root(_scenes, placed));
        ExportRef asset = _sources.Asset(placed, ExtractionMembers.ExtractionDataAsset);
        PropertyBag texts = _sources.Members(asset, ExtractionMembers.TitleText, ExtractionMembers.DescriptiveText, ExtractionMembers.DialogueTag);
        return new ExtractionPointPlacement(
            type.Kind,
            cell,
            placed.Export.Name,
            asset.Package.Name,
            TableKey(texts, ExtractionMembers.TitleText, asset),
            texts.Contains(ExtractionMembers.DescriptiveText) ? TableKey(texts, ExtractionMembers.DescriptiveText, asset) : string.Empty,
            texts.Contains(ExtractionMembers.DialogueTag) ? MapRuleSources.Tag(texts.Get<PropertyBag>(ExtractionMembers.DialogueTag)) : string.Empty,
            location,
            rotation)
        {
            MetroTag = type.Kind == ExtractionPointKind.Metro
                ? _sources.Nearest(placed, ExtractionMembers.MetroTag)?.Values.Get<string>(ExtractionMembers.MetroTag)
                : null,
        };
    }

    /// <summary>
    /// Whether a placed button keeps the settings and the place its Blueprint gives it: it stores its attach parent (the
    /// first scene member after its script chain), and nothing else of its script classes, who listens to it aside, or of its
    /// transform.
    /// </summary>
    private bool KeepsItsTemplate(ExportRef button)
    {
        (_, string scriptClass) = _sources.ScriptClassOf(button.Package, button.Export.Class, button.Path);
        int scenePart = _sources.Layouts.ReflectedChain(scriptClass, out string? native).Count;
        StructSchema schema = _sources.SchemaFor(button);
        int[] listeners = [.. ExtractionMembers.ButtonListeners.Select(name => SchemaPrefix.IndexOf(schema, name))];
        return native == SceneComponentClass
            && UnversionedHeader.Read(button.Package.Data, CookedPackage.StartOf(button.Export)).Members
                .Where(member => !listeners.Contains(member.Index)).ToArray() is [{ IsNonZero: true } parent, .. { } others]
            && parent.Index == scenePart + SceneComponentMembers.AttachParent
            && others.All(member => member.Index > scenePart + SceneComponentMembers.AbsoluteScale);
    }
}
