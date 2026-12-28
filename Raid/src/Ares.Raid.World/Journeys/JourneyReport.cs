using System.Buffers.Binary;
using System.Collections.Immutable;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.World.Journeys;

/// <summary>
/// A player's journey as their client gets it at the end of their round: how much there is of each kind, then the entries in
/// parts of at most <see cref="JourneyProtocol.PartSize"/>. It does not change once made.
/// </summary>
internal sealed class JourneyReport
{
    // The lists of a journey, in the order the game fills its parts.
    private static readonly ImmutableArray<(string List, string Count)> s_lists =
    [
        (PropertyNames.PlayerLocationArray, PropertyNames.PlayerLocationCount),
        (PropertyNames.PlayerDamagedInfoArray, PropertyNames.PlayerDamagedCount),
        (PropertyNames.ConstructDamagedInfoArray, PropertyNames.ConstructDamagedCount),
        (PropertyNames.ExtractionPointInteractionArray, PropertyNames.ExtractionPointInteractionCount),
        (PropertyNames.ItemLootedArray, PropertyNames.ItemLootedCount),
        (PropertyNames.PlayerRevivedArray, PropertyNames.PlayerRevivedCount),
        (PropertyNames.PlayerKilledArray, PropertyNames.PlayerKilledCount),
        (PropertyNames.FullPlayerList, PropertyNames.FullPlayerListCount),
        (PropertyNames.SquadMemberIds, PropertyNames.SquadMemberIdsCount),
    ];

    private readonly long _player;
    private readonly Dictionary<long, UniqueNetId> _ids;
    private readonly string _location;
    private readonly ImmutableArray<JourneySurvivor> _survivors;
    private readonly ImmutableArray<(string List, object Entry)> _entries;

    private JourneyReport(long player, Dictionary<long, UniqueNetId> ids, string location, PlayerJourney journey, IReadOnlyList<long> squad)
    {
        _player = player;
        _ids = ids;
        _location = location;
        _survivors = [.. journey.Survivors];
        _entries =
        [
            // The places of others stand after the player's own of the same moment.
            .. journey.Places.Concat(journey.Others).OrderBy(place => place.At).Select(place => (PropertyNames.PlayerLocationArray, (object)place)),
            .. journey.Hits.Select(hit => (PropertyNames.PlayerDamagedInfoArray, (object)hit)),
            .. journey.ArcHits.Select(hit => (PropertyNames.ConstructDamagedInfoArray, (object)hit)),
            .. journey.Extractions.Select(extraction => (PropertyNames.ExtractionPointInteractionArray, (object)extraction)),
            .. journey.Loot.Select(loot => (PropertyNames.ItemLootedArray, (object)loot)),
            .. journey.Revives.Select(revive => (PropertyNames.PlayerRevivedArray, (object)revive)),
            .. journey.Death is { } death ? [(PropertyNames.PlayerKilledArray, KilledBy(player, death, journey.DownedBy))] : (IEnumerable<(string, object)>)[],
            .. ids.Values.Select(id => (PropertyNames.FullPlayerList, (object)id)),
            .. squad.Where(ids.ContainsKey).Select(id => (PropertyNames.SquadMemberIds, (object)ids[id])),
        ];
    }

    /// <summary>How many parts the entries take.</summary>
    public int Parts => (_entries.Length + JourneyProtocol.PartSize - 1) / JourneyProtocol.PartSize;

    /// <summary>The parameters of the call that tells how much there is.</summary>
    public Dictionary<string, object?> Summary
    {
        get
        {
            Dictionary<string, object?> summary = new()
            {
                [PropertyNames.HadRecording] = true,
                [PropertyNames.ExtractionInfoCount] = _survivors.Length,
            };
            foreach ((string list, string count) in s_lists)
            {
                summary[count] = _entries.Count(entry => entry.List == list);
            }

            return new Dictionary<string, object?> { [PropertyNames.Summary] = summary };
        }
    }

