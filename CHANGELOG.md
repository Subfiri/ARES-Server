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

### Changed

- ARES-Host refuses to start when MongoDB runs without a replica set, and says what to do. Before, it started, and
  raids, friends and parties failed later.
- When ARES-Host can't start, its reason stays on the screen. In a terminal it vanished before, for example when MongoDB
  wasn't running.

### Good to know

- You built ARES yourself until now? [Move your files](README.md#build-it-yourself) to the folders of the download, and empty
  `raid-executable`, or ARES-Host goes on starting your old ARES-Raid.
- Back up your database before an update. An older ARES-Host refuses accounts that a newer one saved with something it
  doesn't know.
- The download for Windows has not been tried yet. If you do, please tell in an
  [issue](https://github.com/NobodyByName/ARES-Server/issues) how it went.
