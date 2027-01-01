using System.Text.Json.Serialization;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Content;

/// <summary>
/// The Outpost of <see cref="AresContent.OutpostFile"/>: rooms whose slots hold furniture, workshop stations, Scrappy and further rooms. A
/// player moves in with an offer that takes the workshop and gives the first room, and every room more reaches a level that opens the next.
/// </summary>
public sealed class OutpostContent
{
    private readonly Dictionary<long, ItemDescription> _pieces;
    private readonly Dictionary<long, ItemDescription> _slots;
    private readonly HashSet<long> _rooms;

    internal OutpostContent(OutpostDocument file, IReadOnlyDictionary<long, IReadOnlyList<ItemAssetAmount>> recycling, Func<string, AresContentException> invalid)
    {
        (Project, LevelGroupId, RoomCounterAssetId, MoveIn, Definitions) = (file.Project, file.LevelGroup, file.RoomCounter, file.MoveIn,
            [.. file.Definitions.Select(definition => recycling.TryGetValue(definition.GameAssetId, out IReadOnlyList<ItemAssetAmount>? outputs) ? definition with { Recycle = ItemRewardPackages.Recycle(outputs) } : definition)]);
        Dictionary<long, ItemDescription> byAsset = StashContent.Index(Definitions, invalid);
        _rooms = [.. Of(OutpostItemTypes.Room).Select(room => room.GameAssetId)];
        _pieces = Of(OutpostItemTypes.Room).Concat(Of(OutpostItemTypes.Furniture)).ToDictionary(piece => piece.GameAssetId);
        _slots = Of(OutpostItemTypes.Slot).ToDictionary(slot => slot.GameAssetId);
        if (_pieces.Values.FirstOrDefault(piece => piece.SlotConfig is not StructuralItemSlots layout || layout.SlotAssetIds.Any(slot => !_slots.ContainsKey(slot))) is { } odd)
        {
            throw invalid($"{odd.GameAssetId} must have structural slots, each of them a defined {OutpostItemTypes.Slot}");
        }

        if (_slots.Values.FirstOrDefault(slot => slot.SlotConfig is not SingleItemSlot { IsRequired: false }) is { } required)
        {
            throw invalid($"slot {required.GameAssetId} must be an optional single slot");
        }

        if (!byAsset.ContainsKey(MoveIn.OwnerGameAssetId))
        {
            throw invalid($"the seller {MoveIn.OwnerGameAssetId} of moveIn must be defined");
        }

        Levels = file.Levels;
        if (Levels.Count == 0 || Levels[0].Rooms < 1 || Levels.Zip(Levels.Skip(1)).Any(pair => pair.First.Rooms >= pair.Second.Rooms))
        {
            throw invalid("levels must each take more rooms than the one before");
        }

        IReadOnlyList<OfferRewardedItem> rewards = MoveIn.RewardPackage.RewardedItems;
        Dictionary<string, OfferRewardedItem> named = new(StringComparer.Ordinal);
        if (rewards.Any(reward => reward.Amount != 1) || rewards.Where(reward => reward.AliasInstanceId.Length > 0).Any(reward => !named.TryAdd(reward.AliasInstanceId, reward)))
        {
            throw invalid("moveIn must give one of each reward, and name none twice");
        }

        string[] held = [.. rewards.SelectMany(reward => reward.Slots).Where(name => name.Length > 0)];
        if (held.Distinct(StringComparer.Ordinal).Count() != held.Length || held.Any(name => !named.TryGetValue(name, out OfferRewardedItem? piece) || !IsPiece(piece.GameAssetId)))
        {
            throw invalid("the slots of moveIn must each hold another piece of furniture or room it gives");
        }

        if (rewards.Count(reward => IsRoom(reward.GameAssetId) && !held.Contains(reward.AliasInstanceId)) != 1 || rewards.Count(reward => reward.GameAssetId == RoomCounterAssetId) != 1)
        {
            throw invalid("moveIn must give the first room and count it");
        }

        if (rewards.FirstOrDefault(reward => reward.Slots.Where((name, index) => name.Length > 0 && !Allows(reward.GameAssetId, index, named[name].GameAssetId)).Any()) is { } misplaced)
        {
            throw invalid($"{misplaced.GameAssetId} of moveIn holds something its slot does not allow");
        }

        return;

        IEnumerable<ItemDescription> Of(string type) => Definitions.Where(definition => definition.ItemType == type);
    }

