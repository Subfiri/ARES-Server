<div align="center">

<img src="docs/ares-logo.svg" alt="ARES logo" width="96">

# ARES-Server

**Run your own ARC Raiders server: sign-in, parties, matchmaking and raids, for players with their own unmodified game.**

[![License: GPL-3.0-or-later](https://img.shields.io/badge/license-GPL--3.0--or--later-blue)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](global.json)
[![Game: ARC Raiders](https://img.shields.io/badge/game-ARC%20Raiders-738456)](#requirements)
[![Chat on Fluxer](https://img.shields.io/badge/chat-Fluxer-4641d9)](https://fluxer.gg/8OkAz5OZ)

<a href="https://subfiri.github.io/ARES-Server/fork-content-map/"><img src="docs/fork-content-map.svg" alt="Subfiri/ARES-Server fork content map: every map, ARC, item, mechanic and trader, coloured by fork status" width="820"></a>

[Content progress](#content-progress) · [How it fits together](#how-it-fits-together) · [Status](#status) · [Getting started](#getting-started) · [Documentation](#documentation) · [Contributing](#contributing)

</div>

## Fork Notes (Subfiri)

> [!IMPORTANT]
> **216 PRs merged on GitHub + 7 fork PRs & 6 upstream PRs merged locally into `Subfiri/ARES-Server:main` (`2027-01-01`):** synced with upstream [NobodyByName/ARES-Server](https://github.com/NobodyByName/ARES-Server) `main` (`1aa3f659`) plus **216 PRs merged on GitHub** (including `#139`, `#143`–`#220`, `#222`–`#227`, `#233`, and `#246`–`#248` completing Weapons & gear own behaviour), **7 fork PRs merged locally** (`#52` at `c85056af`, `#221`, `#228`–`#232`), and **6 upstream unmerged PRs merged locally** (`#945` Store, `#947` station craft stats, `#948` edible fruits, `#949` Trials, `#950` Live Events / Flickering Flames, `#956` Agave Juice & Fruit Mix); **12 issue-fix PRs open** (`#234`–`#245`). Latest code head `7f90d427`.
> All core architecture, protocol work, and the original documentation below belong to upstream.

- **Companion tool — [ARES Item Giver](https://github.com/Subfiri/ARES-ItemGiver):** Standalone Python stdlib web UI for granting items via `ARES-Host`'s admin API (`POST /admin/command`). Supports local & remote mode, RU/EN toggle, Weapon Tier I–V & mods, plus `download_icons.py` for the 764-icon pack.
- **Upstream sync & latest merged highlights (`main` at `a7bf2c54`):**
  - Synced to upstream `main` (`1aa3f659`, 75+ new commits): Outpost & Research Station (`#781`), Projects (Trophy Display & Sheltered Retreat, `#780`), Reward Passes (Frozen Trail & Legacy, `#779`), Amplified Research, Onboarding raid (ambush, breach, elevator extraction), Codex & player stats, Weapon Skins, Frigate weak points, healing other raiders, and Stable Stock recoil/spread.
  - **20 audited bug fixes (`#233`):** throwable, deployable, raid, and host fixes plus utility/effect grenades & Shrapnel Grenade CDO fallback (`bfc2608b`, `06dd894a`).
  - **6 upstream unmerged PRs landed locally:** Store with Raider Tokens, bundles & Premium Pass ([`#945`](https://github.com/NobodyByName/ARES-Server/pull/945)), station craft stats & ID swap ([`#947`](https://github.com/NobodyByName/ARES-Server/pull/947)), edible apricots/lemons/olives/prickly pears ([`#948`](https://github.com/NobodyByName/ARES-Server/pull/948)), Trials weeks/stars/ranks/seasons ([`#949`](https://github.com/NobodyByName/ARES-Server/pull/949)), Live Events / Flickering Flames ([`#950`](https://github.com/NobodyByName/ARES-Server/pull/950)), and Agave Juice & Fruit Mix ([`#956`](https://github.com/NobodyByName/ARES-Server/pull/956)), aligned across Host and tests in `a7bf2c54`.
  - **12 open standalone issue-fix PRs on `Subfiri/ARES-Server` (`#234`–`#245`):** targeting upstream issues `#920`, `#927`, `#796`, `#925`, `#923`, `#931`, `#910`, `#858`, `#921`, `#937`, `#924`, and `#912`.
- **Current priority focus:** Gameplay-affecting PRs — live Raid mechanics, upstream issue fixes (`#234`–`#245`), traps/barricades/ziplines, ARCs, augment skills, Fallen Emperor interior (`LI_Walker_01_Int_04`), and CI/schema fixes.
- **Fork content map:** [Interactive map](https://subfiri.github.io/ARES-Server/fork-content-map/) · [docs/fork-content-map.md](docs/fork-content-map.md) — live overlay (2,373 entries: `done`: 133, `almost`: 969, `working`: 330, `present`: 858, `missing`: 83; **Weapons & gear 179/179**: 39 `done` + 140 `almost`) covering gameplay PRs, merge-order stacks, absent game-data notes, paused extraction folders, and remaining upstream gaps.
- **Open gameplay PR highlights:**
  - **Deployables, traps & barriers:** [#748](https://github.com/NobodyByName/ARES-Server/pull/748) deployable barricades e2e, [#749](https://github.com/NobodyByName/ARES-Server/pull/749) Firework Box trap, [#752](https://github.com/NobodyByName/ARES-Server/pull/752) player-placed ziplines e2e, [#753](https://github.com/NobodyByName/ARES-Server/pull/753) Tesla Coil extract + [#762](https://github.com/NobodyByName/ARES-Server/pull/762) Tesla Coil Raid runtime, [#755](https://github.com/NobodyByName/ARES-Server/pull/755) DoorBlocker extract + [#764](https://github.com/NobodyByName/ARES-Server/pull/764) `WorldDoorBlockers`, [#758](https://github.com/NobodyByName/ARES-Server/pull/758) `WorldLaserTraps` e2e, [#759](https://github.com/NobodyByName/ARES-Server/pull/759) TimedMine extract (`FEmbarkFXHandle`) + [#763](https://github.com/NobodyByName/ARES-Server/pull/763) `WorldTimedMines`.
  - **ARCs & bosses:** [#751](https://github.com/NobodyByName/ARES-Server/pull/751) / [#756](https://github.com/NobodyByName/ARES-Server/pull/756) Matriarch gas/flashbang/smoke definitions & attack state machines, [#757](https://github.com/NobodyByName/ARES-Server/pull/757) Vaporizer specs & runtime (on [#170](https://github.com/NobodyByName/ARES-Server/pull/170)), [#132](https://github.com/NobodyByName/ARES-Server/pull/132) Hydra stationary ARC, [#169](https://github.com/NobodyByName/ARES-Server/pull/169) Courier, Monolith, and Rose (`Rose.BarrageCount=16` decoded from `GA_Rose_Barrage`).
  - **Augments, healing & abilities:** [#750](https://github.com/NobodyByName/ARES-Server/pull/750) Emergency Smoke on shield break, [#754](https://github.com/NobodyByName/ARES-Server/pull/754) Cloud of Renewal on revive, [#429](https://github.com/NobodyByName/ARES-Server/pull/429) Running Repair for shield rechargers.
  - **World, interiors & schemas:** [#760](https://github.com/NobodyByName/ARES-Server/pull/760) Fallen Emperor (`LI_Walker_01_Int_04`) Raid runtime defaults, [#125](https://github.com/NobodyByName/ARES-Server/pull/125) *(draft)* Fallen Emperor / placed level loot, traversal, and power actors, [#133](https://github.com/NobodyByName/ARES-Server/pull/133) *(draft)* lifts and moving platforms foundation, [#761](https://github.com/NobodyByName/ARES-Server/pull/761) `ConstructableGameplayEffect` in `GameplayEffectSchemas`.
- **Paused extraction work:** Cosmetic/UI `/Game/Pioneer/` `DA_*` extraction folders are currently paused (`Items/Characters`, `Characters/Assets`, `InventoryAssets/LoadoutFrames`, `UI/MetaData`).

> [!NOTE]
> **Unofficial project.** ARES is independent and is not affiliated with, endorsed by or sponsored by
> Embark Studios. ARC Raiders and all related names and trademarks belong to their respective owners.
> ARES works only with an installed, unmodified copy of the game, and ships no game files or keys.

## Content progress

The map above has one cell per content piece, from gray (not assessed) through red, orange, yellow and light green
to green (done). [What each status means](docs/content-map/README.md#statuses).

**[Open the interactive map](https://nobodybyname.github.io/ARES-Server/content-map/)** ·
[Browse by category](docs/content-map/README.md)

## How it fits together

```mermaid
flowchart LR
  subgraph pc["Player PC"]
    launcher["ARES-Launcher"]
    game["ARC Raiders<br/>(unmodified)"]
  end
  subgraph srv["Your server"]
    host["ARES-Host<br/>sign-in, menu, parties,<br/>matchmaking"]
    raid["ARES-Raid<br/>one process per raid"]
    db[("MongoDB")]
    files[/"game data<br/>+ content"/]
  end
  extract["ARES-GameDataExtract"] -- "reads your game install" --> files
  editor["ARES-Editor"] -. "edits content" .-> files
  launcher -- "starts" --> game
  launcher -- "server info, keys" --> host
  game -- "HTTP" --> host
  game -- "UDP" --> raid
  host -- "starts" --> raid
  host --- db
  files --> host
  files --> raid
```

| Component | What it does |
| --- | --- |
| [Host](Host/) | ARES-Host: the backend the game signs in to. Main menu, parties, matchmaking; starts a Raid per raid. |
| [Raid](Raid/) | ARES-Raid: the game-session server that runs a raid. |
| [Common](Common/) | Server logic shared by Host and Raid, and the map file format. |
| [Structs](Structs/) | Standalone library of decoded ARC Raiders structures, wire formats and protocol, for any community project. |
| [GameDataExtract](GameDataExtract/) | ARES-GameDataExtract: pulls the game data ARES needs out of an installed game. |
| [SamplePlugins](SamplePlugins/) | Example [plugins](docs/plugins.md) to read and copy. No server loads them by itself. |
| [WalkTraining](WalkTraining/) | Teaches an ARC to walk, measures how it walks and makes videos of it. No server uses it. |

## Status

| Area | State |
| --- | --- |
| Linux | ✅ Host and Raid run; one player signs in, reaches the main menu and raids the Dam |
| Windows | ✅ Built from source; Host and Raid run, one player reaches the main menu and raids the Dam. ⚠️ The download for Windows is not tried yet |
| Multiplayer | ✅ Three players shared a Dam raid: they see each other move and roll, pass items and extract together. Two players made friends, formed a party, queued into the same raid together, talked over party and proximity voice chat and saw each other's emotes. ⚠️ PvP damage is untested in a live raid; vaulting, climbing and looting still look wrong to other players |
| Over the internet | ✅ Host and Raid on a Linux server, players on Linux and Windows joining from different countries |
| Maps | ✅ Dam Battlegrounds, Buried City and Spaceport. ⚠️ Blue Gate, Riven Tides, Pendola Pass and Stella Montis can be picked, each with its own loot, ARCs, doors, weathers and ways out, but are hardly tested in live raids yet. Operators choose the maps with `raid-maps` |

> [!TIP]
> **Help wanted:** if you have ARC Raiders and can spare an evening, I'd love to play a few test raids with you.
> Say hi in the [Fluxer server](https://fluxer.gg/8OkAz5OZ). No setup knowledge needed: I host, you install
> [ARES-Launcher](https://github.com/NobodyByName/ARES-Launcher) and join.

## Getting started

### Requirements

| You need | Notes |
| --- | --- |
| 64-bit Linux or Windows | The [download](https://github.com/NobodyByName/ARES-Server/releases) brings its own .NET. On Linux it uses the packages `libicu` and OpenSSL 3 of your distribution; on Windows the [Visual C++ Redistributable](https://aka.ms/vs/17/release/vc_redist.x64.exe), which most games install. |
| MongoDB as a replica set | Keeps the players, [set up in step 2](#run-a-server). Tested with MongoDB 8.0. MongoDB 5.0 and newer need a CPU with AVX and can crash with an "illegal instruction" error on older processors; use MongoDB 4.4 there (the oldest version the driver supports) with a fresh data folder, since 4.4 cannot open one written by 8.0. The `mongosh` of the steps below is called `mongo` there. |
| **ARC Raiders, Steam build 27291732** | Only to extract game data; the server itself doesn't need the game. |
| Archive keys (pak, container and TOC key) | Not included: the `ipfs://` address for your game build is posted in the [Fluxer server](https://fluxer.gg/8OkAz5OZ). See [Archive keys](docs/game-data.md#archive-keys). |

### Run a server

This goes from the download to your first raid, with the server and the game on one computer.

> [!NOTE]
> There is no download yet: the first one comes with the first pre-release. Until then, [build the same folders
> yourself](#build-it-yourself) and go on with step 2.

1. **Download** the newest package from [Releases](https://github.com/NobodyByName/ARES-Server/releases) and unpack it:
   the `win-x64.zip` for Windows, the `linux-x64.tar.gz` for Linux. You get the folder `ARES-Server`, on Windows inside the
   folder you choose in **Extract All**. Open a terminal in `ARES-Server` (on Windows 11: right-click in the folder, **Open in
   Terminal**) and type the commands below there.

2. **Set up MongoDB**, the database that keeps your players. ARES needs it as a replica set, also with one server only.

   <details>
   <summary>On Windows</summary>

   1. Install [MongoDB Community Server](https://www.mongodb.com/try/download/community), version 8.0, package `msi`. Choose
      **Complete** and leave **Install MongoD as a Service** on. Then install the
      [MongoDB Shell](https://www.mongodb.com/try/download/shell), package `msi`.
   2. Open `C:\Program Files\MongoDB\Server\8.0\bin\mongod.cfg` in an editor that you started as administrator. Replace the
      line `#replication:` with these two:

      ```yaml
      replication:
        replSetName: rs0
      ```

   3. Restart MongoDB, in a terminal that you started as administrator: `Restart-Service MongoDB`
   4. Start the replica set, once, in a new terminal:

      ```sh
      mongosh --eval "rs.initiate({_id:'rs0',members:[{_id:0,host:'127.0.0.1:27017'}]})"
      ```

   </details>

   <details>
   <summary>On Linux, with Docker</summary>

   ```sh
   docker run -d --name ares-mongodb --restart unless-stopped -p 127.0.0.1:27017:27017 \
     --ulimit nofile=64000:64000 -v ares-mongodb:/data/db mongo:8.0 --replSet rs0 --bind_ip_all
   ```

   A few seconds later, start the replica set, once:

   ```sh
   docker exec ares-mongodb mongosh --eval "rs.initiate({_id:'rs0',members:[{_id:0,host:'127.0.0.1:27017'}]})"
   ```

   Without Docker, [install MongoDB](https://www.mongodb.com/docs/v8.0/administration/install-on-linux/), add the two lines from
   the Windows part to `/etc/mongod.conf`, restart `mongod`, and run the same `mongosh` command without `docker exec ares-mongodb`.

   </details>

3. **Extract the game data** from your game. `--game` is the folder that holds `PioneerGame`; it's only read. The address
   for `--keys` is posted in the [Fluxer server](https://fluxer.gg/8OkAz5OZ). It takes a minute or two
   ([details](docs/game-data.md#game-data)).

   Windows:

   ```powershell
   .\ARES-GameDataExtract\ARES-GameDataExtract.exe extract --game "C:\path\to\Arc Raiders" --keys "ipfs://<address>" --out ARES-Host\gamedata
   ```

   Linux:

   ```sh
   ./ARES-GameDataExtract/ARES-GameDataExtract extract --game "/path/to/Arc Raiders" --keys "ipfs://<address>" --out ARES-Host/gamedata
   ```

4. **Make your settings:** in the folder `ARES-Host`, copy `ares-host.conf.dist` to `ares-host.conf`. Open the copy and set
   `archive-keys-file` to the same address. Everything else can stay, and is explained in the file.

   ```
   archive-keys-file = "ipfs://<address>"
   ```

5. **Start ARES-Host:** `.\ARES-Host\ARES-Host.exe` on Windows, `./ARES-Host/ARES-Host` on Linux. The log shows
   `game data: loaded` and then `service: ARES-Host` when it's ready. If something is missing, the last lines
   say what. Leave the window open: closing it stops the server. ARES-Host starts ARES-Raid by itself.

6. **Create your account** in the same window. The password needs at least 8 characters.

   ```
   account create <name> <password>
   ```

7. **Play:** get [ARES-Launcher](https://github.com/NobodyByName/ARES-Launcher#download), add the server `127.0.0.1`, press
   **Play** and sign in. A new account starts with the game's own first raid. After it, pick a map in the main menu as usual.

**Let others join:** set these in `ares-host.conf` and start ARES-Host again. Players, you included, then add that address in
their launcher.

```
bind = 0.0.0.0
allow-network-clients = true
public-origin = http://<address of your server>:18080
```

Open TCP port 18080 and UDP ports 7777, 7778 and 18081 in the server's firewall, and forward them in your router for players
from the internet. With more raids at once (`raid-capacity`), each needs one more UDP port after 7777.

Change prices, loot and everything else in `content/` through [a folder of your own](docs/content-files/my-changes.md), next
to your `ares-host.conf`.

### Update

What is yours lies in `ARES-Host`, and no download holds it: `ares-host.conf`, `operator-token`, `gamedata/`, `my-changes/`,
`plugins/` and your logs. If you ever edited files in `content/`,
[move your values to `my-changes/`](docs/content-files/my-changes.md#good-to-know) first.

1. Stop ARES-Host: type `stop`.
2. Back up the database into a file, `ares-backup.archive`. With MongoDB in Docker, as above:

   ```sh
   docker exec ares-mongodb mongodump --db ares_host --archive > ares-backup.archive
   ```

   Otherwise use `mongodump` of the [MongoDB Database Tools](https://www.mongodb.com/docs/database-tools/installation/), which are
   an installation of their own on Windows:

   ```sh
   mongodump --db ares_host --archive=ares-backup.archive
   ```

3. Delete the folders `ARES-Raid`, `ARES-GameDataExtract` and `ARES-Host/content`. Then unpack the new download over the old
   folder: on Windows, choose the folder that holds `ARES-Server` in **Extract All**, and replace the files.
4. Extract the game data again, as in step 3 above: a newer ARES can read more from the game.
5. Start ARES-Host. If its log lists `missing settings`, these are new: copy them from `ares-host.conf.dist`.

> [!WARNING]
> Going back to an older version can lock players out: it refuses accounts that a newer one saved with something it doesn't
> know. So put the backup from before the update back too, while ARES-Host is stopped. What players did since then is lost.
> With Docker: `docker exec -i ares-mongodb mongorestore --drop --archive < ares-backup.archive`. Otherwise:
> `mongorestore --drop --archive=ares-backup.archive`. Then extract the game data again with the older version, and take settings
> it doesn't know out of `ares-host.conf`.

### Build it yourself

With the .NET 10 SDK (version in `global.json`) you can make the same three folders from the source. Go on with step 2 above,
in the folder `out`. To update, get the new source and publish again after step 3 of [Update](#update).

```sh
dotnet publish Host/src/Ares.Host -c Release -o out/ARES-Host
dotnet publish Raid/src/Ares.Raid -c Release -o out/ARES-Raid
dotnet publish GameDataExtract/src/Ares.GameDataExtract -c Release -o out/ARES-GameDataExtract
```

If you have a server in `out/host` and `out/raid` already, you can keep publishing to these. To move to the new folders, or to a
download, move your files from `out/host` to `ARES-Host`. Then empty `raid-executable` in your `ares-host.conf`, or Host goes on
starting the old Raid.

### Share a log

To show somebody a log, [make a copy without personal data](Host/README.md#sharing-a-log) first.

> [!WARNING]
> Game data is derived from the game. Keep it, and your key files, on your own servers and out of Git. Never
> distribute them.

## Documentation

| Doc | Covers |
| --- | --- |
| [Game data and archive keys](docs/game-data.md) | Key files, every extractor option, exit codes, servers without the game, checking it loaded. |
| [ARES content files](docs/content-files/README.md) | What you can change and how: stash, traders, loot, players, experience, ARC behaviour. [Your changes](docs/content-files/my-changes.md) survive updates. |
| [Plugins](docs/plugins.md) | Installing changes others made, and making your own plugin, with or without code. |
| [Content map](docs/content-map/README.md) | Status of every piece of game content, and how to update the map. |
| [`ares-host.conf.dist`](Host/ares-host.conf.dist) | Every Host option, with defaults. |

## ARES repositories

| Repository | What it is |
| --- | --- |
| **ARES-Server** | This repo: ARES-Host, ARES-Raid, the Structs library and ARES-GameDataExtract |
| [ARES-Launcher](https://github.com/NobodyByName/ARES-Launcher) | Player app: adds servers, signs in and starts the unmodified game |
| [ARES-Editor](https://github.com/NobodyByName/ARES-Editor) | Operator tool: everything in `content/` in a window, with a map's loot in 3D |

## Contributing

Contributions to the servers and to the standalone Structs library are welcome, from people and AI agents alike.
Start with [CONTRIBUTING.md](CONTRIBUTING.md): client integrity rules, architecture boundaries, workflow and checks.

## License

[GPL-3.0-or-later](LICENSE). Third-party material keeps its own licenses and notices
([Host](Host/THIRD-PARTY-NOTICES.txt), [Raid](Raid/THIRD-PARTY-NOTICES.txt)).
