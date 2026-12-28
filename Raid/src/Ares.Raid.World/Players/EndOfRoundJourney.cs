using Ares.Common.Game.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Players;

/// <summary>Snapshot of the player's actual raid journey statistics for the post-round summary.</summary>
/// <param name="Map">Location/map identifier tag for the raid.</param>
/// <param name="DurationSeconds">Elapsed seconds between spawn and round end.</param>
/// <param name="Outcome">Final outcome (<see cref="RaidOutcomes.Extracted"/> or <see cref="RaidOutcomes.Lost"/>).</param>
/// <param name="DistanceMeters">Accumulated distance traveled in meters.</param>
/// <param name="ContainersOpened">Number of containers/objects searched by the player.</param>
/// <param name="PlayerDamagedCount">Number of player damage events (taken or dealt to raiders).</param>
/// <param name="ConstructDamagedCount">Number of damage events dealt to ARCs/constructs.</param>
/// <param name="PlayerKilledCount">Number of kills/knockouts credited to the player (raiders or ARCs).</param>
/// <param name="PlayerRevivedCount">Number of revives performed by the player.</param>
/// <param name="ExtractionPointInteractionCount">Number of extraction point interactions recorded.</param>
/// <param name="ItemLootedCount">Number of looted items or opened containers recorded.</param>
/// <param name="LocationCount">Number of sampled player locations recorded.</param>
/// <param name="FullPlayerListCount">Total players in the raid.</param>
/// <param name="SquadMemberIdsCount">Number of members in the player's squad.</param>
internal sealed record JourneySummarySnapshot(
    string Map,
    double DurationSeconds,
    string Outcome,
    double DistanceMeters,
    int ContainersOpened,
    int PlayerDamagedCount,
    int ConstructDamagedCount,
    int PlayerKilledCount,
    int PlayerRevivedCount,
    int ExtractionPointInteractionCount,
    int ItemLootedCount,
    int LocationCount,
    int FullPlayerListCount,
    int SquadMemberIdsCount);

/// <summary>
/// Tracks a player's live raid counters (locations, distance, damage, kills/knockouts, opened containers, revives,
/// extraction interactions) for the post-round «ПУТЕШЕСТВИЕ» summary.
/// </summary>
public sealed class PlayerJourney
{
    private const double MinSampleDistanceCm = 200.0;
    private const int MaxLocationSamples = 256;

    private readonly Lock _lock = new();
    private Vector3D? _lastPosition;
    private Vector3D? _lastSampledLocation;
    private double _distanceCm;
    private int _locationCount;
    private int _playerDamagedCount;
    private int _constructDamagedCount;
    private int _playerKilledCount;
    private int _playerRevivedCount;
    private int _containersOpened;
    private int _itemLootedCount;
    private int _extractionPointInteractionCount;

    /// <summary>Records the player's current position and accumulates traveled distance.</summary>
    /// <param name="location">World position in Unreal centimeters.</param>
    public void RecordLocation(Vector3D location)
    {
        lock (_lock)
        {
            if (_lastPosition is not { } previous)
            {
                _lastPosition = location;
                _lastSampledLocation = location;
                _locationCount = Math.Max(_locationCount, 1);
                return;
            }

            double dx = location.X - previous.X;
            double dy = location.Y - previous.Y;
            double dz = location.Z - previous.Z;
            double stepCm = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            if (stepCm > 0)
            {
                _distanceCm += stepCm;
                _lastPosition = location;
            }

            if (_lastSampledLocation is { } sampled)
            {
                double sx = location.X - sampled.X;
                double sy = location.Y - sampled.Y;
                double sz = location.Z - sampled.Z;
                if (Math.Sqrt((sx * sx) + (sy * sy) + (sz * sz)) >= MinSampleDistanceCm)
                {
                    _lastSampledLocation = location;
                    if (_locationCount < MaxLocationSamples)
                    {
                        _locationCount++;
                    }
                }
            }
        }
    }

    /// <summary>Records a player damage event (damage taken or dealt to another raider).</summary>
    public void RecordPlayerDamage()
    {
        lock (_lock)
        {
            _playerDamagedCount++;
        }
    }

    /// <summary>Records a damage event dealt to an ARC/construct.</summary>
    public void RecordConstructDamage()
    {
        lock (_lock)
        {
            _constructDamagedCount++;
        }
    }

    /// <summary>Records a kill or knockout credited to this player.</summary>
    public void RecordKill()
    {
        lock (_lock)
        {
            _playerKilledCount++;
        }
    }

    /// <summary>Records a revive performed by this player.</summary>
    public void RecordRevive()
    {
        lock (_lock)
        {
            _playerRevivedCount++;
        }
    }

