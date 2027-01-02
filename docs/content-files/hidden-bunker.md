# Hidden Bunker

[All content files](README.md) · [Content map](../content-map/README.md) (what works)

In a raid with the Hidden Bunker condition ([map conditions](map-conditions.md)), the bunker of the Spaceport is shut. Four
antennas stand around the map, one per direction, and each raid draws where. A player holds an antenna to request its
connection, waits 40 seconds, then holds it for 2 seconds to activate it. Once all four are activated, in any order, the bunker's
doors get power and open.

Eight consoles stand inside. A player starts a download, and it runs for 60 seconds while someone stays within 8 or 9 metres.
The data can then be retrieved for 30 seconds, by anyone. The console reboots after that, or as soon as nobody is near.
Retrieving gives the player a little [experience](players.md) and counts for quests, once per console.

ARCs come for whoever requests a connection, and for whoever starts a download. The game files say which ones, how many
waves and how far apart. Those of a download are Fireballs, and once a console has brought some, its next downloads bring
none for 120 seconds.
`hidden-bunker.json` sets how they arrive. Its `waves` also apply to the ARCs that the boxes on the launch towers call
([Launch Tower Loot](map-conditions.md#launch-tower-loot)):

| Field | Meaning |
| --- | --- |
| `waves.enabled` | `false`: no ARCs come, neither for an antenna nor for a box on a launch tower. |
| `waves.delaySeconds` | How long the trail of an ARC falls before it arrives, drawn for each between `min` and `max`. |
| `waves.spacing` | Distance between the places the ARCs of a wave arrive at, in centimetres. |
| `waves.height` | How high above the ground flying ones arrive, in centimetres. |
| `waves.awareness` | How aware of the player they arrive, from 0 to 255 ([ARC awareness](arc-awareness.md)). |
| `waves.roamRadius` | How far around the device they roam once they calm down, in centimetres. |
| `downloadNoise` | `false`: ARCs don't hear a download. |

## What is a guess

The game files hold the places, the times and the texts, but not the server's rules. These are ARES's guesses:

- The ARCs come when the connection is requested, not when the antenna is activated.
- Moving, going down or being stunned stops the hold, and the next one starts over.
- Everyone in the raid is told about an antenna once it is activated. Who joins later isn't told about the earlier ones.
- The announcement that the bunker opens comes 5 seconds after the fourth antenna, and the doors open 60 seconds after
  it. Its text says 90, but the door's own logic only waits 60.
- The doors behind the main one open together with it.
- A download fails as soon as nobody is within the console's sphere. Anyone alive keeps it going, from any squad.
  So does the character of a player who lost their connection, which stays in the raid until it is killed.
- A squad that retrieved a console's data can't use that console again. Other squads can.
- A retrieval that starts within the 30 seconds still counts if it ends after them.
- Retrieving data gives 200 experience. The amount is in `experience.json`.
- ARCs hear the first 45 seconds of a download, from as far as they hear a door breach.
- With the condition, the main door never takes a Hidden Bunker Key: it has no power before the fourth antenna, and opens
  by itself after it. In raids without the condition it has power from the start, and one key opens the whole entrance for
  everyone.
