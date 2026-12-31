using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The Outpost of a projected inventory: its rooms and furniture, each with its slots, and what stands in them. What stands nowhere is an
/// item no slot holds, which the client shows as stored.
/// </summary>
internal sealed class OutpostBranch
{
    private readonly OutpostContent _content;
    private readonly PlayerOutpost? _outpost;
    private readonly Dictionary<string, (string Holder, int Index)> _slots = new(StringComparer.Ordinal);

    /// <summary>Builds the branch of <paramref name="outpost"/>; none when it is null.</summary>
    /// <param name="content">The Outpost's content.</param>
    /// <param name="userId">The player.</param>
    /// <param name="outpost">What the player has of it.</param>
    /// <param name="structure">Makes the node of an asset at a structural path with its ordered children.</param>
    internal OutpostBranch(OutpostContent content, long userId, PlayerOutpost? outpost, Func<long, string, IReadOnlyList<string>, InventoryItem> structure)
    {
        (_content, _outpost) = (content, outpost);
        List<InventoryItem> items = [];
        Items = items.AsReadOnly();
        if (outpost is null)
        {
            return;
        }

        // An update of the content can take a piece away that a player has. Its slot is empty then, and what stood on it is stored.
        HashSet<string> gone = [.. outpost.Pieces.Where(piece => !content.IsPiece(piece.AssetId)).Select(piece => piece.InstanceId)];
        Dictionary<(string, int), string> held = outpost.Places.Where(place => !gone.Contains(place.InstanceId)).ToDictionary(place => (place.HolderId, place.Slot), place => place.InstanceId);
        foreach (OutpostPiece piece in outpost.Pieces.Where(piece => !gone.Contains(piece.InstanceId)))
        {
            List<string> slots = [];
            foreach ((int index, long asset) in content.Slots(piece.AssetId).Index())
            {
                InventoryItem slot = structure(asset, "outpost/" + piece.InstanceId + "/" + index.ToString(CultureInfo.InvariantCulture),
                    held.GetValueOrDefault((piece.InstanceId, index)) is { } standing ? [standing] : []);
                items.Add(slot);
                slots.Add(slot.InstanceId);
                _slots.Add(slot.InstanceId, (piece.InstanceId, index));
            }

            items.Add(structure(piece.AssetId, "outpost/" + piece.InstanceId, slots.AsReadOnly()) with { InstanceId = piece.InstanceId });
        }

        items.Add(new InventoryItem(InventoryProjection.StructuralId(userId, "outpost/rooms"), content.RoomCounterAssetId, outpost.Rooms, [], OwnedItem.FullDurability,
            OwnedItem.FullDurability, "", "ares-outpost-rooms-" + outpost.Rooms.ToString(CultureInfo.InvariantCulture), 0));
    }

    /// <summary>Every node of the branch.</summary>
    internal IReadOnlyList<InventoryItem> Items { get; }

    /// <summary>Whether <paramref name="instanceId"/> is a piece or a slot of the Outpost.</summary>
    internal bool Contains(string instanceId) => _slots.ContainsKey(instanceId) || _outpost?.Piece(instanceId) is not null;

    /// <summary>
    /// Moves pieces, stations and Scrappy between slots, or puts them away with a move to no slot. Everything that moves is lifted out first,
    /// so two can swap; what stood in a slot that something else takes is put away. Returns null when a move names something the player does
    /// not have, a slot that does not take it or is inside of it, or a room that is built already.
    /// </summary>
    /// <param name="outpost">The Outpost, with what the batch bought.</param>
    /// <param name="moves">The moves.</param>
    /// <param name="fittings">The player's stations and Scrappy, by instance id.</param>
    internal PlayerOutpost? Move(PlayerOutpost outpost, IReadOnlyList<SetItemParents> moves, IReadOnlyDictionary<string, long> fittings)
    {
        Dictionary<string, (string Holder, int Index)?> targets = new(StringComparer.Ordinal);
        foreach (SetItemParents move in moves)
        {
            (string Holder, int Index)? target = null;
            if (move.ParentInstanceIds is [var parent])
            {
                if (!_slots.TryGetValue(parent, out (string, int) slot))
                {
                    return null;
                }

                target = slot;
            }

            targets[move.ItemInstanceId] = target;
        }

        PlayerOutpost lifted = outpost with { Places = [.. outpost.Places.Where(place => !targets.ContainsKey(place.InstanceId))] };
        foreach ((string id, (string Holder, int Index)? target) in targets)
        {
            long? asset = outpost.Piece(id)?.AssetId ?? (fittings.TryGetValue(id, out long fitting) ? fitting : null);
            if (asset is not { } moving || _content.IsRoom(moving) && (target is null || outpost.PlaceOf(id) is not null))
            {
                return null;
            }

            if (target is not var (holder, index))
            {
                continue;
            }

            if (Put(_content, lifted, id, moving, holder, index) is not { } placed)
            {
                return null;
            }

            lifted = placed;
        }

        return lifted;
    }

    /// <summary>
    /// Puts something that stands nowhere into a slot; what stood there is put away. Returns null when the slot does not take it, holds a
    /// room, or is inside of it.
    /// </summary>
    internal static PlayerOutpost? Put(OutpostContent content, PlayerOutpost outpost, string id, long asset, string holder, int slot)
    {
        if (outpost.Piece(holder) is not { } piece || !content.Allows(piece.AssetId, slot, asset)
            || outpost.Places.Any(place => place.HolderId == holder && place.Slot == slot && outpost.Piece(place.InstanceId) is { } standing && content.IsRoom(standing.AssetId)))
        {
            return null;
        }

        for (string? above = holder; above is not null; above = outpost.PlaceOf(above)?.HolderId)
        {
            if (above == id)
            {
                return null;
            }
        }

        return outpost with { Places = [.. outpost.Places.Where(place => place.HolderId != holder || place.Slot != slot), new OutpostPlace(id, holder, slot)] };
    }
}
