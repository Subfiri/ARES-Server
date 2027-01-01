using System.Collections.ObjectModel;
using System.Net;
using System.Text.Json.Nodes;
using Ares.Common.Logging;
using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;

namespace Ares.Raid;

/// <summary>
/// Logs how the server and its connections do: each player's phase changes and the first jumps of their character at once, and
/// every few seconds a summary of the traffic, the time the loop took and what every player's client was sent.
/// </summary>
/// <param name="log">Event log.</param>
/// <param name="connections">The connection layer.</param>
/// <param name="clock">Monotonic clock in seconds.</param>
/// <param name="currentRaid">The raid being served, if any.</param>
/// <param name="profile">The section times the connection layer and the world add; the summary reports and clears them.</param>
internal sealed class TrafficLog(JsonEventLog log, RaidConnections connections, Func<double> clock, Func<RaidWorld?> currentRaid, LoopProfile? profile)
{
    private const double SummaryInterval = 5.0;

    private readonly Dictionary<ConnectionEvent, int> _counts = [];
    private readonly Dictionary<IPEndPoint, DeliveryPhase> _phases = [];
    private readonly HashSet<UnreliableContent> _notSent = [];
    private double _summaryAt = clock() + SummaryInterval;
    private (long Allocated, int Gen0, int Gen1, int Gen2) _gc = Collections();

    /// <summary>The time the loop spent on received datagrams.</summary>
    public LoopTimes Receive { get; } = new();

    /// <summary>The time the loop spent on sending what is due.</summary>
    public LoopTimes Service { get; } = new();

    /// <summary>The time the loop spent on operator commands.</summary>
    public LoopTimes Admin { get; } = new();

    /// <summary>Counts what became of a datagram or a connection.</summary>
    /// <param name="connection">What happened.</param>
    public void Count(ConnectionEvent connection) => _counts[connection] = _counts.GetValueOrDefault(connection) + 1;

    /// <summary>Logs the players' phase changes and the jumps of their characters, and the traffic summary once it is due.</summary>
    public void Report()
    {
        ReportPlayers();
        ReportTraffic();
    }

    private void ReportPlayers()
    {
        // Runs on every loop pass: the connection list is built once.
        IReadOnlyList<(IPEndPoint Peer, IPlayerChannels? Player)> current = connections.Players;
        foreach ((IPEndPoint peer, IPlayerChannels? player) in current)
        {
            if (player is not PlayerChannels channels)
            {
                continue;
            }

            if (_phases.GetValueOrDefault(peer) != channels.Phase)
            {
                _phases[peer] = channels.Phase;
                log.Write("player_phase", channels.Phase.ToString());
            }

            foreach (string jump in channels.TakeDescribedPositionJumps())
            {
                log.Write("position_jump", jump);
            }

            foreach (string ground in channels.TakeDescribedGround())
            {
                log.Write("moving_ground", ground);
            }

            foreach (string level in channels.TakeUnknownLevels())
            {
                log.Write("unknown_level", level);
            }
        }

        foreach (IPEndPoint gone in _phases.Keys.Where(peer => current.All(entry => !entry.Peer.Equals(peer))).ToArray())
        {
            _phases.Remove(gone);
        }
    }

    private void ReportTraffic()
    {
        double now = clock();
        if (now < _summaryAt)
        {
            return;
        }

        _summaryAt = now + SummaryInterval;
        if (_counts.Count == 0)
        {
            return;
        }

        JsonObject events = [];
        foreach ((ConnectionEvent kind, int count) in _counts.OrderBy(entry => entry.Key))
        {
            events[kind.ToString()] = count;
        }

        JsonArray players = [];
        foreach ((IPEndPoint peer, IPlayerChannels? player) in connections.Players)
        {
            if (player is not PlayerChannels channels)
            {
                continue;
            }

            JsonObject traffic = PlayerTraffic(channels);
            if (connections.TakeDeliveryTimings(peer) is { } delivery)
            {
                traffic["delivery"] = Delivery(delivery);
            }

            players.Add(traffic);
        }

        JsonObject loop = new() { ["receive"] = Receive.Take(), ["service"] = Service.Take(), ["admin"] = Admin.Take() };
        JsonObject summary = new() { ["raid_traffic"] = events, ["connections"] = connections.Count, ["players"] = players, ["loop_ms"] = loop };
        if (profile is not null)
        {
            summary["sections_ms"] = Sections(profile.Take());
        }

        summary["gc"] = GarbageCollection();
        if (currentRaid() is { } raid)
        {
            WorldArcs arcs = raid.Arcs;
            summary["arcs"] = new JsonObject
            {
                ["alive"] = arcs.All.Count(arc => !arc.Destroyed),
                ["engaged"] = arcs.All.Count(arc => !arc.Destroyed && arcs.EngagedFlight(arc) is not null),
            };
        }

        log.Write(summary);
        _counts.Clear();
    }

