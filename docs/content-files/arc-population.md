# ARC population

[All content files](README.md) · [ARC spawners and movement](arc-movement.md) · [ARC awareness](arc-awareness.md) · [ARC combat](arc-combat.md)

`arc-population.json` sets how a raid fills its map with ARCs, and how killed ones come back.

At its start, a raid picks some of the map's [spawners](arc-movement.md#spawners) at random, the way the game's own map
data groups them, and draws what each one spawns from the game's enemy tables. A picked spawner spawns its ARCs once a
player comes near enough. ARCs the server doesn't have yet are left out, never replaced by others.

**Quick changes**

| I want | Change |
| --- | --- |
| No ARCs except those I spawn | `enabled` to `false` |
| Fewer or more ARCs at once | `budget.max` |
| Faster or slower respawns | `airStrike.seconds` and `sneak.seconds` in the profiles |
| ARCs that never come back | `airStrike` and `sneak` to `null` (keep `airStrike` where `firstSpawn` is `airStrike`) |
| Small indoor ARCs that come back | `sneak` in the profile `BP_StaticSpawner_GroundSmall` |

## General

| Field | Meaning |
| --- | --- |
| `enabled` | `false`: a raid only has the ARCs its operator spawns. |
| `keepEscorts` | When a group has ARCs the server doesn't have yet: `true` spawns the others anyway, `false` skips the whole group. |

## Budget

Each living ARC takes its cost, set by the game, of the raid's budget. A Wasp, a Hornet, a Firefly or a Snitch costs
16, a Pop 12, a Rocketeer, a Vaporizer or a Turbine 25, a Shredder 16, a Surveyor 19, a Comet 13, a Fireball 12, a Reclaimer 10, a Tick 8, a Turret or a
Sentinel 6. The shipped budget is the official game's, so a raid that uses all of it is normal: when many kinds share
it, there are fewer of each. An ARC that doesn't fit waits until others die. Raise `max` for more ARCs at once.

| Field | Meaning |
| --- | --- |
| `max` | The budget. |
| `mapFactors` | What a map multiplies `max` by, by its name; a map that isn't there keeps `max`. Pendola Pass (`FrozenTrail_01_P`) has 1.08, as in the official game. |
| `afterLateJoins` | Added to it once nobody can join the raid any more. |
| `tightShare` | Share of the budget in use from which groups come at half their size. |
| `spawnsPerSecond` | Most ARCs spawned each second. |
| `retrySeconds` | How long a spawner waits when its ARCs don't fit. |

## Phases

Some spawners wait for a moment of the raid.

| Field | Meaning |
| --- | --- |
| `lateJoinsCloseSeconds` | Time into the raid from which nobody can join any more. It doesn't change who can join. |
| `delayedWaveSeconds` | Time after that at which the second wave starts. |
| `climaxSecondsBeforeEnd` | Time left, as players see it, at which the last wave starts. |

## Activation

| Field | Meaning |
| --- | --- |
| `spawnersPerTick` | Spawners checked each server tick, in turn. |
| `tooCloseRetrySeconds` | How long a spawner waits when a player is too close to it. |
| `fastPlayerSpeed`, `fastPlayerStretch` | From this speed, a player wakes the spawners ahead from farther away: up to this share farther. |
| `routeSpeed` | How fast a spawner's spawn point moves along its route. |

## Arrival

Groups that come back by an `airStrike` drop in: a smoke trail falls from the sky for each ARC, and the ARC is there once
it hits the ground. Players may see it. ARCs that a Snitch calls arrive the same way, with
[settings of their own](arc-combat.md#calling-others-in). ARCs that come back by a `sneak` have no trail and stay out of sight.

| Field | Meaning |
| --- | --- |
| `seconds` | How long each trail falls. |
| `height` | Height above the ground at which flying ARCs arrive. |
| `spacing` | Distance between the ARCs of a group. Large ones keep more. |

## Profiles

One entry per spawner `class` of the maps' `arc-spawners.json`; Host refuses to start when one is missing. `null` instead of
a profile means the class never spawns.

| Field | Meaning |
| --- | --- |
| `spawnDistance` | A player this close wakes the spawner. |
| `minDistanceToPlayer` | It doesn't spawn while a player is closer than this. |
| `despawnDistance` | With no player this close it stops respawning. ARCs that already live stay. |
| `firstSpawn` | `group`: its ARCs are there at once. `airStrike`: they arrive like a group that comes back. |
| `airStrike` | The whole group comes back after its last ARC died, or `null` for never. |
| `sneak` | Single ARCs come back while others of the group live, or `null` for never. |
| `restockSeconds` | Time after its last ARC died at which it spawns a new group in place, or `null` for never. |

`airStrike`:

| Field | Meaning |
| --- | --- |
| `seconds` | Time from the last death to the first trail. |
| `distance` | How far the place they arrive at is moved away from players. Negative moves it towards them. |
| `memberMinSeconds`, `memberMaxSeconds` | Time between two ARCs of the group. |

`sneak`:

| Field | Meaning |
| --- | --- |
| `seconds` | Time after that ARC's death. |
| `minDistanceToPlayer` | Least distance to any player. |
| `sightDistance` | Players farther than this don't count as seeing the place. |
| `retrySeconds` | How long it waits when every place it tried is in sight. |
