using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The workshop branch of a projected inventory: the root item, its room slot, the room, the room's station slots and
/// the station each one holds. A station's instance id derives from the player and the station's first level, so it stays the
/// same when the station is upgraded or moved.
/// </summary>
internal sealed class WorkshopBranch
{
    // Every station the player could own, by instance id: a batch may place one it buys.
    private readonly Dictionary<string, long> _stations;
    private readonly Dictionary<string, int> _slots = new(StringComparer.Ordinal);
    private readonly WorkshopContent _content;

    /// <summary>Builds the branch of <paramref name="workshop"/>; none when it is null.</summary>
    /// <param name="content">The workshop structure.</param>
    /// <param name="userId">The player.</param>
    /// <param name="workshop">The owned stations.</param>
    /// <param name="moved">The player moved into the Outpost: there are the stations without a room, wherever they stand.</param>
    /// <param name="structure">Makes the node of an asset at a structural path with its ordered children.</param>
    internal WorkshopBranch(WorkshopContent content, long userId, PlayerWorkshop? workshop, bool moved, Func<long, string, IReadOnlyList<string>, InventoryItem> structure)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        ArgumentNullException.ThrowIfNull(structure);
        _content = content;
        _stations = content.Stations.Values.Distinct().ToDictionary(firstLevel => StationInstanceId(content, userId, firstLevel), StringComparer.Ordinal);
        List<InventoryItem> items = [];
        Items = items.AsReadOnly();
        if (workshop is null)
        {
            return;
        }

        if (moved)
        {
            items.AddRange(workshop.Stations.Select(Station));
            return;
        }

        List<string> slots = [];
        for (int index = 0; index < content.StationSlots; index++)
        {
            List<string> held = [];
            if (workshop.Stations.FirstOrDefault(built => content.ShownSlot(built.AssetId, built.Slot) == index) is { } station)
            {
                InventoryItem item = Station(station);
                items.Add(item);
                held.Add(item.InstanceId);
            }

            InventoryItem slot = structure(content.StationSlotAssetId, "workshop/slots/" + index.ToString(CultureInfo.InvariantCulture), held.AsReadOnly());
            items.Add(slot);
            slots.Add(slot.InstanceId);
            _slots.Add(slot.InstanceId, index);
        }

        InventoryItem room = structure(content.RoomAssetId, "workshop/room", slots.AsReadOnly());
        InventoryItem roomSlot = structure(content.RoomSlotAssetId, "workshop/room-slot", [room.InstanceId]);
        items.AddRange([room, roomSlot, structure(content.RootAssetId, "workshop", [roomSlot.InstanceId])]);
        return;

        // The version names the level, because an upgrade changes nothing else of the item.
        InventoryItem Station(PlayerStation station) => structure(station.AssetId, StationPath(content, station.AssetId), []) with
        {
            ETag = "ares-station-" + station.AssetId.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Every node of the branch.</summary>
    internal IReadOnlyList<InventoryItem> Items { get; }

    /// <summary>The instance id a station has in the inventory of player <paramref name="userId"/>, given any of its levels.</summary>
    internal static string StationInstanceId(WorkshopContent content, long userId, long assetId) =>
        InventoryProjection.StructuralId(userId, StationPath(content, assetId));

    /// <summary>Whether <paramref name="instanceId"/> is a station, owned or not, or a station slot of the branch.</summary>
    internal bool Contains(string instanceId) =>
        !string.IsNullOrEmpty(instanceId) && (_stations.ContainsKey(instanceId) || _slots.ContainsKey(instanceId));

    /// <summary>
    /// Moves stations of <paramref name="workshop"/> between the slots of the room. Every moving station is lifted out first,
    /// so two can swap; the last move of a station wins. Returns null when a move names something other than an owned station
    /// and a slot, or two stations end in one slot. A room with a fixed station order keeps every station where it is.
    /// </summary>
    internal PlayerWorkshop? Move(PlayerWorkshop workshop, IEnumerable<SetItemParents> moves, out bool changed)
    {
        ArgumentNullException.ThrowIfNull(workshop);
        ArgumentNullException.ThrowIfNull(moves);
        changed = false;
        Dictionary<long, int> targets = [];
        foreach (SetItemParents move in moves)
        {
            if (move is null || move.ParentInstanceIds is not { Count: > 0 }
                || !_stations.TryGetValue(move.ItemInstanceId, out long station) || !_slots.TryGetValue(move.ParentInstanceIds[0], out int slot)
                || workshop.Stations.All(owned => _content.FirstLevel(owned.AssetId) != station))
            {
                return null;
            }

            targets[station] = slot;
        }

        if (_content.StationOrder.Count > 0)
        {
            return workshop;
        }

        PlayerStation[] placed =
        [
            .. workshop.Stations.Select(station => targets.TryGetValue(_content.FirstLevel(station.AssetId), out int slot) ? station with { Slot = slot } : station),
        ];
        if (placed.DistinctBy(station => station.Slot).Count() != placed.Length)
        {
            return null;
        }

        changed = !placed.SequenceEqual(workshop.Stations);
        return changed ? new PlayerWorkshop(placed) : workshop;
    }

    private static string StationPath(WorkshopContent content, long assetId) =>
        "workshop/stations/" + content.FirstLevel(assetId).ToString(CultureInfo.InvariantCulture);
}