    /// <summary>One player's delivery in the summary; what could not be sent for the first time also gets a line of its own.</summary>
    /// <param name="delivery">The delivery since the last summary.</param>
    /// <returns>The summary's part.</returns>
    internal JsonObject Delivery(DeliveryTimings delivery)
    {
        ReportNotSent(delivery);
        return DeliveryTraffic(delivery);
    }

    // What could not be sent to a player for the first time: one line for each kind, then the summaries count it.
    private void ReportNotSent(DeliveryTimings delivery)
    {
        foreach ((UnreliableContent content, int count) in delivery.Dropped ?? ReadOnlyDictionary<UnreliableContent, int>.Empty)
        {
            if (_notSent.Add(content))
            {
                log.Write("unreliable_not_sent", FormattableString.Invariant(
                    $"{content}: {count} not sent to a player ({delivery.Oversized.Count} updates too large, {delivery.CrowdedOut} with too many others waiting)"));
            }
        }
    }

    // Each timed section over the interval, busiest first: runs, total, average and worst in milliseconds, and runs longer
    // than one 30 Hz frame.
    private static JsonObject Sections(IReadOnlyList<LoopSection> sections)
    {
        JsonObject result = [];
        foreach (LoopSection section in sections)
        {
            result[section.Name] = new JsonObject
            {
                ["runs"] = section.Runs,
                ["total"] = Math.Round(section.TotalSeconds * 1000, 1),
                ["average"] = Math.Round(section.TotalSeconds * 1000 / section.Runs, 3),
                ["max"] = Math.Round(section.MaxSeconds * 1000, 3),
                ["slow"] = section.Slow,
            };
        }

        return result;
    }

    // Managed memory allocated and collections of each generation since the last summary.
    private JsonObject GarbageCollection()
    {
        (long Allocated, int Gen0, int Gen1, int Gen2) now = Collections();
        JsonObject result = new()
        {
            ["allocated_mb"] = Math.Round((now.Allocated - _gc.Allocated) / (1024.0 * 1024.0), 1),
            ["gen0"] = now.Gen0 - _gc.Gen0,
            ["gen1"] = now.Gen1 - _gc.Gen1,
            ["gen2"] = now.Gen2 - _gc.Gen2,
        };
        _gc = now;
        return result;
    }