    /// <summary>Records a container search/open completed by this player.</summary>
    public void RecordContainerOpened()
    {
        lock (_lock)
        {
            _containersOpened++;
        }
    }

    /// <summary>Records an item looted by this player.</summary>
    public void RecordItemLooted()
    {
        lock (_lock)
        {
            _itemLootedCount++;
        }
    }

    /// <summary>Records an extraction point interaction or departure.</summary>
    public void RecordExtractionInteraction()
    {
        lock (_lock)
        {
            _extractionPointInteractionCount++;
        }
    }

    internal JourneySummarySnapshot BuildSnapshot(
        string map,
        double durationSeconds,
        string outcome,
        int fullPlayerListCount,
        int squadMemberIdsCount,
        int endItemsCount)
    {
        lock (_lock)
        {
            int locations = Math.Max(1, _locationCount);
            int itemsLooted = Math.Max(_itemLootedCount, Math.Max(_containersOpened, endItemsCount));
            int extractionInteractions = outcome == RaidOutcomes.Extracted
                ? Math.Max(1, _extractionPointInteractionCount)
                : _extractionPointInteractionCount;
            return new JourneySummarySnapshot(
                Map: map,
                DurationSeconds: Math.Max(0.0, durationSeconds),
                Outcome: outcome,
                DistanceMeters: _distanceCm / 100.0,
                ContainersOpened: _containersOpened,
                PlayerDamagedCount: _playerDamagedCount,
                ConstructDamagedCount: _constructDamagedCount,
                PlayerKilledCount: _playerKilledCount,
                PlayerRevivedCount: _playerRevivedCount,
                ExtractionPointInteractionCount: extractionInteractions,
                ItemLootedCount: itemsLooted,
                LocationCount: locations,
                FullPlayerListCount: Math.Max(1, fullPlayerListCount),
                SquadMemberIdsCount: Math.Max(1, squadMemberIdsCount));
        }
    }
}

/// <summary>
/// Builds the <c>FEndOfRoundJourneySummary</c> payload for <c>ReceiveEndOfRoundJourneySummary</c> from a player's
/// actual raid counters.
/// </summary>
internal static class EndOfRoundJourney
{
    /// <summary>Builds a typed snapshot of the player's journey stats.</summary>
    public static JourneySummarySnapshot Snapshot(IPlayerChannelsContext player, bool won)
    {
        RaidPlayer member = player.Member;
        RaidWorld raid = player.Raid;

        member.Journey.RecordLocation(member.Motion?.Motion.Position ?? member.Spawn.Location);

        string map = string.Empty;
        if (raid.State.Actor(player.Player.Controller).Properties
                .TryGetValue($"{PropertyNames.GameModeInfo}.{PropertyNames.Location}", out object? locationTag)
            && locationTag is not null)
        {
            map = locationTag.ToString() ?? string.Empty;
        }

        double duration = member.End?.Seconds ?? (member.SpawnedAt is { } spawned ? raid.Clock() - spawned : 0.0);
        string outcome = won ? RaidOutcomes.Extracted : (member.End?.Outcome ?? RaidOutcomes.Lost);
        int endItemsCount = member.End?.Items.Count ?? 0;

        return member.Journey.BuildSnapshot(
            map,
            duration,
            outcome,
            raid.Players.Count,
            member.Party.Count,
            endItemsCount);
    }

    /// <summary>Serializes <c>FEndOfRoundJourneySummary</c> for <c>ReceiveEndOfRoundJourneySummary</c>.</summary>
    public static Dictionary<string, object?> ForSummary(IPlayerChannelsContext player, bool won)
    {
        JourneySummarySnapshot snapshot = Snapshot(player, won);
        return new Dictionary<string, object?>
        {
            ["bHadRecording"] = true,
            ["PlayerLocationCount"] = snapshot.LocationCount,
            ["ExtractionInfoCount"] = won ? 1 : 0,
            ["PlayerDamagedCount"] = snapshot.PlayerDamagedCount,
            ["ConstructDamagedCount"] = snapshot.ConstructDamagedCount,
            ["ExtractionPointInteractionCount"] = snapshot.ExtractionPointInteractionCount,
            ["ItemLootedCount"] = snapshot.ItemLootedCount,
            ["PlayerRevivedCount"] = snapshot.PlayerRevivedCount,
            ["PlayerKilledCount"] = snapshot.PlayerKilledCount,
            ["FullPlayerListCount"] = snapshot.FullPlayerListCount,
            ["SquadMemberIdsCount"] = snapshot.SquadMemberIdsCount,
        };
    }
}
