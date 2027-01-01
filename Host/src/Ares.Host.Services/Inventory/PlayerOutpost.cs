namespace Ares.Host.Services.Inventory;

/// <summary>A player's Outpost, which takes the place of their workshop. The stations stay in <see cref="PlayerInventory.Workshop"/>.</summary>
/// <param name="Pieces">The rooms and the furniture.</param>
/// <param name="Places">What stands where. A piece, station or Scrappy without a place is stored; each of the <see cref="Items"/> has one.</param>
/// <param name="Rooms">How many rooms the player installed.</param>
public sealed record PlayerOutpost(IReadOnlyList<OutpostPiece> Pieces, IReadOnlyList<OutpostPlace> Places, int Rooms)
{
    /// <summary>The items the player put on furniture. They are in no other container.</summary>
    public IReadOnlyList<OwnedItem> Items { get; init; } = [];

    internal OutpostPiece? Piece(string instanceId) => Pieces.FirstOrDefault(piece => piece.InstanceId == instanceId);

    internal OutpostPlace? PlaceOf(string instanceId) => Places.FirstOrDefault(place => place.InstanceId == instanceId);
}

/// <summary>A room or a piece of furniture.</summary>
public sealed record OutpostPiece(string InstanceId, long AssetId);

/// <summary>A slot and what stands in it.</summary>
/// <param name="InstanceId">What stands there: a piece, a station, Scrappy or an item.</param>
/// <param name="HolderId">The piece with the slot.</param>
/// <param name="Slot">The slot, from 0.</param>
public sealed record OutpostPlace(string InstanceId, string HolderId, int Slot);
