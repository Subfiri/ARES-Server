# ARES-Host

[Back to ARES-Server](../README.md) · [Contributing](../CONTRIBUTING.md)

The backend the game signs in to: accounts, the main menu, friends and parties, voice chat, the inventory and matchmaking.
It keeps players in MongoDB and starts a Raid process for each raid.

## Projects

| Project | What it does |
| --- | --- |
| `Ares.Host` | The process: options and `ares-host.conf` (`HostOptions` lists every option once), HTTP, the console and operator commands, and the Raid processes (`RaidProcesses`) |
| `Ares.Host.Services` | What the game asks for. Knows nothing of the command line or of processes |

## Inside `Ares.Host.Services`

| Folder | What is in it |
| --- | --- |
| `Routing` | `BackendRoutes`: every path the game and the launcher ask for, and what answers it. The place to start reading |
| `Accounts`, `Identity`, `Players` | Accounts, sign-in tokens, and the signed-in player |
| `Inventory` | The stash and loadout, traders, workshop, Scrappy, skills and experience. `InventoryStore` makes every change |
| `Matchmaking` | The maps on offer (`RaidScenarios`) and their map conditions, tickets, solo (`MatchmakingService`) and of a party (`PartyMatch`), and the running Raids (`RaidFleet`) |
| `Social`, `Voice` | Friends, blocks, parties and chat; voice rooms and their audio |
| `Persistence` | MongoDB |
| `Content` | What the game expects besides items to reach its menu: settings, level groups, a new player's defaults |
| `Plugins` | `HostPlugin`: what the code of a [plugin](../docs/plugins.md) can do in Host, and `HostPlugins`, which calls it |
| `Status`, `Telemetry` | Server information for launchers; the game's telemetry calls |
| `SharedLogs` | Copies of a log without personal data. `SharedLogFields` lists every field of the servers' logs and what it holds; a new field goes there |

## From queue to stash

1. `match/start` makes a ticket. The client then polls its status.
2. A poll freezes the loadout (`InventoryStore`) and asks `RaidFleet` for a place: in a running raid that still takes
   parties, or in a new one.
3. The client gets the Raid's address and plays there.
4. `InventoryReservationRecovery` asks Raid for results every two seconds. A result is saved first and only then confirmed
   to Raid, so asking again after a failure loses nothing. When Host stops, its Raids stop too, and with them the results
   not saved yet.

While a loadout is frozen, a menu change first settles the last raid. That is why inventory requests go through
`MatchmakingService` and not straight to `InventoryStore`.

## Sharing a log

A log holds the names, ids and addresses of everybody who played. Before you post one, make a copy without them:

- in Host's console, also while people play: `share-log` for the log Host writes (`log-file` in `ares-host.conf`), or
  `share-log <file>` for another one;
- without a running Host: `ARES-Host --share-log <file>`.

The copy is written next to the log, as `host-shared.log` for `host.log`, and replaces an earlier copy. Logs of older ARES
versions and of ARES-Raid work too, as long as they hold the events and not the text of the console.

Every start of Host is in the log with the `commit` it was built from, so whoever helps you can see which fixes you have. The
console shows it with `status`. It is `unknown` when you built ARES from downloaded sources and not from a Git clone.

| In the log | In the copy |
| --- | --- |
| Account names and ids | `player-1`, `player-2`: the same player has the same one through the whole copy, by name and by id |
| Addresses and ports | `address-1:port-1`; `127.0.0.1` and `0.0.0.0` stay |
| Ids of raids, parties and voice rooms | `id-1` |
| Folders of the server | `[folder]` |
| Texts that somebody typed or a player's game sent, and messages of errors | Only the words ARES knows; the others are `[hidden]` |
| Fields and lines ARES does not know | Left out, and counted in `hidden_fields` or marked with `hidden_line` |

Logs from before the servers wrote the id at a sign-in may give one player two made-up names, one for the name and one for
the id. A name that a second account took over after a rename counts as the first account's.

Everything else stays, such as when people played, on which map and what they did there. A text somebody typed may also keep
a name that is made of ordinary words only, if the log shows nowhere that it is one. So look through the copy before you post
it, and never post the log itself.
