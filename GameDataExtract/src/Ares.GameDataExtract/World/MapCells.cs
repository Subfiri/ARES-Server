using Ares.Common.Maps;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>How the map tables name a map's cells and their data layers.</summary>
internal static class MapCells
{
    /// <summary>Prefix of the generated cell packages of map package <paramref name="mapPackage"/>.</summary>
    private static string Prefix(string mapPackage) => $"{mapPackage}/{RuntimeCellMembers.GeneratedFolder}/";

    /// <summary>
    /// The cell's name in the tables: the last segment of a generated cell package of <paramref name="mapPackage"/>, empty
    /// for the map package itself (the persistent level), and the whole package of a level the map gets a copy of
    /// (<see cref="LevelCopy"/>) or such a level places.
    /// </summary>
    public static string Name(MapCell cell, string mapPackage)
    {
        string prefix = Prefix(mapPackage);
        return cell.PackageName == mapPackage ? string.Empty
            : cell.PackageName.StartsWith(prefix, StringComparison.Ordinal) ? cell.PackageName[prefix.Length..]
            : cell.PackageName;
    }

    /// <summary>Compatibility overload accepting placed level names and rejecting unknown non-map packages.</summary>
    public static string Name(MapCell cell, string mapPackage, IReadOnlySet<string>? placedLevels)
    {
        string prefix = Prefix(mapPackage);
        if (cell.PackageName == mapPackage)
        {
            return string.Empty;
        }

        if (cell.PackageName.StartsWith(prefix, StringComparison.Ordinal))
        {
            return cell.PackageName[prefix.Length..];
        }

        if (placedLevels is not null && placedLevels.Contains(cell.PackageName))
        {
            return cell.PackageName;
        }

        throw new InvalidDataException($"Cell {cell.PackageName} does not belong to {mapPackage}");
    }

    /// <summary>Whether <paramref name="package"/> is a level of <paramref name="mapPackage"/>: the map package itself (its persistent level) or one of its generated cells.</summary>
    public static bool IsLevel(string package, string mapPackage) => package == mapPackage || package.StartsWith(Prefix(mapPackage), StringComparison.Ordinal);

    /// <summary>
    /// The cell's data layer, or <see langword="null"/> for a base-map cell. A cell of several layers is loaded when any of
    /// them is active, which a single name cannot express: ask only when the cell places something a table lists.
    /// </summary>
    /// <exception cref="InvalidDataException">The cell belongs to more than one data layer.</exception>
    public static string? DataLayer(MapCell cell)
    {
        return cell.DataLayers.Length <= 1
            ? cell.DataLayers.FirstOrDefault()
            : throw new InvalidDataException($"{cell.PackageName} belongs to {cell.DataLayers.Length} data layers");
    }
}
