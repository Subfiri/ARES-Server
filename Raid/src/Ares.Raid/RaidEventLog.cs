using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Logging;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Structs.Game.World;

namespace Ares.Raid;

/// <summary>Logs what happens in the raid being served, each event once: its loot when the raid appears, then pickups, hits, deaths and landings.</summary>
/// <param name="log">Event log.</param>
/// <param name="currentRaid">The raid being served, if any.</param>
internal sealed class RaidEventLog(JsonEventLog log, Func<RaidWorld?> currentRaid)
{
    // How many entries of each of the raid's lists are logged.
    private (RaidWorld? World, int Pickups, int LootOpens, int BulletPayloads, int PlayerDamage, int PlayerHealing, int PlayerLife) _raid;
    private int _landingsLogged;
    private int _carryingLogged;

    /// <summary>Logs what happened since the last call.</summary>
    public void Report()
    {
        if (currentRaid() is not { } raid)
        {
            return;
        }

        if (_raid.World != raid)
        {
            _raid = (raid, 0, 0, 0, 0, 0, 0);
            _landingsLogged = 0;
            _carryingLogged = 0;
            LogLootSpawn(raid);
            LogMissingSwitchItems(raid);
        }

        // The machine slept or was paused.
        foreach (string entry in raid.ClockPauses.Events.Take())
        {
            log.Write("raid_clock_pause", entry);
        }

        foreach ((long player, int goals) in raid.QuestGoalsLeftOut.Take())
        {
            log.Write(new JsonObject
            {
                ["level"] = "WARNING",
                ["warning"] = "the player is on more quests than their client can be told of: it shows no progress for some of their goals, which count all the same",
                ["player"] = player,
                ["count"] = goals,
            });
        }

        // The levels the onboarding raid's client was told to load, and whether it finds the objects in them.
        foreach (string entry in raid.LevelCopyEvents.Take())
        {
            log.Write("raid_level_copies", entry);
        }

        // Photos, with what they showed of what quests ask for.
        foreach (string entry in raid.Photos.Take())
        {
            log.Write("raid_photo", entry);
        }

        foreach (string entry in raid.Pickups.Events.Skip(_raid.Pickups))
        {
            log.Write("raid_pickup", entry);
        }

        // Objects raiders carry: where they were placed, who took them, and where they fell.
        foreach (string entry in raid.Carryables.Events.Skip(_carryingLogged))
        {
            log.Write("raid_carry", entry);
        }

        // First openings of containers, with what they held.
        foreach (string entry in raid.LootStates.Events.Skip(_raid.LootOpens))
        {
            log.Write("raid_loot_open", entry);
        }

        // Reported bullet hits, and the raw content of the first bullet proxy calls for checking the format.
        foreach (string entry in raid.BulletHits.Events.Take())
        {
            log.Write("raid_bullet_hit", entry);
        }

        foreach (string entry in raid.BulletHits.RawPayloads.Skip(_raid.BulletPayloads))
        {
            log.Write("raid_bullet_call_hex", entry);
        }

        // Where the rounds of launchers ended.
        foreach (string entry in raid.Rounds.Events.Take())
        {
            log.Write("raid_launcher_round", entry);
        }

        // Where the missiles of throwables ended.
        foreach (string entry in raid.ThrownMissiles.Events.Take())
        {
            log.Write("raid_thrown_missile", entry);
        }

        // ARC damage, broken parts and deaths.
        foreach (ArcDamageLogEntry entry in raid.Arcs.DamageEvents.Take())
        {
            log.Write(entry.Name, entry.Entry);
        }

        // ARC alertness and target changes, with their causes.
        foreach (ArcAlertnessLogEntry entry in raid.Arcs.AlertnessEvents.Take())
        {
            log.Write(WorldArcs.AlertnessEventName, entry.ToJson());
        }

        // ARC fire patterns, once their firing ends.
        foreach (ArcShotLogEntry entry in raid.Arcs.ShotEvents.Take())
        {
            log.Write(WorldArcs.ShotEventName, entry.ToJson());
        }

        // Damage to players, from ARCs and operators.
        foreach (string entry in raid.PlayerDamage.Events.Skip(_raid.PlayerDamage))
        {
            log.Write(PlayerDamageLog.EventName, entry);
        }

        // Healing item uses and the ends of heals and repairs over time.
        foreach (string entry in raid.HealingLog.Events.Skip(_raid.PlayerHealing))
        {
            log.Write(PlayerHealingLog.EventName, entry);
        }

        // Life steps: going down, the death and its exit, with world and wall-clock times.
        foreach (string entry in raid.LifeLog.Events.Skip(_raid.PlayerLife))
        {
            log.Write(PlayerLifeLog.EventName, entry);
        }

        // The big landings of the last minutes and the lights in the sky, as each starts.
        foreach (DistantEvent entry in raid.Landings.Events.Skip(_landingsLogged))
        {
            log.Write(entry.Name, entry.Text);
        }

        _landingsLogged = raid.Landings.Events.Count;
        _carryingLogged = raid.Carryables.Events.Count;
        _raid = (raid, raid.Pickups.Events.Count, raid.LootStates.Events.Count, raid.BulletHits.RawPayloads.Count, raid.PlayerDamage.Events.Count,
            raid.HealingLog.Events.Count, raid.LifeLog.Events.Count);
    }

