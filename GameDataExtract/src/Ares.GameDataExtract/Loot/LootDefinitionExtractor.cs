using System.Collections.Immutable;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Loot;

/// <summary>The global loot definition tables (see <see cref="LootDefinitionExtractor"/>).</summary>
/// <param name="ContainerTypes">The registered container types, by tag.</param>
/// <param name="ContainerClasses">The container classes that decode, by class path (ordinal).</param>
/// <param name="UndecodedClasses">The container classes that do not decode, by class path, with the reason.</param>
/// <param name="ValueTables">The value loot tables, by package.</param>
/// <param name="SkillTables">The skill loot tables, by package.</param>
/// <param name="BreachItemLists">The lists of the items breaches give, by package.</param>
internal sealed record LootDefinitionData(
    ImmutableArray<LootContainerType> ContainerTypes,
    ImmutableArray<LootContainerClass> ContainerClasses,
    ImmutableSortedDictionary<string, string> UndecodedClasses,
    ImmutableArray<StaticValueLootTable> ValueTables,
    ImmutableArray<SkillLootTable> SkillTables,
    ImmutableArray<BreachItemList> BreachItemLists);

/// <summary>
/// Extracts the loot definitions from the installed game: the container types of the registered loot container data
/// assets, the container classes those types and the maps name, the value and skill loot tables, and the lists of the items breaches give.
/// </summary>
internal static class LootDefinitionExtractor
{
    /// <summary>
    /// Extracts the tables. The container classes are every class the registered types name and every container Blueprint
    /// class the maps name, <paramref name="mapClasses"/> (placed containers and spawner class lists, see
    /// <see cref="MapContainerClasses"/>). Blocks are read with the chains of <paramref name="layouts"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">A data asset or table does not decode.</exception>
    public static LootDefinitionData Extract(PackageCache packages, AssetRegistry registry, ScriptLayouts layouts, IEnumerable<string> mapClasses)
    {
        ScriptTypeSchemas schemas = layouts.Schemas(new Dictionary<string, StructSchema>(StringComparer.Ordinal)
        {
            [LootContainerBlueprintMembers.ComponentSelectionStruct] = LootContainerBlueprintMembers.ComponentSelection,
        });
        LootContainerTypeData types = LootContainerTypeReader.Read(packages, registry, layouts, schemas);
        SortedSet<string> classPaths = new(types.Classes, StringComparer.Ordinal);
        classPaths.UnionWith(mapClasses);
        LootContainerClassReader reader = new(packages, layouts, schemas);
        List<LootContainerClass> classes = [];
        SortedDictionary<string, string> undecoded = new(StringComparer.Ordinal);
        foreach (string path in classPaths)
        {
            try
            {
                classes.Add(reader.Read(path));
            }
            catch (InvalidDataException error)
            {
                undecoded[path] = error.Message;
            }
        }

        LootTableReader tables = new(packages, registry, layouts, schemas);
        return new LootDefinitionData(
            [.. types.Types],
            [.. classes],
            undecoded.ToImmutableSortedDictionary(StringComparer.Ordinal),
            [.. tables.ValueTables()],
            [.. tables.SkillTables()],
            [.. tables.BreachItemLists()]);
    }

    /// <summary>
    /// The container Blueprint classes (<see cref="LootContainerBlueprintMembers.BlueprintPrefixes"/>) a map's packages import,
    /// and the buried ones the Blueprints of their spawners (<see cref="BuriedLootClasses.Spawners"/>) do.
    /// </summary>
    /// <exception cref="InvalidDataException">A package is not in the game archives.</exception>
    public static IReadOnlySet<string> MapContainerClasses(PackageCache packages, IEnumerable<string> mapPackages)
    {
        HashSet<string> imports = [.. mapPackages.SelectMany(Imports)];
        return imports.Concat(BuriedLootClasses.Spawners.Where(imports.Contains).SelectMany(Imports))
            .Select(imported => (Imported: imported, Leaf: imported[(imported.LastIndexOf('/') + 1)..]))
            .Where(entry => LootContainerBlueprintMembers.BlueprintPrefixes.Append(BuriedLootClasses.ContainerPrefix).Any(prefix => entry.Leaf.StartsWith(prefix, StringComparison.Ordinal)))
            .Select(entry => $"{entry.Imported}.{entry.Leaf}_C")
            .ToImmutableSortedSet(StringComparer.Ordinal);

        IEnumerable<string> Imports(string name) => (packages.Load(name) ?? throw new InvalidDataException($"{name} is not in the game archives")).Header.ImportedPackageNames;
    }
}
