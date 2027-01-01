# Game data and archive keys

[Back to ARES-Server](../README.md) · [ARES content files](content-files/README.md)

## Archive keys

ARES needs three keys of the supported game build and does not include them: the pak and container keys, which Host
hands to ARES-Launcher to read each player's own game files, and the TOC key, which only ARES-GameDataExtract uses.

**Getting them:** the IPFS address of each game build's keys file is posted in the
[ARES Fluxer server](https://fluxer.gg/8OkAz5OZ). Put it in `ares-host.conf`:

```
archive-keys-file = "ipfs://<address posted for your game build>"
```

and give ARES-GameDataExtract the same address (`--keys "ipfs://<address>"`). Both download the keys on first use and
cache them per game build (`~/.local/share/ARES/archive-keys-<build>.txt` on Linux, `%LOCALAPPDATA%\ARES\` on Windows),
so later starts need no network. After a game update, use the address posted for the new build.

**How `ipfs://` works:** ARES looks up which IPFS nodes hold the file, downloads it from one of them and checks it
against the address, which is the file's own hash, so no node can hand you a different file. ARES only downloads: it
never announces that it holds the file, so fetching it does not list you as a provider (a seeder).

**Other sources:** `archive-keys-file` and `--keys` take a comma-separated list, tried in order until one holds the
supported build's keys: `ipfs://` addresses, `http://` or `https://` URLs of a keys file (your own IPFS node's gateway
too: `http://127.0.0.1:8080/ipfs/<address>`) and local keys files. A keys file has three lines (`0x` prefixes are
optional; `#` starts a comment; Host ignores `toc-key`):

```
pak-key = 0x<64 hex digits>
container-key = 0x<word>, 0x<word>, 0x<word>, 0x<word>, 0x<word>, 0x<word>, 0x<word>, 0x<word>
toc-key = 0x<64 hex digits>
```

Host does not start without the supported build's keys, and lists every source it tried and why it was not used. Never
commit a keys file.

## Game data

Host and Raid need the game's data: the item catalogue, the shapes dropped items fall with, loot tables, movement tuning, each map's world tables
(loot sockets, loose item sockets, doors, ladders, ziplines, player starts, extraction points, distant landings…) and its collision (ground, walls,
buildings and other solid objects). ARES does not include it: like the map extractors of other server emulators,
ARES-GameDataExtract reads it from the operator's own game installation and writes ARES's game data files. The files are derived
from the game: keep them on your own servers and never distribute them.

The manifest and collision header identify the source game build. Run the extractor at first setup
and whenever the required **data build** changes. Run it on an install of game build 27291732 (see
[Requirements](../README.md#requirements)), the build Host and Raid check for. Run it again after updating ARES
too: a Raid does not start on collision files in the format of another ARES version.

**What it needs:**

- **Game folder:** an installed copy of the game, build 27291732 (the folder holding `PioneerGame/`).
  It is only read, never changed.
- **Archive keys:** the same source Host uses, usually the `ipfs://` address (see [Archive keys](#archive-keys)). The
  keys include the TOC key, the key of the game's archive index (the `.utoc` files).
- **TOC key file (optional):** the TOC key in a file of its own, for example `toc-key.txt`, which takes precedence
  over the `toc-key` line: the key as 64 hex digits, optionally prefixed with `0x`. Whitespace is ignored and `#`
  starts a comment.

**Run it** in the folder of your ARES-Server download. On Windows the program is `.\ARES-GameDataExtract\ARES-GameDataExtract.exe`, and the
command goes on one line, without the `\` at the ends:

```sh
./ARES-GameDataExtract/ARES-GameDataExtract extract \
  --game "/path/to/Arc Raiders" \
  --keys "ipfs://<address posted for your game build>" \
  --out ARES-Host/gamedata
```

In a clone of this repository, `dotnet run --project GameDataExtract/src/Ares.GameDataExtract -- extract` and the same options do it with the .NET SDK.

| Option | Meaning |
| --- | --- |
| `--game <dir>` | Game folder, the one holding `PioneerGame/`. |
| `--keys <list>` | Archive keys sources (keys files, URLs or `ipfs://<cid>`, comma-separated), like Host's `archive-keys-file`. |
| `--toc-key <file>` | Optional TOC key file; takes precedence over the keys' `toc-key` line. |
| `--maps <list>` | Optional: the maps to extract, comma-separated, for example `TheDam_02_P,Spaceport_01_P`. The game data then holds only these. Default: every raid map and the map of the onboarding raid, `OnboardingArray`. |
| `--older-game <dir>` | Optional: folder of an older copy of the game you have, for how ARCs learned to walk (below). |
| `--older-keys <file>` | The keys file of that older game build, with its `toc-key` line; needed with `--older-game`. |
| `--out <dir>` | Folder for the game data; created when missing; must not be inside the game folder. |
| `--help`, `--version` | Show the usage, or the ARES version and supported game build. |

For debugging, `list` and `inspect` read the same `--game`, `--keys` and optional `--toc-key` options without running a full extraction:

- `list [--contains <terms>] [--out <file>]` — lists package paths matching comma-separated case-insensitive substrings.
- `inspect --packages <paths> [--props] [--raw-names] [--out <file>]` — dumps export metadata, declared Blueprint members and (with `--props`) a best-effort property prefix (`ReadPrefix`) for each comma-separated package path. `--out` must not be inside the game folder.

`--game`, `--keys` and `--out` are required. The seven raid maps take a minute or two, about 3.2 GB of memory
and about 770 MB of disk; the Dam alone takes about 20 seconds and 150 MB of disk. It writes the global
tables at the top of the output folder (items, firearms with what each tier, built-in upgrade and projectile does and how
they spread and kick, the spread every item shares, weapon mods, menu item tables, item values, loot container types and classes with the
interactions a search counts as, loot tables, movement tables, the experience item and categories, the character
skills, the raid maps; JSON, one file per table), the shapes of what lands during a raid (`arrivals.collision`: extractors,
extraction capsules, ARC Probes and the Frigate), each raid map's files under `maps/<map>/` (`TheDam_02_P`, `BuriedCity_01_P`, `Spaceport_01_P`,
`TheBlueGate_01_P`, `RivenTides_01_P`, `FrozenTrail_01_P` for Pendola Pass and `MountainCompound_P` for Stella Montis: the
collision `<map>.collision`, 30 to 115 MB, the navigation of flying ARCs `<map>.airnav` and of rolling ones
`<map>.groundnav`, the places where bushes and tree canopies block AI sight `<map>.blockers`, and JSON world tables, 3 to
12 MB), the same of the map of a new player's first raid (`OnboardingArray`, 21 MB, with what only that raid has in
`onboarding.json`), then
`manifest.json`, which records the game build, the ARES version and the SHA-256 of every file. The files replace
an earlier extraction only once everything is read, so a failed run leaves it as it was; until then the folder holds both. It prints what it wrote. Exit code 0 means success, 1 that the game's files
could not be read, 2 invalid options or inputs: a missing folder or file, no key source holding the supported
build's keys, or a TOC key that does not decrypt the game's archive index, and 3 that a map could not be read: the game
data is written without it, and the message names the map and the reason. The keys are never printed.

**How ARCs learned to walk:** on the official servers, physics moves the legs of ARCs such as the Leaper and the Bastion, and a small neural network decides where the joints
turn. Older builds of the game held these networks; the supported build does not. If you have an older copy of the game that
holds them, name its folder with `--older-game` and its keys file with `--older-keys`. ARES-GameDataExtract then takes the
networks from it, and nothing else, into your own game data (`arc-trained-walks.json` and the folder `arc-trained-walks/`).

Without it, everything works: these ARCs walk the way ARES computes, and ARES-Raid's log says at startup which ones do.
ARES contains none of these networks. They are part of the game, so do not share the game data that holds them.

**Point Host at it:** Host looks in the folder `gamedata` next to `ares-host.conf`. For another one, set `game-data-dir` there (relative paths are
relative to that file). Then restart Host. The game data is required: Host loads it when it
starts and refuses to start (exit code 2, with the reason on standard error) when the setting is empty,
the folder or its `manifest.json` is missing, it was extracted from another game build, a file is missing,
malformed or changed after extraction, or a game name ARES needs (an item, a map, a gameplay tag…) is missing.
Extract again after updating ARES too, with the ARES-GameDataExtract of the same version. Host passes the folder
to every Raid it starts, and each Raid loads the global tables and its own map when it starts, so raids started after a
new extraction use the new data. Players can choose every raid map in the game data, unless `raid-maps` in `ares-host.conf`
lists fewer. Host loads only those: when it refuses to start because of one map's files (`maps/<map>/…`), list the other
maps there to go on without it.

**Servers without the game:** the server that runs Host and Raid does not need the game. Run
ARES-GameDataExtract on any machine with the supported game build installed, copy the output folder to the
server, for example `scp -r gamedata user@server:/srv/ares/`, and set `game-data-dir` there.

**Check it worked:** at startup the Host log shows `"game_data": "loaded"` (`game data: loaded` in the console) with the folder,
game build, item count and maps. When Host starts a raid, the Host log shows the Raid's same event and
`"map_collision": "loaded"` with its placement and height-field counts. Map collision stays optional:
`"map_collision": "unavailable"` comes with a `warning` that says why (the collision file is missing or
damaged), and raids then run without collision. `"arrival_collision": "unavailable"` says the same of
`arrivals.collision`: bullets and ARCs then go through extractors, capsules, ARC Probes and the Frigate. `"arrival_collision": "incomplete"` says that the file
is there but holds no Frigate, in a raid that has one: extract again with this version of ARES. A collision file in the format of another ARES version is no such case:
the Raid exits with code 2 and `ARES-Raid: cannot start:` followed by the file and what to do, and the match fails.

Game data extracted by an older ARES can lack something a newer one uses. The raid then runs without it, and its log has a
`warning` that names the `file`: without the thrust of the Powered Descender (`gadget-items.json`), the healing of the Vita Spray
(`health-sprays.json`), the fire of the Flame Spray (`flame-sprays.json`) or the anchors of the Zipline
(`deployable-ziplines.json`) they can only be carried, and without the wind of the
Frigate (`map-conditions.json`) none blows on the ship. Without the hole the Frigate leaves in the clouds (same file) the
ship comes down through closed clouds, and without the containers aboard (same file) nobody can search them. Extract again to have all of them.
