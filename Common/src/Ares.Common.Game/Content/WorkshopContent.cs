using System.Text.Json.Serialization;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Content;

/// <summary>
/// The workshop structure of <see cref="AresContent.WorkshopFile"/>: the root item, the room slot it lists, the room in that
/// slot, the station slots of the room and the stations, each level of a station an item of its own that upgrades into the
/// next. The game only shows the stations of a room its workshop scene has, with as many station slots as the scene.
/// </summary>
public sealed class WorkshopContent
{
    private readonly Dictionary<long, long> _firstLevels = [];

    internal WorkshopContent(WorkshopDocument file, Func<string, AresContentException> invalid)
    {
        RootAssetId = file.RootAssetId;
        RoomSlotAssetId = file.RoomSlotAssetId;
        RoomAssetId = file.RoomAssetId;
        Definitions = file.Definitions;
        Dictionary<long, ItemDescription> byAsset = StashContent.Index(file.Definitions, invalid);
        if (!byAsset.TryGetValue(RootAssetId, out ItemDescription? root) || root.SlotConfig is not StructuralItemSlots { SlotAssetIds: [var listed] } || listed != RoomSlotAssetId)
        {
            throw invalid($"root {RootAssetId} must be defined with roomSlot {RoomSlotAssetId} as its only slot");
        }

        if (!byAsset.TryGetValue(RoomSlotAssetId, out ItemDescription? slot) || slot.SlotConfig is not SingleItemSlot { IsRequired: true } rooms
            || !rooms.AllowedSlotAssetIds.Contains(RoomAssetId))
        {
            throw invalid($"roomSlot {RoomSlotAssetId} must be defined as a required single slot that allows room {RoomAssetId}");
        }

        if (!byAsset.TryGetValue(RoomAssetId, out ItemDescription? room) || room.SlotConfig is not ItemSlotArray { NumberOfSlots: > 0 and <= int.MaxValue } layout)
        {
            throw invalid($"room {RoomAssetId} must be defined with an array of station slots");
        }

        StationSlots = (int)layout.NumberOfSlots;
        StationSlotAssetId = layout.SlotAssetId;
        if (!byAsset.TryGetValue(StationSlotAssetId, out ItemDescription? stationSlot) || stationSlot.SlotConfig is not SingleItemSlot { IsRequired: false } stations)
        {
            throw invalid($"station slot {StationSlotAssetId} must be defined as an optional single slot");
        }

        HashSet<long> structure = [RootAssetId, RoomSlotAssetId, RoomAssetId, StationSlotAssetId];
        ItemDescription[] levels = [.. file.Definitions.Where(definition => !structure.Contains(definition.GameAssetId))];
        if (levels.FirstOrDefault(level => !stations.AllowedSlotAssetIds.Contains(level.GameAssetId) || level.SlotConfig is not (null or NoItemSlots)) is { } misplaced)
        {
            throw invalid($"station {misplaced.GameAssetId} must be allowed by station slot {StationSlotAssetId} and hold no slots");
        }

        HashSet<long> upgraded = [.. levels.Select(level => level.Upgrade?.NextItemGameAssetId ?? 0)];
        foreach (ItemDescription station in levels.Where(level => !upgraded.Contains(level.GameAssetId)))
        {
            ItemDescription level = station;
            while (true)
            {
                if (!_firstLevels.TryAdd(level.GameAssetId, station.GameAssetId))
                {
                    throw invalid($"station {level.GameAssetId} belongs to two upgrade chains");
                }

                if (level.Upgrade is not { NextItemGameAssetId: not 0 } upgrade)
                {
                    break;
                }

                CheckUpgrade(level.GameAssetId, upgrade);
                level = levels.FirstOrDefault(next => next.GameAssetId == upgrade.NextItemGameAssetId)
                    ?? throw invalid($"station {level.GameAssetId} upgrades into {upgrade.NextItemGameAssetId}, which is not a defined station");
            }
        }

        if (levels.FirstOrDefault(level => !_firstLevels.ContainsKey(level.GameAssetId)) is { } looped)
        {
            throw invalid($"the upgrade chain of station {looped.GameAssetId} never starts");
        }

        Currencies = file.Currencies;
        StartingStations = file.StartingStations;
        if (StartingStations.FirstOrDefault(station => !IsStation(station)) is var unknown and not 0)
        {
            throw invalid($"startingStations names {unknown}, which is not a defined station");
        }

        if (StartingStations.Select(FirstLevel).Distinct().Count() != StartingStations.Count || StartingStations.Count > StationSlots)
        {
            throw invalid("startingStations must be different stations that fit the room");
        }

        StationOrder = file.StationOrder ?? [];
        if (StationOrder.Any(station => !IsStation(station) || FirstLevel(station) != station) || StationOrder.Distinct().Count() != StationOrder.Count
            || StationOrder.Count > StationSlots || StationOrder.Count > 0 && StartingStations.Any(station => !StationOrder.Contains(FirstLevel(station))))
        {
            throw invalid("stationOrder must name the first level of different stations that fit the room, the startingStations included");
        }

        return;

        void CheckUpgrade(long asset, ItemUpgradeDescription upgrade)
        {
            if (upgrade.Cost is not ItemAmountsOfferCost cost || cost.ItemAmounts.Any(price => price.Amount <= 0))
            {
                throw invalid($"the upgrade of {asset} must cost positive item amounts");
            }

            if (!ShownPrice.Matches(upgrade.CostPackage, upgrade.Cost))
            {
                throw invalid($"the upgrade of {asset} {ShownPrice.Rule}");
            }
        }
    }

