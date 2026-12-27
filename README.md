> [!NOTE]
> **Fork of [NobodyByName/ARES-Server](https://github.com/NobodyByName/ARES-Server)** (all core architecture, protocol work, and original documentation belong to upstream).
> This fork tracks feature branches and PRs on top of upstream `main` (`fa3a2bc1`):
>
> - **Open upstream PRs (pushed to this fork):**
>   - [PR #6](https://github.com/NobodyByName/ARES-Server/pull/6) ([`pr/augment-tiers`](https://github.com/Subfiri/ARES-Server/tree/pr/augment-tiers)) — equip every augment tier
>   - [PR #7](https://github.com/NobodyByName/ARES-Server/pull/7) ([`pr/throwables`](https://github.com/Subfiri/ARES-Server/tree/pr/throwables)) — server-side throwables flight, fuse, and detonation state
>   - [PR #8](https://github.com/NobodyByName/ARES-Server/pull/8) ([`pr/map-conditions`](https://github.com/Subfiri/ARES-Server/tree/pr/map-conditions)) — enforce `Ceasefire` and enable it in the map condition rotation (marked `almost`; 4 others missing world actors; real-data tests wait on PR #6)
>   - [PR #9](https://github.com/NobodyByName/ARES-Server/pull/9) ([`pr/xbox-auth`](https://github.com/Subfiri/ARES-Server/tree/pr/xbox-auth)) — optional Microsoft Store / Xbox B2B license verifier, off by default, requires Partner Center credentials; 88/89 tests passed (1 pre-existing Windows path separator fail)
> - **Published branches (not yet submitted as upstream PRs):**
>   - [`pr/augment-skills`](https://github.com/Subfiri/ARES-Server/tree/pr/augment-skills) — Health Regen & Health Regen++ raid skills tested 14/14; 7 switched skills missing extracted data
> - **Related launcher fork:** [Subfiri/ARES-Launcher](https://github.com/Subfiri/ARES-Launcher) ([upstream PR #1](https://github.com/NobodyByName/ARES-Launcher/pull/1) — WinGDK / Xbox App detection and `GameLaunchHelper` launch support; currently untested live due to no AVX2 on the FX-8300 test machine).
> - Earlier PRs ([#2](https://github.com/NobodyByName/ARES-Server/pull/2) PvP damage, [#3](https://github.com/NobodyByName/ARES-Server/pull/3) weapon mods, [#4](https://github.com/NobodyByName/ARES-Server/pull/4) mod equipping) are closed.
>
> The original upstream README follows unchanged below.
<div align="center">

<img src="docs/ares-logo.svg" alt="ARES logo" width="96">

# ARES-Server

**Run your own ARC Raiders server: sign-in, parties, matchmaking and raids, for players with their own unmodified game.**

[![License: GPL-3.0-or-later](https://img.shields.io/badge/license-GPL--3.0--or--later-blue)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](global.json)
[![Game: ARC Raiders](https://img.shields.io/badge/game-ARC%20Raiders-738456)](#requirements)
[![Chat on Fluxer](https://img.shields.io/badge/chat-Fluxer-4641d9)](https://fluxer.gg/8OkAz5OZ)

<a href="https://nobodybyname.github.io/ARES-Server/content-map/"><img src="docs/content-map/overview.svg" alt="ARES content map: every map, ARC, item, mechanic and trader, coloured by status" width="820"></a>

[Content progress](#content-progress) · [How it fits together](#how-it-fits-together) · [Status](#status) · [Getting started](#getting-started) · [Documentation](#documentation) · [Contributing](#contributing)

</div>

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
  editor["ARES-Editor"] -. "edits loot" .-> files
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

## Status

| Area | State |
| --- | --- |
| Linux | ✅ Host and Raid run; one player signs in, reaches the main menu and raids the Dam |
| Windows | ✅ Built from source; Host and Raid run, one player reaches the main menu and raids the Dam |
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
| .NET 10 SDK | Version pinned in `global.json`. Building and testing need no game install. |
| MongoDB replica set | Host persistence and integration tests. Tested with MongoDB 8.0. MongoDB 5.0 and newer need a CPU with AVX and can crash with an "illegal instruction" error on older processors; use MongoDB 4.4 there (the oldest version the driver supports) with a fresh data folder, since 4.4 cannot open one written by 8.0. |
| **ARC Raiders, Steam build 27291732** | Only to extract game data; the server itself doesn't need the game. |
| Archive keys (pak, container and TOC key) | Not included: the `ipfs://` address for your game build is posted in the [Fluxer server](https://fluxer.gg/8OkAz5OZ). See [Archive keys](docs/game-data.md#archive-keys). |

### Run a server

1. **Extract the game data** from your install ([details](docs/game-data.md#game-data)):

   ```sh
   dotnet run --project GameDataExtract/src/Ares.GameDataExtract -- extract \
     --game "/path/to/Arc Raiders" \
     --keys "ipfs://<address posted for your game build>" \
     --out /path/to/gamedata
   ```

2. **Build Host and Raid:**

   ```sh
   dotnet publish Host/src/Ares.Host -c Release -o out/host
   dotnet publish Raid/src/Ares.Raid -c Release -o out/raid
   ```

3. **Configure Host:** copy `out/host/ares-host.conf.dist` to `out/host/ares-host.conf`, then set at least
   `archive-keys-file`, `game-data-dir`, the MongoDB URI, and `raid-executable` plus `session-control-token-file` for
   matchmaking. Every option is explained in the file.

4. **Start it:** run `out/host/ARES-Host`. The log shows `"game_data": "loaded"` when it's ready. Players then
   connect with [ARES-Launcher](https://github.com/NobodyByName/ARES-Launcher).

To show somebody a log, [make a copy without personal data](Host/README.md#sharing-a-log) first.

> [!WARNING]
> Game data is derived from the game. Keep it, and your key files, on your own servers and out of Git. Never
> distribute them.

## Documentation

| Doc | Covers |
| --- | --- |
| [Game data and archive keys](docs/game-data.md) | Key files, every extractor option, exit codes, servers without the game, checking it loaded. |
| [ARES content files](docs/content-files/README.md) | How to edit the `content/` files: stash, traders, loot, players, experience, ARC behaviour. |
| [Content map](docs/content-map/README.md) | Status of every piece of game content, and how to update the map. |
| [`ares-host.conf.dist`](Host/ares-host.conf.dist) | Every Host option, with defaults. |

## ARES repositories

| Repository | What it is |
| --- | --- |
| **ARES-Server** | This repo: ARES-Host, ARES-Raid, the Structs library and ARES-GameDataExtract |
| [ARES-Launcher](https://github.com/NobodyByName/ARES-Launcher) | Player app: adds servers, signs in and starts the unmodified game |
| [ARES-Editor](https://github.com/NobodyByName/ARES-Editor) | Operator tool: a map's loot containers in 3D and the server's loot content |

## Contributing

Contributions to the servers and to the standalone Structs library are welcome, from people and AI agents alike.
Start with [CONTRIBUTE.md](CONTRIBUTE.md): client integrity rules, architecture boundaries, workflow and checks.

## License

[GPL-3.0-or-later](LICENSE). Third-party material keeps its own licenses and notices
([Host/THIRD-PARTY-NOTICES.txt](Host/THIRD-PARTY-NOTICES.txt)).