    /// <summary>The project a player finishes before they can move in; zero for none.</summary>
    public int Project { get; }

    /// <summary>Id of the level group that counts the rooms.</summary>
    public int LevelGroupId { get; }

    /// <summary>The item whose amount is how many rooms the player has.</summary>
    public long RoomCounterAssetId { get; }

    /// <summary>The levels, by how many rooms reach them.</summary>
    public IReadOnlyList<OutpostLevel> Levels { get; }

    /// <summary>The offer that takes the workshop and gives the first room, with what stands in it. The client buys it by itself.</summary>
    public OfferDescription MoveIn { get; }

    /// <summary>The rooms, their slots, the furniture and the sellers of the Outpost, in serving order.</summary>
    public IReadOnlyList<ItemDescription> Definitions { get; }

    /// <summary>Whether <paramref name="assetId"/> is a room or a piece of furniture.</summary>
    public bool IsPiece(long assetId) => _pieces.ContainsKey(assetId);

    /// <summary>Whether <paramref name="assetId"/> is a room, which stays where it was built.</summary>
    public bool IsRoom(long assetId) => _rooms.Contains(assetId);

    /// <summary>The slots of a piece, in order.</summary>
    public IReadOnlyList<long> Slots(long assetId) => ((StructuralItemSlots)_pieces[assetId].SlotConfig!).SlotAssetIds;

    /// <summary>What taking a piece apart gives, or null when it can't be.</summary>
    public OfferRewardPackage? Recycled(long assetId) => _pieces.GetValueOrDefault(assetId)?.Recycle;

    /// <summary>Whether a slot of the piece <paramref name="holder"/> takes <paramref name="assetId"/>.</summary>
    public bool Allows(long holder, int slot, long assetId) => _pieces.ContainsKey(holder) && slot >= 0 && slot < Slots(holder).Count
        && Allowed(Slots(holder)[slot]).Contains(assetId);

    /// <summary>What a slot of the definition <paramref name="slotAssetId"/> takes: pieces, stations, Scrappy or items.</summary>
    public IReadOnlyList<long> Allowed(long slotAssetId) => ((SingleItemSlot)_slots[slotAssetId].SlotConfig!).AllowedSlotAssetIds;
}

/// <summary>Item types of what an Outpost is made of.</summary>
public static class OutpostItemTypes
{
    /// <summary>A room.</summary>
    public const string Room = "OutpostRoom";

    /// <summary>A slot of a room or a piece of furniture.</summary>
    public const string Slot = "OutpostSlot";

    /// <summary>A piece of furniture.</summary>
    public const string Furniture = "OutpostFurniture";
}

/// <summary>A level of the Outpost.</summary>
/// <param name="Rooms">How many rooms reach it.</param>
/// <param name="Rewards">The recipe unlocks it gives; one of them pays for the next room.</param>
public sealed record OutpostLevel(
    [property: JsonPropertyName("rooms")] int Rooms,
    [property: JsonPropertyName("rewards")] IReadOnlyList<long> Rewards);

/// <summary><c>outpost.json</c>: the Outpost.</summary>
/// <param name="Project">The project a player finishes before they can move in; zero for none.</param>
/// <param name="LevelGroup">Id of the level group that counts the rooms.</param>
/// <param name="RoomCounter">The item whose amount is how many rooms the player has.</param>
/// <param name="Levels">The levels.</param>
/// <param name="MoveIn">The offer that moves a player in.</param>
/// <param name="Definitions">The rooms, their slots, the furniture and the sellers.</param>
internal sealed record OutpostDocument(
    [property: JsonPropertyName("project")] int Project,
    [property: JsonPropertyName("levelGroup")] int LevelGroup,
    [property: JsonPropertyName("roomCounter")] long RoomCounter,
    [property: JsonPropertyName("levels")] IReadOnlyList<OutpostLevel> Levels,
    [property: JsonPropertyName("moveIn")] OfferDescription MoveIn,
    [property: JsonPropertyName("definitions")] IReadOnlyList<ItemDescription> Definitions);