    /// <summary>The top-level item holding the workshop.</summary>
    public long RootAssetId { get; }

    /// <summary>The slot holding the room.</summary>
    public long RoomSlotAssetId { get; }

    /// <summary>The room of every workshop.</summary>
    public long RoomAssetId { get; }

    /// <summary>The slot of the room that holds a station.</summary>
    public long StationSlotAssetId { get; }

    /// <summary>How many stations the room holds.</summary>
    public int StationSlots { get; }

    /// <summary>The stations a new workshop has, in slot order.</summary>
    public IReadOnlyList<long> StartingStations { get; }

    /// <summary>
    /// The first level of each station the room shows, in slot order. Empty when every station stands in the slot the player
    /// built it in.
    /// </summary>
    public IReadOnlyList<long> StationOrder { get; }

    /// <summary>Technical names of the currencies only the workshop uses, such as research points.</summary>
    public IReadOnlyList<string> Currencies { get; }

    /// <summary>The workshop structure and every station level, in serving order.</summary>
    public IReadOnlyList<ItemDescription> Definitions { get; }

    /// <summary>Every station level, by asset id, with the first level of its station.</summary>
    public IReadOnlyDictionary<long, long> Stations => _firstLevels.AsReadOnly();

    /// <summary>Whether <paramref name="assetId"/> is a level of a station.</summary>
    public bool IsStation(long assetId) => _firstLevels.ContainsKey(assetId);

    /// <summary>The first level of the station <paramref name="assetId"/> is a level of; it names the station whatever its level.</summary>
    public long FirstLevel(long assetId) => _firstLevels[assetId];

    /// <summary>The slot of the room that shows the station <paramref name="assetId"/> built in <paramref name="slot"/>; -1 when the room does not show it.</summary>
    public int ShownSlot(long assetId, int slot) =>
        StationOrder.Count > 0 ? StationOrder.ToList().IndexOf(FirstLevel(assetId)) : slot >= 0 && slot < StationSlots ? slot : -1;
}

/// <summary><c>workshop.json</c>: the workshop structure.</summary>
/// <param name="RootAssetId">The top-level item holding the workshop.</param>
/// <param name="RoomSlotAssetId">The slot holding the room.</param>
/// <param name="RoomAssetId">The room of every workshop.</param>
/// <param name="StartingStations">The stations a new workshop has.</param>
/// <param name="Currencies">Technical names of the currencies only the workshop uses.</param>
/// <param name="Definitions">The root, the room slot, the room, the station slot and every station level, in serving order.</param>
/// <param name="StationOrder">The stations the room shows, in slot order; without it, each stands where it was built.</param>
internal sealed record WorkshopDocument(
    [property: JsonPropertyName("root")] long RootAssetId,
    [property: JsonPropertyName("roomSlot")] long RoomSlotAssetId,
    [property: JsonPropertyName("room")] long RoomAssetId,
    [property: JsonPropertyName("startingStations")] IReadOnlyList<long> StartingStations,
    [property: JsonPropertyName("currencies")] IReadOnlyList<string> Currencies,
    [property: JsonPropertyName("definitions")] IReadOnlyList<ItemDescription> Definitions,
    [property: JsonPropertyName("stationOrder")] IReadOnlyList<long>? StationOrder = null);
