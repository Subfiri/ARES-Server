using Ares.Common.GameData;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Onboarding;

/// <summary>
/// The names a client gives a level it loads a copy of (<see cref="LevelCopy"/>). The server finds the objects in the copy by them, so
/// every name of a copy comes from here.
/// </summary>
public static class LevelCopyNames
{
    /// <summary>The copy's package: next to the level's own, under the copy's name.</summary>
    /// <param name="copy">The copy.</param>
    /// <returns>The package path.</returns>
    public static string Package(LevelCopy copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        return $"{copy.Package[..copy.Package.LastIndexOf('/')]}/{copy.InstanceName}";
    }

    /// <summary>
    /// The world in the copy's package. That it keeps the level's name is not proven: when the log says that the client does not find the
    /// copy's objects, <see cref="LevelCopy.InstanceName"/> is the name to try here.
    /// </summary>
    /// <param name="copy">The copy.</param>
    /// <returns>The world's name.</returns>
    public static string World(LevelCopy copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        return copy.WorldName;
    }

    /// <summary>The object path of the level a client makes the copy from.</summary>
    /// <param name="copy">The copy.</param>
    /// <returns>The path.</returns>
    public static string Source(LevelCopy copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        return $"{copy.Package}.{copy.WorldName}";
    }

    /// <summary>The map's copy of a level.</summary>
    /// <param name="map">The map.</param>
    /// <param name="level">The level's own package.</param>
    /// <returns>The copy, or null for a level the map has no copy of.</returns>
    public static LevelCopy? CopyOf(MapData map, string level)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map.LevelCopies.FirstOrDefault(copy => copy.Package == level);
    }
}
