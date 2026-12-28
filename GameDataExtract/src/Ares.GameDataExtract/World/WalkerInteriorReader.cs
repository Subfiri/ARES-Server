using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Game.World;
using C = Ares.Structs.Game.World.WalkerInteriorClasses;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Recognizes the verified lift, platform, door, and trap Blueprint classes placed inside a fallen Emperor interior
/// (<see cref="WalkerInteriorClasses"/>) without guessing missing runtime damage or timer defaults. Read every level
/// with <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
internal sealed class WalkerInteriorReader
{
    private readonly List<WalkerInteriorActor> _actors = [];

    /// <summary>Reads the recognized fallen Emperor interior actors placed in <paramref name="package"/>, the level of <paramref name="cell"/>.</summary>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        string? layer = MapCells.DataLayer(cell);
        foreach (ZenExport actor in PlacedActors.Actors(package))
        {
            if (Classify(package, actor.Class) is { } match)
            {
                _actors.Add(new WalkerInteriorActor(cell.PackageName, actor.Name, layer, match.Kind, match.Blueprint));
            }
        }
    }

    /// <summary>The recognized actors read so far, ordered by level and actor name (ordinal).</summary>
    public ImmutableArray<WalkerInteriorActor> Build() =>
        [.. _actors.OrderBy(actor => actor.Cell, StringComparer.Ordinal).ThenBy(actor => actor.Actor, StringComparer.Ordinal)];

    private static (WalkerInteriorKind Kind, string Blueprint)? Classify(CookedPackage package, PackageObjectIndex index)
    {
        if (index.Kind != PackageObjectKind.PackageImport || index.ImportedPackageIndex >= package.Header.ImportedPackageNames.Count)
        {
            return null;
        }

        string blueprint = package.Header.ImportedPackageNames[index.ImportedPackageIndex];
        return Match(blueprint, C.Lasers, WalkerInteriorKind.Laser)
            ?? Match(blueprint, C.Compactors, WalkerInteriorKind.Compactor)
            ?? Match(blueprint, C.Electrofields, WalkerInteriorKind.Electrofield)
            ?? Match(blueprint, C.Lifts, WalkerInteriorKind.Lift)
            ?? Match(blueprint, C.Platforms, WalkerInteriorKind.Platform)
            ?? Match(blueprint, C.Doors, WalkerInteriorKind.Door);
    }

    private static (WalkerInteriorKind Kind, string Blueprint)? Match(string blueprint, IReadOnlyList<string> known, WalkerInteriorKind kind) =>
        known.Contains(blueprint, StringComparer.Ordinal) ? (kind, blueprint) : null;
}
