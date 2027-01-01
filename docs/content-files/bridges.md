# Bridges and lifts

[All content files](README.md) · [Content map](../content-map/README.md) (what works)

Stella Montis has three bridges that stand upright when a raid starts, and the Dam has four pairs that meet in the middle. A
raider pulls a lever beside one and it comes down, which takes 12 seconds. Pulling a lever again raises it, and pulling one
while it moves turns it back where it is. Anyone can pull any lever, and it costs nothing. Everyone sees the same bridge, and
whoever joins later does too.

Only a bridge that lies flat carries anyone. While it moves, items on it fall, and so do ARCs that crawl or roll. ARCs only look
for a way over a bridge while it lies flat. They never cross those of the Dam, as the game's own map of the ground has no way
over them and doesn't change during a raid.

`bridges.json` sets how the levers work:

| Field | Meaning |
| --- | --- |
| `canBeRaised` | `false`: a lever only lowers its bridge. After that the levers beside it do nothing for the rest of the raid. |
| `leverSeconds` | How long a lever stays down after somebody pulled it, in seconds (1 to 600). It can be pulled again after that. |

Where the bridges and levers are, how they start and how long they take come from the game files, so they can't be set here.
They need game data extracted with this version of ARES. With older data the bridges can't be moved, and ARES takes those of
Stella Montis for flat.

## Lifts

The lifts that go up and down with a press work in the same way, on every map that has them. There is nothing to set for them:
where a lift and its buttons are, whether it starts up or down and how long it takes come from the game files, so they need game
data extracted with this version of ARES too.

- A lift has two buttons, one on the platform and one at its foot. Either sends it to its other place, or back when it is on its
  way.
- A pressed button goes off. The one on the platform is on again after a second, the one at the foot while the lift is up or on
  its way there.
- Raiders ride along. Items and ARCs only stay on a lift that stands still.

## What is a guess

- How long a lever stays down. The game files say that it comes up again, but not when.
- That a bridge or a lift holds nothing while it moves. On the player's own screen it still does, since the game moves raiders
  with it there. Others may see a raider who rides a lift a few centimetres off its platform.

## What is missing

- An ARC on legs that stands on a bridge or a lift when it moves doesn't fall.
- ARCs don't use lifts.
- The two damaged lifts of Riven Tides, which have to be repaired and then only move while their button is held, and the two lifts
  for cargo on the Spaceport, which belong to a quest. They stay where they are, and the extraction names them in a warning.