    /// <summary>The journey of a player.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="player">The player, whose raid is over.</param>
    /// <returns>The report.</returns>
    public static JourneyReport Of(RaidWorld raid, RaidPlayer player)
    {
        ArgumentNullException.ThrowIfNull(raid);
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<long, UniqueNetId> ids = [];
        foreach (RaidPlayer raider in raid.Players)
        {
            if (raid.State.FindPlayer(raider.Id) is { } actors && raid.State.Actor(actors.PlayerState).Properties[PropertyNames.UniqueId] is UniqueNetId id)
            {
                ids.Add(raider.Id, id);
            }
        }

        return new JourneyReport(player.Id, ids, raid.GameData.Map.GameMode.LocationTag, player.Journey, [.. player.Party.Where(id => id != player.Id)]);
    }

    /// <summary>The parameters of the call that brings a part.</summary>
    /// <param name="part">Its number, from 0.</param>
    /// <returns>The parameters.</returns>
    public Dictionary<string, object?> Part(int part)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(part);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(part, Parts);
        int start = part * JourneyProtocol.PartSize;
        ILookup<string, object> entries = _entries.AsSpan(start, Math.Min(JourneyProtocol.PartSize, _entries.Length - start)).ToArray()
            .ToLookup(entry => entry.List, entry => entry.Entry);
        Dictionary<string, object?> data = new()
        {
            [PropertyNames.LocalPlayerId] = Id(_player),
            [PropertyNames.SessionInfo] = new Dictionary<string, object?>
            {
                [PropertyNames.GameModeIdentifier] = new GameplayTag(RaidProtocol.GameModeTag),
                [PropertyNames.LocationIdentifier] = new GameplayTag(_location),
            },
            [PropertyNames.ExtractionInfo] = (object?[])[.. _survivors.Select(survivor => new Dictionary<string, object?>
            {
                [PropertyNames.PlayerId] = Id(survivor.Player),
                [PropertyNames.Health] = survivor.Health,
            })],
        };
        foreach ((string list, _) in s_lists)
        {
            data[list] = (object?[])[.. entries[list].Select(Members)];
        }

