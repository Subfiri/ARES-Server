# Flash freezes

[All content files](README.md) · [Content map](../content-map/README.md) (what works)

Blizzards come and go in the raids on Pendola Pass. They belong to the map and are not a [map condition](map-conditions.md):
plain raids have them, and so do Night Raid and Ceasefire. The game files leave them out under Snowblind, ARC Frigate and
Redirection.

**Where and when.** The map has nine areas for them, each a circle of 200 metres around its middle. One area at a time gets a
blizzard. The first one starts 110 to 130 seconds into the raid and lasts 170 to 190 seconds. The next one comes over another
area, 50 to 70 seconds after the last one ended. A raid gets four. Everyone sees the same one, and whoever joins in the middle
of it does too.

**The cold.** Raiders outdoors in the area get covered in snow and cool. After 27 seconds they freeze: they lose 1.3 health each
second, whatever shield they wear. Indoors, or outside the area, that stops at once and they warm up again. It doesn't hurt
anyone in the first minute after they entered the raid. It works like the cold of Cold Snap and Snowblind, only faster.

**The shelters.** Each area has a shelter with a door that has no power. The door gets power and opens a moment before a blizzard
comes over its area. A lamp there turns, sounds an alarm and marks the shelter on the map until the blizzard is over. The hatch
on its roof opens from inside only. Any other place indoors is just as warm.

`flash-freezes.json` sets the rest:

| Field | Meaning |
| --- | --- |
| `enabled` | `false`: raids have no flash freezes, and the shelters stay shut. |
| `warningSeconds` | How long before a blizzard the shelters in its area open, in seconds (0 to 120). Their lamps turn on 5 seconds after that. No shelter opens before the last blizzard has ended, so more than 50 seconds only makes a sure difference for the first one. |

The times, the areas and the cold come from the game files, so they can't be set here. They need game data extracted with this
version of ARES. With older data there are no flash freezes, and the raid server warns about it when it starts.

## What is a guess

The game files hold the numbers above, but not the server's rules. These are ARES's guesses:

- That a shelter opens before its blizzard and not as it starts, how long before, and that its door stays open afterwards.
- Which area comes next: a random one that had none yet.
- That the first one counts from the start of the raid and not from when a player enters it.
- That a blizzard lets the broken ice walls in its area freeze again after 20 seconds.

## What is missing

- ARCs see and hear as well as ever in one. The game files say nothing about that.