    // Tells the operator when their loot settings leave a map condition's gate shut.
    private void LogMissingSwitchItems(RaidWorld raid)
    {
        IReadOnlyList<string> missing = raid.MissingSwitchItems();
        if (missing.Count == 0)
        {
            return;
        }

        log.Write(new JsonObject
        {
            ["level"] = "WARNING",
            ["warning"] = "the gate of this raid cannot be opened with what the raid holds: no container has the items its consoles ask for. "
                + $"Check the chances in {AresContent.LootSpawnFile}, the type pools in {AresContent.LootContentsFile} and your {AresContent.LootRulesFile}",
            ["missing_items"] = new JsonArray([.. missing.Select(item => (JsonNode)item)]),
        });
    }

    private void LogLootSpawn(RaidWorld raid)
    {
        LootSpawnCounts loot = raid.Loot.Counts;
        log.Write(new JsonObject
        {
            ["raid_loot"] = new JsonObject
            {
                ["sockets"] = loot.Sockets,
                ["spawned"] = loot.Spawned,
                ["classes"] = loot.Classes,
                ["skipped_inactive_layer"] = loot.InactiveLayer,
                ["skipped_no_container_type"] = loot.NoContainerType,
                ["skipped_unsupported_class"] = loot.Unsupported,
                ["skipped_facing_prop"] = loot.Facing,
                ["skipped_by_roll"] = loot.SkippedByRoll,
                ["skipped_by_group_cap"] = loot.SkippedByGroupCap,
                ["skipped_by_limiter"] = loot.SkippedByLimiter,
                ["spawned_by_loot_value"] = new JsonObject
                {
                    ["untiered"] = loot.SpawnedByLootValue[PointOfInterestLootValue.Unknown],
                    ["low"] = loot.SpawnedByLootValue[PointOfInterestLootValue.Low],
                    ["medium"] = loot.SpawnedByLootValue[PointOfInterestLootValue.Medium],
                    ["high"] = loot.SpawnedByLootValue[PointOfInterestLootValue.High],
                },
                ["area_loot_values"] = new JsonArray([.. raid.AreaLootValues.Areas.Select(area => new JsonObject
                {
                    ["area"] = area.Name ?? area.Actor,
                    ["loot_value"] = area.LootValue.ToString(),
                })]),
                ["spawners"] = new JsonObject
                {
                    ["spawners"] = loot.Spawners.Spawners,
                    ["run"] = loot.Spawners.Run,
                    ["spawned"] = loot.Spawners.Spawned,
                    ["skipped_group_not_picked"] = loot.Spawners.NotPicked,
                    ["skipped_inactive_layer"] = loot.Spawners.InactiveLayer,
                    ["skipped_class_disabled"] = loot.Spawners.ClassDisabled,
                    ["skipped_class_unsupported"] = loot.Spawners.ClassUnsupported,
                    ["skipped_no_place"] = loot.Spawners.WithoutPlace,
                },
                ["placed"] = Placed(loot.Placed),
                ["seed"] = raid.Loot.Seed,
                ["free_standing"] = FreeStanding(raid.Loot.FreeStanding),
                ["placeholder_classes"] = Placeholders(raid.Loot.Placeholders),
                ["loose"] = Loose(raid.LooseLoot.Counts),
            },
        });
    }

    private static JsonArray FreeStanding(IReadOnlyList<FreeStandingContainer> containers)
    {
        JsonArray entries = [];
        foreach (FreeStandingContainer container in containers)
        {
            entries.Add(new JsonObject
            {
                ["class"] = container.Class,
                ["area"] = container.Area,
                ["parent_area"] = container.ParentArea,
                ["location"] = new JsonArray(Math.Round(container.Location.X), Math.Round(container.Location.Y), Math.Round(container.Location.Z)),
            });
        }

        return entries;
    }

    private static JsonObject Placeholders(IReadOnlyDictionary<string, int> classes)
    {
        JsonObject entries = [];
        foreach ((string name, int count) in classes)
        {
            entries[name] = count;
        }

        return entries;
    }

    private static JsonObject Loose(LooseLootCounts counts) => new()
    {
        ["sockets"] = counts.Sockets,
        ["spawned"] = counts.Spawned,
        ["grounded"] = counts.Grounded,
        ["skipped_inactive_layer"] = counts.InactiveLayer,
        ["skipped_nothing_to_hold"] = counts.NothingToHold,
        ["skipped_by_roll"] = counts.SkippedByRoll,
        ["skipped_by_limiter"] = counts.SkippedByLimiter,
        ["decided_by_rule"] = counts.DecidedByRule,
        ["spawned_by_loot_value"] = new JsonObject
        {
            ["untiered"] = counts.SpawnedByLootValue[PointOfInterestLootValue.Unknown],
            ["low"] = counts.SpawnedByLootValue[PointOfInterestLootValue.Low],
            ["medium"] = counts.SpawnedByLootValue[PointOfInterestLootValue.Medium],
            ["high"] = counts.SpawnedByLootValue[PointOfInterestLootValue.High],
        },
    };

    private static JsonObject Placed(LootPlacedCounts counts) => new()
    {
        ["containers"] = counts.Containers,
        ["spawned"] = counts.Spawned,
        ["skipped_inactive_layer"] = counts.InactiveLayer,
        ["skipped_unsupported_class"] = counts.Unsupported,
        ["skipped_no_container_type"] = counts.NoContainerType,
        ["skipped_by_roll"] = counts.SkippedByRoll,
    };
}