    private static (long Allocated, int Gen0, int Gen1, int Gen2) Collections() =>
        (GC.GetTotalAllocatedBytes(), GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));

    // Reliable delivery over the interval, in milliseconds: queued to acknowledged (average, worst and the worst one's
    // channel), queued to first sent, most sends of one bunch, what still waits, and the bunches too large for one packet:
    // reliable and unreliable ones were split. Unreliable ones that are larger than the engine allows (oversized) were not
    // sent, nor were those with too many others waiting; "not_sent" counts both by what they carried.
    private static JsonObject DeliveryTraffic(DeliveryTimings delivery) => new()
    {
        ["split"] = delivery.Splits.Count,
        ["largest_split_bits"] = delivery.Splits.LargestBits,
        ["largest_split_channel"] = delivery.Splits.LargestChannel,
        ["split_unreliable"] = delivery.UnreliableSplits.Count,
        ["largest_split_unreliable_bits"] = delivery.UnreliableSplits.LargestBits,
        ["largest_split_unreliable_channel"] = delivery.UnreliableSplits.LargestChannel,
        ["oversized"] = delivery.Oversized.Count,
        ["largest_oversized_bits"] = delivery.Oversized.LargestBits,
        ["largest_oversized_channel"] = delivery.Oversized.LargestChannel,
        ["crowded_out"] = delivery.CrowdedOut,
        ["not_sent"] = delivery.Dropped is { } dropped ? new JsonObject(dropped.Select(entry => KeyValuePair.Create(entry.Key.ToString(), (JsonNode?)entry.Value))) : null,
        ["delivered"] = delivery.Delivered,
        ["average_ms"] = Milliseconds(delivery.AverageSeconds),
        ["max_ms"] = Milliseconds(delivery.MaxSeconds),
        ["max_channel"] = delivery.MaxChannel,
        ["max_send_wait_ms"] = Milliseconds(delivery.MaxSendWaitSeconds),
        ["max_attempts"] = delivery.MaxAttempts,
        ["backlog"] = delivery.Backlog,
        ["oldest_pending_ms"] = Milliseconds(delivery.OldestPendingSeconds),
    };

    private static long Milliseconds(double seconds) => (long)Math.Round(seconds * 1000);

    private static JsonObject ReseedKinds(PositionReseedCounts counts) => new()
    {
        ["air"] = counts.Air,
        ["slope"] = counts.Slope,
        ["height"] = counts.Height,
        ["held_back"] = counts.HeldBack,
        ["sideways"] = counts.Sideways,
    };

    // The latest tick the simulation was off on: which way, what the player pressed, and how fast the simulation and the
    // client's character went.
    private static JsonObject ReseedDetail(PositionReseed reseed) => new()
    {
        ["kind"] = reseed.Kind.ToString(),
        ["off"] = new JsonArray(Math.Round(reseed.Error.X, 1), Math.Round(reseed.Error.Y, 1), Math.Round(reseed.Error.Z, 1)),
        ["input"] = new JsonArray((int)reseed.Input.Forward, (int)reseed.Input.Right),
        ["buttons"] = $"0x{(int)reseed.Input.Buttons:x}",
        ["yaw_degrees"] = Math.Round(reseed.Yaw * 180 / Math.PI, 1),
        ["speed"] = Math.Round(reseed.Speed),
        ["reported_speed"] = reseed.ReportedSpeed is { } reported ? Math.Round(reported) : null,
        ["slope_degrees"] = Math.Round(reseed.SlopeDegrees, 1),
    };

    private static JsonObject PlayerTraffic(PlayerChannels channels)
    {
        JsonObject calls = [];
        foreach ((string name, int count) in channels.IgnoredCalls.OrderByDescending(entry => entry.Value).Take(8))
        {
            calls[name] = count;
        }

        return new JsonObject
        {
            ["phase"] = channels.Phase.ToString(),
            ["input_frame"] = channels.InputFrame,
            ["input_position"] = channels.InputPosition is { } position
                ? new JsonArray(Math.Round(position.X), Math.Round(position.Y), Math.Round(position.Z))
                : null,
            ["input_yaw_degrees"] = channels.InputYaw is { } yaw ? Math.Round(yaw * 180 / Math.PI, 1) : null,
            ["input_decode_failures"] = channels.InputDecodeFailures,
            ["input_decode_error"] = channels.LastInputDecodeError,
            ["input_ahead_of_clock"] = channels.InputAhead,
            ["input_equip_target"] = channels.LatestWeaponInput?.EquipTarget,
            ["input_equip_change"] = channels.LatestWeaponInput?.EquipChange,
            ["input_weapon_flags"] = channels.LatestWeaponInput is { } weapon ? $"0x{weapon.Flags:x}" : null,
            ["blackboard_frames"] = channels.BlackboardFrames,
            ["simulated_speed"] = channels.SimulatedCharacter is { } character
                ? Math.Round(Math.Sqrt((character.Velocity.X * character.Velocity.X) + (character.Velocity.Y * character.Velocity.Y)))
                : null,
            ["simulated_stance"] = channels.SimulatedCharacter?.Stance.ToString(),
            ["simulated_locomotion"] = channels.SimulatedCharacter?.Locomotion.ToString(),
            ["simulated_flashlight"] = channels.SimulatedCharacter?.Flashlight,
            ["shoulder_swap_requests"] = channels.ShoulderSwapRequests,
            ["simulated_shoulder_swap"] = channels.SimulatedCharacter?.ShoulderSwapped,
            ["simulated_missing_frames"] = channels.MissingInputFrames,
            ["simulated_airborne"] = channels.SimulatedCharacter?.Body?.Airborne,
            ["position_reseeds"] = channels.PositionReseeds,
            ["position_reseed_worst"] = Math.Round(channels.WorstPositionReseed, 1),
            ["position_reseed_last"] = channels.LastPositionReseed is { } reseed
                ? new JsonArray(reseed.Frame, Math.Round(reseed.Distance, 1), reseed.Airborne ? "air" : "ground")
                : null,
            ["position_reseed_kinds"] = ReseedKinds(channels.PositionReseedCounts),
            ["position_reseed_detail"] = channels.LastPositionReseed is { } latest ? ReseedDetail(latest) : null,
            ["moves_over_limit"] = channels.MovesOverLimit,
            ["position_jumps"] = channels.PositionJumps,
            ["door_presses"] = channels.DoorPresses,
            ["doors_held_open"] = channels.DoorsHeldOpen,
            ["ignored_door_requests"] = channels.IgnoredDoorRequests,
            ["door_breaches"] = channels.DoorBreaches,
            ["cancelled_breaches"] = channels.CancelledBreaches,
            ["breach_requests"] = string.Join(' ', channels.BreachRequests.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}x{entry.Value}")),
            ["door_unlocks"] = channels.DoorUnlocks,
            ["missing_door_keys"] = channels.MissingDoorKeys,
            ["unlock_requests"] = string.Join(' ', channels.UnlockRequests.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}x{entry.Value}")),
            ["inventory_moves"] = channels.InventoryMoves,
            ["shots_fired"] = channels.ShotsFired,
            ["bullet_hits"] = new JsonObject
            {
                ["arc"] = channels.BulletHitCounts.Arc,
                ["player"] = channels.BulletHitCounts.Player,
                ["world"] = channels.BulletHitCounts.World,
                ["unresolved"] = channels.BulletHitCounts.Unresolved,
                ["undecoded"] = channels.BulletHitCounts.Undecoded,
            },
            ["reloads_completed"] = channels.ReloadsCompleted,
            ["reload_log"] = string.Join(", ", channels.ReloadLog),
            ["quick_item_requests"] = channels.QuickItemRequests,
            ["hook_throws"] = channels.HookThrows,
            ["quick_item_frame_holds"] = channels.QuickItemHolds,
            ["quick_item_last_hold"] = channels.LastQuickItemHold is { } hold ? new JsonArray(hold.From, hold.To) : null,
            ["rejected_inventory_requests"] = channels.RejectedInventoryRequests,
            ["rejected_inventory_log"] = string.Join(", ", channels.RejectedInventoryLog),
            ["undecoded_pings"] = new JsonArray([.. channels.UndecodedPings]),
            ["emote_activations"] = channels.EmoteActivations,
            ["rejected_emote_calls"] = channels.RejectedEmoteCalls,
            ["ladders_ready"] = channels.LaddersReady,
            ["ladders_in_progress"] = channels.LaddersInProgress,
            ["ziplines_ready"] = channels.ZiplinesReady,
            ["zipline_attaches"] = channels.ZiplineAttaches,
            ["zipline_launchers"] = channels.ZiplineLaunchers,
            ["bridges"] = channels.Bridges,
            ["lifts"] = channels.Lifts,
            ["frigate_cores"] = channels.FrigateCores,
            ["frigate_weak_points"] = channels.FrigateWeakPoints,
            ["roof_raider"] = channels.RoofRaider,
            ["loot_ready"] = channels.LootReady,
            ["loot_waiting"] = channels.LootWaiting,
            ["loot_failed"] = channels.LootFailed,
            ["loot_failures"] = string.Join(' ', channels.LootFailures),
            ["loot_channels"] = channels.LootChannelsInUse,
            ["loot_channel_opens"] = channels.LootChannelOpens,
            ["loot_requests"] = string.Join(' ', channels.LootRequests),
            ["items_dropped"] = channels.ItemsDropped,
            ["pickups_taken"] = channels.PickupsTaken,
            ["pickups_ready"] = channels.PickupsReady,
            ["pickup_channels"] = channels.PickupChannelsInUse,
            ["pickup_requests"] = string.Join(' ', channels.PickupRequests),
            ["arcs_ready"] = channels.ArcsReady,
            ["arc_channels"] = channels.ArcChannelsInUse,
            ["arc_frames"] = $"{channels.ArcFrames.Sent} sent, {channels.ArcFrames.Confirmed} confirmed",
            ["arc_failures"] = string.Join(' ', channels.ArcFailures),
            ["arc_damage"] = new JsonObject
            {
                ["hits"] = channels.ArcDamage.Hits,
                ["collisions"] = channels.ArcDamage.Collisions,
                ["parts_destroyed"] = channels.ArcDamage.PartsDestroyed,
                ["deaths"] = channels.ArcDamage.Deaths,
            },
            ["extraction_points_ready"] = channels.ExtractionPointsReady,
            ["extraction_point_states"] = channels.ExtractionPointStates,
            ["extraction_calls"] = channels.ExtractionCalls,
            ["extraction_point_changes"] = string.Join(", ", channels.ExtractionPointChanges),
            ["descents"] = channels.Descents,
            ["cancelled_descents"] = channels.CancelledDescents,
            ["completed_descents"] = channels.CompletedDescents,
            ["extraction_departures"] = channels.ExtractionDepartures,
            ["departure"] = channels.Departure,
            ["extraction_requests"] = string.Join(", ", channels.ExtractionRequests),
            ["hatches_ready"] = channels.HatchesReady,
            ["hatch_states"] = channels.HatchStates,
            ["hatch_unlocks"] = channels.HatchUnlocks,
            ["missing_hatch_keys"] = channels.MissingHatchKeys,
            ["hatch_exits"] = channels.HatchExits,
            ["probes_ready"] = channels.ProbesReady,
            ["probe_states"] = channels.ProbeStates,
            ["probe_use"] = channels.ProbeUse,
            ["bunker"] = channels.Bunker,
            ["power_circuits"] = channels.Circuits,
            ["power_generators"] = channels.Generators,
            ["harvester_lockers"] = channels.Lockers,
            ["harvester_core"] = channels.HarvesterCore,
            ["landed_extractors"] = channels.Extractors,
            ["beacon_panels"] = channels.BeaconPanels,
            ["beacon_drops"] = channels.BeaconDrops,
            ["beacon_debris"] = channels.BeaconDebris,
            ["tower_boxes"] = channels.TowerBoxes,
            ["husks"] = channels.Husks,
            ["crashed_arcs"] = channels.CrashedArcs,
            ["landed_probes"] = channels.LandedProbes,
            ["frigate_containers"] = channels.FrigateContainers,
            ["buried_loot"] = channels.BuriedLoot,
            ["supply_depots"] = channels.SupplyDepots,
            ["bird_flocks"] = channels.BirdFlocks,
            ["flash_freezes"] = channels.FlashFreezes,
            ["ice_walls"] = channels.IceBlockers,
            ["quest_objects"] = channels.QuestObjects,
            ["quest_goals"] = channels.QuestGoals,
            ["unknown_interaction_requests"] = string.Join(", ", channels.UnknownInteractionRequests),
            ["refused_interaction_requests"] = string.Join(", ", channels.RefusedInteractionRequests),
            ["knockouts"] = channels.Knockouts,
            ["interrupted_knockouts"] = channels.InterruptedKnockouts,
            ["refused_downed_interactions"] = channels.RefusedDownedInteractions,
            ["grab_removals"] = channels.GrabRemovals,
            ["interrupted_grab_removals"] = channels.InterruptedGrabRemovals,
            ["unhandled_calls"] = calls,
        };
    }
}
