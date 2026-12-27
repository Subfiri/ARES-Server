using System.Collections.Immutable;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Registry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the Blueprint classes whose objects count for a quest when used (<see cref="QuestClass"/>), for the objects a raid spawns: a
/// component of the class or of a Blueprint class it derives from says so. The search of a destroyed ARC counts for a quest too, but
/// no component of its class says so, and it is not here.
/// </summary>
/// <param name="sources">The game's assets.</param>
/// <param name="rules">The packages and script layouts.</param>
internal sealed class QuestClassReader(ItemSources sources, MapRuleSources rules)
{
    // The registry tag of a Blueprint that names the script class it derives from in the end.
    private const string ScriptParentTag = "NativeParentClass";
    private const string Folder = "/Game/Pioneer/";
    private const string ClassSuffix = "_C";
    private const string DefaultPrefix = "Default__";
    private const string TemplateSuffix = "_GEN_VARIABLE";

    private readonly QuestInteractionReader _interactions = new(rules);

    /// <summary>The classes, ordered by class path (ordinal).</summary>
    /// <exception cref="InvalidDataException">A quest component of a class does not decode, or there is none.</exception>
    public ImmutableArray<QuestClass> Read()
    {
        ImmutableArray<QuestClass> classes =
        [
            .. sources.Registry.Assets
                .Where(asset => asset.PackageName.StartsWith(Folder, StringComparison.Ordinal) && sources.Registry.Tags(asset).ContainsKey(ScriptParentTag))
                .Select(ClassOf).OfType<ExportRef>().DistinctBy(type => type.Path).Select(Read).OfType<QuestClass>()
                .OrderBy(type => type.Class, StringComparer.Ordinal),
        ];
        return classes.IsEmpty ? throw new InvalidDataException("No Blueprint class counts for a quest") : classes;
    }

    // The registry lists a Blueprint by its own name or by its class's.
    private ExportRef? ClassOf(RegistryAsset asset) => sources.Packages.Load(asset.PackageName) is { } package
        && package.Exports.FirstOrDefault(export => export.Outer.IsNull && (export.Name == asset.AssetName + ClassSuffix
            || (export.Name == asset.AssetName && export.Name.EndsWith(ClassSuffix, StringComparison.Ordinal)))) is { } type
            ? new ExportRef(package, type)
            : null;

    private QuestClass? Read(ExportRef type)
    {
        // The nearest class that stores a component decides what it is.
        Dictionary<string, ExportRef> components = new(StringComparer.Ordinal);
        foreach (ExportRef level in _interactions.Chain(type))
        {
            foreach ((string name, ZenExport export) in Templates(level))
            {
                components.TryAdd(name, new ExportRef(level.Package, export));
            }
        }

        ExportRef[] quests = [.. components.Values.Where(component => _interactions.IsQuestComponent(component.Export))];
        QuestInteraction[] interactions = quests.Length == 0 ? [] :
            _interactions.Read(type.Path, type, quests, name => components.TryGetValue(name, out ExportRef found) ? found : null, _ => null);
        return interactions.Length == 0 ? null : new QuestClass(type.Path, [.. interactions]);
    }

    // The components a class adds, and those of its script class that it changes.
    private static IEnumerable<(string Name, ZenExport Export)> Templates(ExportRef type)
    {
        foreach (ZenExport export in type.Package.Exports.Where(export => export.Outer.Kind == PackageObjectKind.Export))
        {
            ZenExport outer = type.Package.Exports[export.Outer.ExportIndex];
            if (outer.Index == type.Export.Index && export.Name.EndsWith(TemplateSuffix, StringComparison.Ordinal))
            {
                yield return (export.Name[..^TemplateSuffix.Length], export);
            }
            else if (outer.Name == DefaultPrefix + type.Export.Name)
            {
                yield return (export.Name, export);
            }
        }
    }
}
