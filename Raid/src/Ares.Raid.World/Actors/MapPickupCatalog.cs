using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>A pickup that is part of a level: every client that shows the level has its actor already.</summary>
/// <param name="Placement">Where the map places it and what it holds.</param>
/// <param name="Guid">The pickup actor.</param>
/// <param name="Interaction">Its interaction component.</param>
/// <param name="RootCollider">Its collision mesh component.</param>
public sealed record MapPickup(PlacedPickup Placement, ulong Guid, ulong Interaction, ulong RootCollider);

/// <summary>
/// The pickups that are part of a level. Clients show them and their prompts from the start, but nobody can take one before the server
/// has named it by its map path.
/// </summary>
public sealed class MapPickupCatalog
{
    private readonly ObjectExports _exports;

    /// <summary>Names the pickups.</summary>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    public MapPickupCatalog(MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        All = [.. (map.Onboarding?.Pickups ?? []).Select(Name)];
        _exports = paths.Exports();
        return;

        MapPickup Name(PlacedPickup placed)
        {
            ulong actor = paths.MapObject(paths.Level(placed.Cell), placed.Actor);
            return new MapPickup(placed, actor, paths.MapObject(actor, Pickups.InteractionComponent), paths.MapObject(actor, Pickups.RootColliderComponent));
        }
    }

    /// <summary>The pickups, in map order.</summary>
    public IReadOnlyList<MapPickup> All { get; }

    /// <summary>Exports a component of a pickup, with the pickup and its level. The path is so long that each component has its own bunch.</summary>
    /// <param name="component">The component.</param>
    /// <param name="levels">The levels the client has under names of its own, with those names.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(ulong component, IReadOnlyDictionary<string, string> levels) => Bunches.Exports(_exports, [component], levels);
}
