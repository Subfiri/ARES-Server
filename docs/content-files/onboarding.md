# A new player's first raid

[All content files](README.md) · [Content map](../content-map/README.md) (what works)

The game has a small raid that a new player goes through alone: a stormy night, a street, a gas station with a raider on its
roof, an ambush at a door and an elevator. After it the player makes their character. What lies in it is in
`loot-contents.json` ([loot](loot.md)).

Whoever goes down there doesn't lose the raid. They get up again 3.5 seconds later at the last checkpoint they reached, with full
health. Only giving up ends it, and it starts over the next time.

## The raider on the roof

The raider notices a player who walks up to the gas station, or who shoots them, and starts to shoot 3.2 seconds later. They
hit at most three times, for 15 damage each, and only shoot while they see the player. Players can shoot them. If they still live
after 12 seconds, a Wasp comes and kills them, which every player's game plays by itself.

## The ARCs

Three ARCs come in the whole raid, each once:

- A Wasp is sent when the player walks into the mire.
- A Snitch is sent 12 seconds after the player called the elevator.
- If the Snitch gets to call for help, one more Wasp comes. Everywhere else a Snitch calls more.

The first two fall as a trail of smoke for 4 to 6 seconds before they are there.

All three know where the player is when they arrive. Once they lose the player, the first two patrol a path of their own.

## onboarding.json

| Field | Meaning |
| --- | --- |
| `raiderShotSeconds` | Seconds from one shot of the raider to the next (0.1 to 60). |
| `waves.enabled` | `false`: neither the Wasp in the mire nor the Snitch comes. |
| `waves.delaySeconds` | How long the trail of an ARC falls before it arrives, drawn for each between `min` and `max`. |
| `waves.spacing` | Distance between the places the ARCs of a group arrive at, in centimetres. Only matters for more than one. |
| `waves.height` | How high above the ground they arrive, in centimetres. |
| `waves.awareness` | How aware of the player they arrive, from 0 to 255 ([ARC awareness](arc-awareness.md)). |
| `waves.roamRadius` | How far from their path they stray while they patrol, in centimetres. |

How the Wasp comes that the Snitch calls is in `arcs/snitch.json`, as on every map.

## What is a guess

The game files hold the places, the times, the ARCs and their paths, the raider's health, their damage and how often they hit.
These are ARES's guesses:

- How fast the raider shoots: as fast as their gun can.
- That they shoot no more once the Wasp comes for them.
- That their shots land on the player's body, never on the head or the legs.
- That a hit on them counts up to 10 metres from where the map puts them, as only the player's game knows how they move.
- How high the ARCs arrive, how aware of the player, and how far they stray from their path.

## What is missing

- The Snitch is the one of the other maps. The game has one of its own for this raid, with other health and other loot.
- The ARCs arrive with the smoke trail of other maps. The game has a lighter one for them here.
