using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the loot container actors a map places itself (<see cref="PlacedLootContainer"/>): placed actors whose class
/// is the generated class of a container Blueprint (<see cref="LootContainerBlueprintMembers.BlueprintPrefixes"/>), at the
/// world transform of their root <c>Mesh</c> component. Locations are rounded to 2 decimal places, rotations to 3 (each angle
/// in (−180, 180]) and scales to 4. Read every cell with <see cref="ReadCell"/>, then <see cref="Build"/>.
/// </summary>
internal sealed class PlacedLootReader
{
    /// <summary>Name of a container actor's root component.</summary>
    private const string RootComponent = "Mesh";

    private const int LocationDigits = 2;
    private const int RotationDigits = 3;
    private const int ScaleDigits = 4;

    private readonly MapRuleSources _sources;
    private readonly SceneResolver _scenes;
    private readonly string _mapPackage;
    private readonly HashSet<string> _placedLevels;
    private readonly List<PlacedLootContainer> _containers = [];

    /// <summary>A reader for the cells of map package <paramref name="mapPackage"/> and any <paramref name="placedLevels"/>.</summary>
    public PlacedLootReader(MapRuleSources sources, SceneResolver scenes, string mapPackage, IReadOnlyList<LevelInstance>? placedLevels = null)
    {
        _sources = sources;
        _scenes = scenes;
        _mapPackage = mapPackage;
        _placedLevels = [.. (placedLevels ?? []).Select(level => level.Level.Package)];
    }

    /// <summary>Reads the container actors placed in <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A container actor has no root component, or its transform does not decode.</exception>
    public void ReadCell(MapCell cell, CookedPackage package)
    {
        string cellName = MapCells.Name(cell, _mapPackage, _placedLevels);
        foreach (ZenExport actor in PlacedActors.Actors(package))
        {
            if (actor.Class.Kind != PackageObjectKind.PackageImport)
            {
                continue;
            }

            string blueprint = package.Header.ImportedPackageNames[actor.Class.ImportedPackageIndex];
            string leaf = blueprint[(blueprint.LastIndexOf('/') + 1)..];
            if (!LootContainerBlueprintMembers.BlueprintPrefixes.Any(prefix => leaf.StartsWith(prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            string path = package.Header.ExportPath(actor.Index);
            ZenExport mesh = package.Child(actor.Index, RootComponent) ?? throw new InvalidDataException($"{path} has no {RootComponent} component");
            Transform world;
            try
            {
                world = _scenes.WorldTransform(package, mesh);
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"{path}: {error.Message}", error);
            }

            _containers.Add(new PlacedLootContainer(
                cellName,
                actor.Name,
                $"{blueprint}.{leaf}_C",
                DecimalRounding.Round(world.Translation, LocationDigits),
                DecimalRounding.WrappedAngles(TransformMath.ToRotator(world.Rotation), RotationDigits),
                DecimalRounding.Round(world.Scale3D, ScaleDigits),
                MapCells.DataLayer(cell))
            {
                LootType = LootType(package, actor),
            });
        }
    }

    // The loot type the placed actor gives its item container, else its Blueprint's; null when neither sets one.
    private string? LootType(CookedPackage package, ZenExport actor)
    {
        if (package.Child(actor.Index, LootContainerBlueprintMembers.ItemContainerComponent) is not { } container)
        {
            return null;
        }

        PropertyBag members = _sources.Members(new ExportRef(package, container), ItemContainerComponentMembers.LootType);
        return members.Contains(ItemContainerComponentMembers.LootType)
            && MapRuleSources.Tag(members.Get<PropertyBag>(ItemContainerComponentMembers.LootType)) is { } tag && tag != CookedPackage.NoneName
            ? tag
            : null;
    }

    /// <summary>The containers ordered by cell and actor name (ordinal).</summary>
    public ImmutableArray<PlacedLootContainer> Build()
    {
        return [.. _containers.OrderBy(row => row.Cell, StringComparer.Ordinal).ThenBy(row => row.Actor, StringComparer.Ordinal)];
    }
}
