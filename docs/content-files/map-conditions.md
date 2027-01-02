# Map conditions

[All content files](README.md) · [ARC population](arc-population.md)

A map condition is a raid with rules of its own, such as Night Raid: its own length, extraction points, ARCs, loot and
places. It is not a weather, which any raid can have. Every condition has its own matchmaking queue: players of a plain raid
and of one with a condition never share a raid. A raid gets the condition in force when its player, or the party's leader,
starts matchmaking, and keeps it when the next turn begins.

The game files hold the conditions and their rules. Which map has which one, and when, comes from the backend, so
`map-conditions.json` says it here.

| Field | Meaning |
| --- | --- |
| `turnMinutes` | How long each entry of a list lasts, from 1 minute to a week. |
| `dailyShift` | How many turns later the lists start each day. Needs a `turnMinutes` that divides a day evenly. Default: 0. |
| `utcOffsetHours` | Time zone of the clock the turns follow, in hours ahead of UTC. Its midnight starts a day. Default: 0. |
| `stormArcSight`, `stormArcHearing` | What strong wind leaves ARCs of their [senses](#storms), as shares from 0 to 1. Default: 1, all of them. |
| `placeholders` | Conditions the lists name but ARES can't run yet. Their turns are like `null`. |
| `maps.<map>.regular` | What the map's normal raid is, turn after turn. `null` is a plain raid; a condition replaces it for that turn. |
| `maps.<map>.optional` | A second raid the map offers next to the normal one, turn after turn. `null` offers none for that turn. |
| `maps.<map>.offRotation` | Conditions the map has too, but which take no turns. Only the `map-conditions` setting brings them, as the second raid. |

Maps have the names of the `raid-maps` setting. After its last entry a list starts again. The turns follow the clock, so they
are the same after a restart. A list with a single condition has it all the time. Don't put the same condition in both lists
of a map: the game then hides the second raid.

The game shows the second raid only to players with 4 raids behind them.

### The rotation

The shipped lists follow the timetable players have worked out for the game's own servers, as of 24 December 2026. ARES has not
compared it with the game yet. Every map has 24 hours that start one hour later each day (`dailyShift`), so a condition comes
back after 25 hours. All regions have the same timetable, each with a midnight of its own. For the hours of another region,
change `utcOffsetHours`:

| Region | `utcOffsetHours` |
| --- | --- |
| Europe | 2 |
| East Asia | 7 |
| Oceania | 11 |
| Brazil | -4 |
| North America | -5 |

What the timetable doesn't say:

- Which of the two raids has a condition. The game shows no more than two per map, and in the timetable Bird City, Harvester,
  Matriarch, Launch Tower Loot and Redirection overlap with other conditions but never with each other. So they share one of
  the two, and ARES takes it for the normal raid. That Lush Blooms and Prospecting Probes are normal raids too is a guess.
- When Redirection comes. It has times of its own, about every other hour, without a pattern found yet. Every other hour is a
  guess.

[Beachcombing](#beachcombing) is not in the timetable, as the game no longer runs it. ARES gives it an hour of Riven Tides that
had no second raid.

| Name | In the menu |
| --- | --- |
| `NightRaid` | Night Raid |
| `HarvestSeason` | Lush Blooms |
| `CacheThemAll` | Uncovered Caches |
| `ProbeHeist` | Prospecting Probes |
| `HuskusPocus` | Husk Graveyard |
| `BirdCity` | Bird City |
| `BuriedTreasure` | Beachcombing |
| `TowerDefence` | Launch Tower Loot |
| `Harvester` | Harvester |
| `Spearmint` | Matriarch |
| `ElectromagneticStorm` | Electromagnetic Storm |
| `Frostbite` | Cold Snap |
| `WindStorm` | Hurricane |
| `HiddenBunker` | Hidden Bunker |
| `LockedGate` | Locked Gate |
| `Extractor` | Close Scrutiny |
| `Ceasefire` | Ceasefire |
| `Frigate` | ARC Frigate |
| `Blizzard` | Snowblind |
| `Redirection` | Redirection |

The maps in `offRotation` follow the game files, which hold ARCs, loot and places for the condition there.

Some conditions are in no list, because what sets them apart is not in ARES yet and they would play like a plain raid:

| Name | What is missing |
| --- | --- |
| `CacheThemAll` | The raider caches that destroy themselves. |
| `HuskusPocus` | The husks that shock whoever searches them. |

What works of the others is in the [content map](../content-map/README.md).

To try one out, set `map-conditions` in `ares-host.conf`: with `NightRaid`, every map that has Night Raid offers it all the time,
and no other condition comes. `none` turns them all off.

They need game data extracted with this version of ARES. With older game data, there are only plain raids.

## Beachcombing

A raid on Riven Tides to dig in. [Buried loot](loot.md#buried-loot) lies on every map but Stella Montis in every raid, since the
game moved it there. The condition is still in the game files, but nothing on the map belongs to it any more. In ARES, its raids
have loot buried at every place Riven Tides has for some, about twice as much as a regular raid. How much more is a guess, and
`allBuriedLoot` in [`loot-spawn.json`](loot.md#how-much-spawns) decides which conditions have it.

The menu also promises detectors to loot and more birds. The files don't say where or how many, so ARES has neither. Bring a
detector: the trader who sells gadgets has the Dockmaster's.

## Snowblind

A blizzard lies over all of Pendola Pass for the whole raid, and raiders outdoors cool until they freeze. The shelters that open
in a [flash freeze](flash-freezes.md) are Storm Huts now: each has a locked door instead of its own, with a keypad that takes an
override code. The codes lie [under the ground](loot.md#buried-loot), so bring a detector. A raider who uses one opens the hut
for everyone and loses the code. The hut's lamp sounds an alarm from then on. Inside are a weapon case, a medical bag, grenades
and boxes of loot. A code that leaves the map in a raider's pockets is expired afterwards.

The game files don't say how the shelter's own door gets out of the way, so ARES simply leaves it out of these raids. With game
data extracted before ARES opened the huts, that door still blocks the way in.

Missing are the ARCs that the alarm calls, the push of the wind, and the Queen.

## Locked Gate

The gate of the Blue Gate is shut. Four places have two [code printers](loot.md#code-printers) each. A printer gives the
code of its place, and gives another one 90 seconds after someone took it. Four consoles stand at the gate, one for each
code. A player holds a console to enter the code, which uses it up. Once all four codes are in, in any order and from any
squad, the gate and the elevator doors behind it get power.

A code is only good for its raid: once its owner extracts, it's an expired security code. In the safe pocket of a player who
is lost, it stays as it is.

The game files hold the printers, the consoles and the doors, but not the server's rules. These are ARES's guesses:

- A printer gives the code that is named after the place it stands in.
- The code is taken once it is entered. Who moves, goes down or is stunned before that keeps it, and starts over.
- A printer's 90 seconds start when the player closes it. Someone who searches it at the end of them finds it empty, and it
  prints once they are done.

The mines of this condition are missing.

## Launch Tower Loot

Two launch towers of the Spaceport have barricaded doors without power, and a generator each. A player carries one of the
[fuel cells](players.md#carried-objects) of the raid to a generator and puts it in, which uses it up. After that anyone can use
the generator's switch, once. It gives the tower's two doors power for the rest of the raid: they lose their barricades and open by
themselves. The other tower needs its own fuel cell. Without fuel cells in the raid (`leftOut` in `carrying.json`), both towers
stay shut.

On the roof of each tower stands a loot box. Anyone can turn it on by holding it for 5 seconds, without a key or a fuel cell, but
only once in a raid. An alarm sounds, and three waves of a Hornet and a Wasp come for the player who did it, 20 seconds apart. After
60 seconds the box opens, and players can search it one at a time. `hidden-bunker.json` also sets how these ARCs arrive
([Hidden Bunker](hidden-bunker.md)). What is inside is in `loot-contents.json`, under `RaiderWeaponsHigh`. With game data
extracted before ARES knew the boxes, they are missing, and the raid server warns about it when it starts.

The game files hold the generators, the fuel cells, the doors and the boxes, but not the server's rules. These are ARES's guesses:

- Nobody can breach the doors while they have no power.
- The doors open once the switch has finished moving, after 0.8 seconds.
- A player who goes down, is stunned or is pushed while they put in the fuel cell doesn't use it up.
- The ARCs of a box come once it is turned on. The names in its Blueprint hint that the game already calls them when a player starts
  to hold it. They arrive like those of the Hidden Bunker.
- A player who moves, goes down, is stunned or is pushed while they hold a box has to start over.
- ARCs hear a box until it opens, from as far as they hear a door breach.
- A box holds what the best weapon cases hold. The game counts a search of it as one of a weapon cache, but doesn't say what is inside.

## Harvester

A Harvester stands on the Dam, the Blue Gate or the Spaceport. A player holds the button of one of its three doors for three
seconds to open it; from inside, the raider takes 0.6 seconds longer to line up with it. The door closes by itself five seconds
after it is open. Inside are 15 lockers. A player breaches one in five seconds, and a breach that was cut short goes on from there.
After that anyone can search it, one player at a time.

The core in the middle has three boxes for the [power cells](players.md#carried-objects) of the raid. A player holds the button of a
box for 1.5 seconds, which opens its hatch for five seconds, and puts in the cell they carry, which uses it up. Once all three boxes
have a cell, the shutters in front of the core's twelve weak points open. Bullets destroy a weak point after 100 damage. When all of
them are gone, the core opens within three seconds, and its three containers can be searched, each by one player at a time.

Until then the core vents: 45 seconds of rest, five of warning and seven of heat, again and again. The shutters are closed during the
warning and the heat, and the Harvester's doors stand open while it vents. Whoever is at the core during the heat burns for 1.5 damage
every tenth of a second, until they leave or it ends.

The game files hold the doors, the lockers, the core, its times and its weak points, but not the server's rules or the loot. These are
ARES's guesses:

- The loot: the pools `Harvester locker`, `Harvester core, best container` and `Harvester core` in `loot-contents.json`.
- The first 45 seconds start with the raid.
- A box's hatch waits for a player who is putting a cell in.
- A player who goes down, is stunned or is pushed at a box keeps the cell.
- Only bullets hurt weak points, over the same distances as ARCs. The rounds of launchers and melee attacks do not.
- A bullet counts for a weak point when it lands within five metres of it.
- A power cell put into a box gives 200 experience, set in `experience.json`.

The core's shockwave is missing. The Queen is there and fights, but without her lasers.

## ARC Frigate

A minute into the raid, a Frigate comes down over one of the map's places for it, which takes 30 seconds. It hangs there for the
rest of the raid, in most places more than 80 metres up. Once it is there it is solid: it stops shots, and ARCs fly around it. A
Snitch calls other ARCs only under open sky, so it calls none while it is under the ship.

The game files hold the ship, its shape and its places, but not the server's rules. These are ARES's guesses:

- While it comes down, the ship is in nothing's way.
- Seven of its eleven inner doors open for raiders in front of them, although most of those doors show that they have no power:
  nothing aboard could give them any. A door doesn't start to close on someone who stands in it.

Raiders can search the 65 containers aboard once the ship is there. What is in them is a guess that `loot-contents.json` holds
(see [Loot](loot.md#containers-aboard-the-arc-frigate)).

The inner doors react on one side only. Four of them stay open once they are, the others close when nobody is near. The other
four of the eleven wait until the weak points around them are destroyed, which raiders can't do yet, so they stay shut.

Raiders can also destroy the shields of its power cores. A core that goes out opens the hatches it is wired to.

Once the ship is there, a Reclaimer comes every half minute until there are fifteen. Each flies between the ground and the ship, and
raiders ride up on it: [Docking at the Frigate](arc-movement.md#docking-at-the-frigate) says how and what can be set. They come even
when the raid's [ARC budget](arc-population.md#budget) is used up, which is a guess, but take their share of it. They need game
data extracted with this version of ARES; without it none come, and the log of the raid says so.

Its crew and all else there is to do aboard are missing. The moving platform at its bridge is not solid. The shape of the ship needs game data extracted with this version of ARES. With older game data, shots and ARCs pass
through it, and the log of the raid says so.

A flying ARC climbs over what is in its way, by up to 50 metres. In the few places where the hull is nearer than that above it, it
may be held up below the ship for a moment.

## Ceasefire

A raid where players cannot hurt, burn or knock out each other. ARCs, falls and a player's own explosions still hurt them.
The game files hold its round tag (`RoundConfiguration.Ceasefire`), loot tag (`RoundConfiguration.Loot.Ceasefire`), ARC
budget factor (`1.2`) and that it is a PvE raid, where ARCs [go on at downed players](arc-awareness.md#downed-players) who
crawl. The rest of its rules are from ARES and not yet seen in a live run.

## Storms

Strong wind dulls the senses of ARCs. `stormArcSight` and `stormArcHearing` are the shares of their sight and hearing range
they keep in it, from 0 to 1. How much the game takes is not known, so half is a guess.

A lightning strike stuns the ARCs near it. How near is in the game files; how long is not, so ARES takes the time of a
[Jolt Mine](players.md#mines-and-traps).

## Prospecting Probes

ARC Probes come down one after another, far more often than in a regular raid, and some of them have better loot. How that works, what
is a guess and what is missing: [ARC Probes](arc-probes.md).

## Redirection

Panels on Pendola Pass open one after another, each with an Emperor Beacon inside. Set down under open sky, a beacon calls a drop
with loot. How that works, what is a guess and what is missing: [Emperor Beacons](emperor-beacons.md).
