# ARC awareness

[All content files](README.md) · [ARC movement](arc-movement.md) · [ARC combat](arc-combat.md)

`awareness` in an ARC's file (such as `arcs/wasp.json`) sets how it notices players. Every ARC has it.

## How it works

An ARC keeps an **awareness** from 0 to 255 for each player. Seeing a player fills it, noises bump it, and it drains when
the ARC senses nothing new.

| State | When |
| --- | --- |
| Idle | It's aware of nobody. |
| Alert | Awareness of someone reaches `alertAwareness`, or it hears something loud in the world. |
| Combat | Awareness of someone reaches 255, that player's bullet hits it, or it sees them very close. |

Noise alone never starts combat with the shipped values. ARCs ignore dead players, and [downed ones](#downed-players) outside
Ceasefire.

**To make ARCs easier to sneak past:** lower `sight.gains[].perSecond`, `hearing.ranges` or `hearing.bump`, or raise
`alertness.decayPerSecond`.

An idle ARC that no player is near sleeps: it stays where it is and neither looks nor listens for steps. It wakes up when
a player comes near, someone shoots it or an ARC of its group calls it. One that walks or rolls stops first. A Queen and a
Matriarch never sleep.

Most ARCs only sleep where nobody can see them. `dormantDistance` in `awareness` sets a shorter distance in centimetres,
and players can see an ARC that sleeps beyond it: the shipped Ticks sleep from 30 m, Comets and Shredders from 80 m,
Surveyors and Skulkers from 200 m. Keep it above `sightRange` and the distances in `sight.gains`: beyond
`dormantDistance`, an idle ARC sees nobody, whatever its sight says.

## Sight cone

| Field | Meaning |
| --- | --- |
| `sightRange` | Length of the cone players see. Only the drawing: `sight.gains` sets how far it really sees. |
| `combatSightRange` | Optional: the cone's length in combat. Left out, it stays `sightRange`. |
| `sightHalfAngles` | Half the cone's width when `idle`, `alert` and in `combat`. |

## Sight

Each look adds awareness: the distance gain × how centred the player is × how visible they are × how little foliage hides
them. Walls and other solid objects block sight completely.

| Field in `sight` | Meaning |
| --- | --- |
| `interval` | Time between looks. |
| `gains` | Awareness per second by distance. The first entry whose `within` reaches the player counts. |
| `frontHalfAngle` | Within this angle of its heading it sees fully. |
| `peripheralFactor` | Share of the gain between that angle and the edge of the cone. |
| `concealmentLength` | This much foliage on the sight line hides a player completely. Less hides in proportion. |
| `targetHeights` | Height above the feet it looks at: `standing`, or `crouched` (sliding too). |
| `instantIdentifyRadius` | Seeing a player this close starts combat at once. 0 turns it off. |
| `trackRange` | How far an alert or fighting ARC can keep sight of its target. |

`sight.visibility` makes moving players easier to see:

| Field | Meaning |
| --- | --- |
| `still`, `moving` | Visibility at rest and at full speed. |
| `stillSpeed` | Up to this speed, a player counts as still. |
| `speedRange` | How much faster than that counts as full speed. |
| `crouchedStill`, `crouchedMoving` | Multipliers while crouching or sliding. |
| `spawnRampSeconds` | A freshly spawned player fades in over this time. |

## Hearing

| Field in `hearing` | Meaning |
| --- | --- |
| `ranges` | How far each noise carries: `crouchWalk`, `walk`, `run`, `sprint`, `slide`, `landing`, `gunshot`. `gunshot` is for a gun of ordinary loudness. Louder guns carry farther, silenced ones less far. Throwables that go off and the calls of a Lure Grenade are measured against it too. |
| `stepInterval` | Time between a moving player's steps. |
| `bump` | Awareness each noise adds. |
| `maxAwareness` | Noise can't raise awareness past this. Keep it below 255, or noise alone can start combat. |
| `nearMissRadius` | A bullet passing this close is heard, however far the shooter is. |
| `gunshotTargetRange` | A shot from within this distance reveals the shooter. From farther, the ARC only looks that way. |
| `shotAwareness` | Such a shot raises awareness to at least this. |
| `investigateRange` | It flies over to check noises within this distance. 0 for never. |

`hearing.worldNoises` sets how far loud world events carry (0 for never). The ARC becomes alert and searches around them:

| Field | Event |
| --- | --- |
| `elevatorCall` | An extraction elevator, metro or airshaft, from its call until players can enter. |
| `elevatorDeparture` | One of them closing to leave. |
| `doorBreach` | A player breaching a door. |

## Staying alert and picking a target

| Field in `alertness` | Meaning |
| --- | --- |
| `alertAwareness` | Awareness at which it becomes alert. |
| `holdSeconds` | How long awareness holds after the last thing it sensed. |
| `decayPerSecond` | How fast it then drains. Combat ends when it starts draining. |
| `targetClearSeconds` | It forgets its target this long after going idle. |
| `targetInterval` | Time between choosing a target. |
| `targetStickiness` | How much it prefers its current target. 1 is no preference. |

It targets the nearest player it has identified, or else the one it's most aware of.

A Lure Grenade within 50 metres comes before any player while it sees the lure. While it doesn't, a player it saw or was hit by
in the last three seconds comes first. Reach, calls and health of a lure can't be changed.

## Downed players

When its target goes down, an ARC stops fighting at once. It stays alert for about 40 seconds, then goes idle, and doesn't
notice them again while they are down. Anyone else it notices takes over as its target.

In a PvE raid, which of the shipped conditions only Ceasefire is, ARCs keep fighting a downed player who crawls, and their shots
hurt them. Lying still for some seconds ends that. An ARC prefers players who are up.

`downed` in `alertness` is optional. Left out, these values count:

| Field in `downed` | Meaning | Value |
| --- | --- | --- |
| `holdSeconds` | How long awareness of a downed player holds. | 20 |
| `decayPerSecond` | How fast it then drains. | 13 |
| `speedSeconds` | How long a time their crawling speed is averaged over in a PvE raid. Lower makes lying still work sooner. This one is a guess. | 2 |

## Warning other ARCs

**`groupShare`**: an alert ARC tells the other ARCs of its own spawner.

| Field | Meaning |
| --- | --- |
| `interval` | Time between messages. |
| `range` | How far they reach. 0 for none. |
| `fillPerSecond` | How fast the others' awareness rises toward its own. |
| `maxAge` | Older news is ignored. |

**`distress`**: when a player shoots an ARC, any other ARC nearby comes to help, even without seeing it.

| Field | Meaning |
| --- | --- |
| `range` | How far help comes from. 0 for none. |
| `awareness` | Awareness of the shooter rises to at least this. |

## Bushes and tree canopies

`visibility-blockers.json` sets the size of the foliage that hides players. The game data places each bush and canopy but
doesn't give its size, so each counts as a sphere. Flying ARCs also [steer around them](arc-movement.md#pathing).

| Field | Meaning |
| --- | --- |
| `radii` | Radius by foliage tag, without the `Socket.AIVisibilityBlocker.` start (such as `Bush_01_A`). Tags must exist in the game data. |
| `defaultRadius` | Radius of any other foliage. |

The radius is multiplied by the largest part of the object's scale on the map.

## Checking your changes

Raid logs a `raid_arc_alertness` event each time an ARC's state or target changes. It gives the player, the distance, the
angle, how clear the sight line was, the awareness, and the cause:

| Cause | Values |
| --- | --- |
| Sight | `sight`, `instant` |
| Noise | `step-crouch`, `step-walk`, `step-run`, `step-sprint`, `slide`, `landing`, `gunshot`, `near-miss` |
| World | `world-elevator-call`, `world-elevator-departure`, `world-door-breach`, `world-noisemaker`, `world-throwable` |
| Other | `hit`, `lure` (a Lure Grenade is near), `group`, `distress`, `decay` (also when its target goes down), `forced` |
