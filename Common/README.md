# Common

[Back to ARES-Server](../README.md) · [Contributing](../CONTRIBUTING.md)

What more than one component needs. Something only one of them uses belongs in that component.

| Project | What is in it |
| --- | --- |
| `Ares.Common` | Command line, console, log, secret files, archive keys |
| `Ares.Common.Maps` | The map file formats: collision, air and ground navigation, visibility blockers |
| `Ares.Common.GameData` | The tables [ARES-GameDataExtract](../GameDataExtract/) writes: their names, loading and checks, and the row types that are no shape of the game's own |
| `Ares.Common.Game` | The [content files](../docs/content-files/README.md) (`Content`), and the rules built from them and the game data: items, loadouts, loot, ARCs, skills; the installed [plugins](../docs/plugins.md) (`Plugins`) |
| `Ares.Common.Control` | What Host and Raid say to each other: reservations and results (`AllocationContract.cs`), operator commands (`AdminContract.cs`), and the client Host calls Raid with |
| `Ares.Common.Control.Server` | The HTTP side of the same |
| `Ares.Common.Ipfs` | Loading the archive keys from a file, a URL or IPFS |

Game data and content are read and checked once, when a process starts. Nothing changes them afterwards.
