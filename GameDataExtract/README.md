# ARES-GameDataExtract

[Back to ARES-Server](../README.md) · [Running it](../docs/game-data.md) · [Contributing](../CONTRIBUTING.md)

Reads an installed game and writes the game data files Host and Raid load. It only reads the install.

## How it works

`ExtractCommand` runs it: the global tables are read by `GlobalExtraction`, each map by `MapExtraction`. Below them, each
layer uses the one before it:

| Folder | What it does |
| --- | --- |
| `Archives` | Opens and decrypts the game's archives |
| `Packages`, `Registry`, `Scripts` | Cooked packages and what they import, the list of all assets, the layouts of script types |
| `Properties`, `Blueprints` | The values an object stores, with those it inherits from its class, and Blueprint functions |
| `Items`, `Loot`, `Enemies`, `Characters`, `Movement`, `Animations`, `Cosmetics`, `World` | One reader per table: finds the assets and turns them into the table's rows |
| `Collision`, `Bodies`, `Components`, `Landscape`, `Materials`, `Profiles`, `Cells` | A map's collision file. `CollisionExtractor` is where it starts |
| `Output` | Writes the files and the manifest |

A reader has to fail when something it needs is missing or does not decode, never fill in a guess: that way a game update
that moved something shows here and not in a raid. A map that cannot be read is reported and left out, and the others are
written. Collision and visibility blockers are the exception: components that do not decode are counted and listed at the end.

## Adding a table

1. The row type goes to [Structs](../Structs/) when it is a shape of the game, else to `Ares.Common.GameData`.
2. `Ares.Common.GameData` names the table (`GameTables`, or `MapTables` for one per map), lists its row type for JSON
   (`GameDataJsonContext`) and loads it (`GameDataContent`).
3. A reader here builds the rows, and `GlobalExtraction` or `MapExtraction` writes them.

Host and Raid then refuse game data without the new table, so operators have to extract again.
