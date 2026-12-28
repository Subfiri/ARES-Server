using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World;

/// <content>The ziplines raiders ride: those the map places, those its launchers shoot out, and those raiders deploy.</content>
public sealed partial class RaidWorld
{
    /// <summary>The map's rideable ziplines.</summary>
    public ZiplineCatalog Ziplines { get; }

    /// <summary>The zipline launchers of the raid, or null in a raid without any. Advanced on the game loop only.</summary>
    public ZiplineLauncherStates? Launchers { get; }

    /// <summary>How clients get the launchers and their lines, or null on a map without any.</summary>
    public ZiplineLauncherCatalog? LauncherCatalog { get; }

    /// <summary>The player-placed ziplines deployed during the raid. Used on the game loop only.</summary>
    public WorldPlacedZiplines PlacedZiplines { get; }

    /// <summary>How clients receive player-placed ziplines.</summary>
    public PlacedZiplineBunches PlacedZiplineBunches { get; }

    /// <summary>Finds a player-placed zipline named by its actor GUID or attach-interaction GUID.</summary>
    /// <param name="guid">GUID named by the client.</param>
    /// <param name="interaction">True to match attach-interaction GUIDs; false to match actor GUIDs.</param>
    /// <returns>The placed zipline, or null if not found.</returns>
    internal RaidPlacedZipline? PlacedZiplineOf(ulong guid, bool interaction) =>
        PlacedZiplineBunches.IndexOf(guid, interaction) is { } index && index < PlacedZiplines.All.Count
            ? PlacedZiplines.All[index]
            : null;

    /// <summary>Validates player range and span, then deploys a player-placed zipline in the raid.</summary>
    /// <param name="player">The raider deploying the zipline.</param>
    /// <param name="start">Start anchor world position, in centimetres.</param>
    /// <param name="end">End anchor world position, in centimetres.</param>
    /// <param name="now">Current raid clock time, in seconds.</param>
    /// <param name="placed">The deployed zipline, or null if validation failed.</param>
    /// <returns>True when deployed; false when out of deploy range or span limits.</returns>
    internal bool TryPlaceZipline(RaidPlayer player, Vector3D start, Vector3D end, double now, out RaidPlacedZipline? placed)
    {
        Vector3D playerLocation = player.Motion?.Motion.Position ?? start;
        if (!WorldPlacedZiplines.CanPlace(playerLocation, start, end))
        {
            placed = null;
            return false;
        }

        return PlacedZiplines.TryPlace(PlacedBy(player.Id, start), start, end, WorldSeconds(now), out placed);
    }
}
