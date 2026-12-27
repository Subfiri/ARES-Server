# ARC Probes

[All content files](README.md) · [Content map](../content-map/README.md) (what works)

ARC Probes land on five maps while a raid runs: the Dam, the Buried City, the Spaceport, the Blue Gate and Riven Tides. In a regular
raid one starts to come down every three to four minutes. In a raid with the Prospecting Probes condition
([map conditions](map-conditions.md)) one comes every 30 to 60 seconds, and one with better loot every 90 to 120 seconds, each at a
place of its own, until the map has no places left: it has 18 to 32. Other conditions have times of their own, which are in the game
files.

A probe takes 37 seconds to come down. Then raiders can breach it, in 15 seconds; a breach that is cut short goes on from there next
time. After that anyone can search its three sides. A probe nobody breaches takes off again after seven minutes and 20 seconds: its
light turns yellow for a minute, then red for the last 20 seconds. That time stands still while someone breaches it.

A breach is loud. ARCs hear a landed probe for 30 seconds, also when the raider lets go of it, until it is open or takes off. It may also call ARCs:

| Probe | Calls ARCs | Which |
| --- | --- | --- |
| Landed | Half of them, once | A Hornet and a Wasp |
| Landed, with better loot | Always, once | A Hornet and a Wasp, twice, 30 seconds apart |
| [Crashed](loot.md#crashed-arc-couriers-and-probes) | A third of them, again after two minutes | A Hornet and a Wasp |

ARCs hear a crashed one for 45 seconds from each breach on. Crashed Couriers are quiet.

`arc-probes.json` sets the rest:

| Field | Meaning |
| --- | --- |
| `landings` | `false`: no probes land. Those that lie crashed stay. |
| `noise` | `false`: ARCs don't hear a breach. |
| `waves.enabled` | `false`: probes call no ARCs. |
| `waves.delaySeconds` | How long the trail of an ARC falls before it arrives, drawn for each between `min` and `max`. |
| `waves.spacing` | Distance between the places the ARCs of a group arrive at, in centimetres. |
| `waves.height` | How high above the ground flying ones arrive, in centimetres. |
| `waves.awareness` | How aware of the raider they arrive, from 0 to 255 ([ARC awareness](arc-awareness.md)). |
| `waves.roamRadius` | How far around their place they roam once they calm down, in centimetres. |
| `waveDistance` | How far from the probe they arrive, in centimetres, drawn between `min` and `max`. |

What is inside comes from the type pools `Landed ARC Probe`, `Landed ARC Probe, better loot` and `Crashed ARC Probe` in
`loot-contents.json` ([loot](loot.md)).

## What is a guess

The game files hold the places, the times, the ARCs, the noise and how a breach works, but not the server's rules. These are ARES's
guesses:

- A probe's heading is drawn.
- When a probe goes from one state to the next. The game files have the states and how long each lasts; that they follow each other
  in this order is read from their names.
- How far ARCs hear a probe: as far as they hear a door breach.
- The ARCs come down with a trail, like those of an extractor. In the game, the ones a crashed probe or a probe with common loot calls
  are sometimes ARCs that were already flying nearby.
- What is inside.

## What is missing

- A probe that comes down doesn't hurt or push anyone.
- Bullets, ARCs and their sight go through a probe while it comes down or takes off. ARCs on the ground don't plan their way around one
  that stands.