        return new Dictionary<string, object?> { [PropertyNames.DataWrapper] = data };
    }

    // Whom the client names as the player's killer: the raider who finished them, else who downed them, else nobody but themselves.
    private static JourneyKill KilledBy(long player, JourneyDeath death, JourneyHit? downedBy) =>
        death.Killer is { } killer ? new JourneyKill(death, killer, null)
        : downedBy?.Arc is { } arc ? new JourneyKill(death, null, arc)
        : new JourneyKill(death, downedBy?.By ?? player, null);

    // An entry as the call's codec takes it: a struct's members by name, or a player's id.
    private object Members(object entry) => entry switch
    {
        JourneyPlace place => new Dictionary<string, object?>
        {
            [PropertyNames.Timestamp] = place.At,
            [PropertyNames.PlayerId] = Id(place.Player),
            [PropertyNames.Location] = place.Location,
            [PropertyNames.ForwardVector] = place.Forward,
            [PropertyNames.Relation] = (ulong)place.Relation,
        },
        JourneyHit hit => new Dictionary<string, object?>
        {
            [PropertyNames.Timestamp] = hit.At,
            [PropertyNames.ConstructAssetId] = hit.Arc?.AssetId ?? 0,
            [PropertyNames.ConstructSpawnId] = hit.Arc?.Index ?? JourneyProtocol.NoArc,
            [PropertyNames.EnvironmentalDamageSourceId] = 0L,
            [PropertyNames.InstigatorPlayerId] = Id(hit.By),
            [PropertyNames.VictimPlayerId] = Id(hit.Victim),
            [PropertyNames.ImpactLocation] = hit.Impact,
            [PropertyNames.BodyPartHit] = (ulong)JourneyProtocol.AnyBodyPart,
            [PropertyNames.Origin] = hit.Origin,
            [PropertyNames.RawDamage] = hit.Damage,
            [PropertyNames.HealthDelta] = hit.HealthLost,
            [PropertyNames.CurrentHealth] = hit.Health,
            [PropertyNames.MaxHealth] = hit.MaxHealth,
            [PropertyNames.CurrentArmorData] = new Dictionary<string, object?>
            {
                [PropertyNames.CurrentHealth] = hit.Shield.Health,
                [PropertyNames.ArmorDelta] = hit.Shield.Lost,
                [PropertyNames.DamageMitigatedByArmor] = hit.Shield.Mitigated,
                [PropertyNames.MaxArmorValue] = hit.Shield.MaxHealth,
                [PropertyNames.ArmorAssetId] = hit.Shield.AssetId,
            },
            [PropertyNames.DamagingItemAssetId] = hit.ItemAssetId,
            [PropertyNames.VictimPreviousStatus] = (ulong)hit.Before,
            [PropertyNames.VictimNewStatus] = (ulong)hit.After,
            [PropertyNames.InstigatorStatus] = (ulong)hit.ByStatus,
        },
        JourneyArcHit hit => new Dictionary<string, object?>
        {
            [PropertyNames.Timestamp] = hit.At,
            [PropertyNames.ConstructSpawnId] = hit.Arc.Index,
            [PropertyNames.ConstructAssetId] = hit.Arc.AssetId,
            [PropertyNames.PlayerInstigatorId] = Id(_player),
            [PropertyNames.ImpactLocation] = hit.Impact,
            [PropertyNames.Origin] = hit.Origin,
            [PropertyNames.Delta] = hit.Damage,
            // The client does not read which part it was.
            [PropertyNames.AffectedPartId] = 0,
            [PropertyNames.EventId] = 0,
            [PropertyNames.PartDestroyed] = false,
            [PropertyNames.ConstructDestroyed] = hit.Destroyed,
            [PropertyNames.DamagingItemAssetId] = hit.ItemAssetId,
        },
        JourneyExtraction extraction => new Dictionary<string, object?>
        {
            [PropertyNames.Timestamp] = extraction.At,
            [PropertyNames.PlayerId] = Id(_player),
            [PropertyNames.EventType] = (ulong)extraction.Event,
            [PropertyNames.ExtractionPointName] = ExtractionShutdowns.NameOf(extraction.TitleKey),
            [PropertyNames.ExtractionPointLocation] = extraction.Location,
            [PropertyNames.ExtractedPlayerIds] = (object?[])[.. extraction.With.Select(id => Id(id))],
        },
        JourneyLoot loot => new Dictionary<string, object?>
        {
            [PropertyNames.Timestamp] = loot.At,
            [PropertyNames.ItemAssetId] = loot.AssetId,
            [PropertyNames.ItemInstanceId] = Members(loot.Id),
            [PropertyNames.Amount] = loot.Amount,
            [PropertyNames.PickupLocation] = loot.Location,
        },
        JourneyRevive revive => new Dictionary<string, object?>
        {
            [PropertyNames.RevivedPlayer] = Id(revive.Revived),
            [PropertyNames.Reviver] = Id(revive.Reviver),
            [PropertyNames.ItemUsedIfAny] = revive.ItemAssetId,
            [PropertyNames.Timestamp] = revive.At,
            [PropertyNames.Location] = revive.Location,
        },
        JourneyKill kill => new Dictionary<string, object?>
        {
            [PropertyNames.Timestamp] = kill.Death.At,
            [PropertyNames.Location] = kill.Death.Location,
            [PropertyNames.InstigatorId] = Id(kill.By),
            [PropertyNames.ConstructId] = new Dictionary<string, object?>
            {
                [PropertyNames.SpawnId] = kill.Arc?.Index ?? JourneyProtocol.NoArc,
                [PropertyNames.AssetId] = kill.Arc?.AssetId ?? 0,
            },
        },
        UniqueNetId id => id,
        _ => throw new InvalidOperationException($"A journey has no {entry.GetType().Name}"),
    };

    // An id as the engine splits it: four numbers, its hexadecimal digits in order.
    private static Dictionary<string, object?> Members(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        _ = id.TryWriteBytes(bytes, bigEndian: true, out _);
        return new Dictionary<string, object?>
        {
            [PropertyNames.A] = BinaryPrimitives.ReadInt32BigEndian(bytes),
            [PropertyNames.B] = BinaryPrimitives.ReadInt32BigEndian(bytes[4..]),
            [PropertyNames.C] = BinaryPrimitives.ReadInt32BigEndian(bytes[8..]),
            [PropertyNames.D] = BinaryPrimitives.ReadInt32BigEndian(bytes[12..]),
        };
    }

    private UniqueNetId Id(long? player) => player is { } known && _ids.TryGetValue(known, out UniqueNetId? id) ? id : UniqueNetId.Empty;

    // The player's death with who caused it: a raider, themselves included, or an ARC.
    private sealed record JourneyKill(JourneyDeath Death, long? By, JourneyArc? Arc);
}
