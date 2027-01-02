# Changelog

What changed for operators in each ARES-Server release, newest first. Versions are release dates with a counter
(`YYYYMMDDNN`). Downloads are on the [Releases](https://github.com/NobodyByName/ARES-Server/releases) page.

## Unreleased

The first packaged release of ARES-Server. Until now you had to build it yourself.

### Added

- **Downloads for Windows and Linux** with ARES-Host, ARES-Raid and ARES-GameDataExtract. They bring their own .NET. The
  [README](README.md#run-a-server) goes from the download to your first raid.
- ARES-Host finds the ARES-Raid of the download by itself and makes its own `operator-token`. `raid-executable` and
  `session-control-token-file` can stay empty.
- ARES-Host also finds the `ares-host.conf` next to it when you start it from another folder, and looks for the game data in
  `gamedata` next to that file.
- **Expeditions:** players build a caravan, leave with everything they have and start over with a new Raider and lasting rewards.
  They are off, as in the official game: `event on Expeditions` in the console opens them, and
  [the docs](docs/content-files/expeditions.md) say what a departure takes.
- **Seeker Grenade, Wolfpack and Comet Igniter:** raiders can throw them, and their missiles fly. They need game data extracted
  with this version. [`thrown-missiles.json`](docs/content-files/players.md#missiles-of-throwables) sets what the game leaves open.
- **The ARC Turbine** floats over five of the maps, lands, lays mines and throws lightning. It needs game data extracted with this
  version; without, raids do without it. [`arcs/turbine.json`](docs/content-files/arc-movement.md#floating) sets how it moves.
- **The ARC Reclaimer** comes with the ARC Frigate, flies between the ground and the ship and takes raiders along. It needs game data
  extracted with this version. [`arcs/reclaimer.json`](docs/content-files/arc-movement.md#docking-at-the-frigate) sets how many come and
  how they fly.

### Changed

- ARES-Host refuses to start when MongoDB runs without a replica set, and says what to do. Before, it started, and
  raids, friends and parties failed later.
- When ARES-Host can't start, its reason stays on the screen. In a terminal it vanished before, for example when MongoDB
  wasn't running.
- Security lockers have a [loot pool](docs/content-files/loot.md) of their own, `SecurityLockers`. What you changed in
  `RaiderWeapons` no longer reaches them: put it into `SecurityLockers` too.

### Good to know

- You built ARES yourself until now? [Move your files](README.md#build-it-yourself) to the folders of the download, and empty
  `raid-executable`, or ARES-Host goes on starting your old ARES-Raid.
- Back up your database before an update. An older ARES-Host refuses accounts that a newer one saved with something it
  doesn't know.
- The download for Windows has not been tried yet. If you do, please tell in an
  [issue](https://github.com/NobodyByName/ARES-Server/issues) how it went.
