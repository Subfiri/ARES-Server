# Structs

[Back to ARES-Server](../README.md) · [Contributing](../CONTRIBUTING.md)

ARC Raiders' formats and protocol as C# types, for the game build the [ARES-Server README](../README.md#requirements) names.
It is a library of its own: it uses no other ARES component and no packages, and touches no files, network or clock, so any
project can use it.

| Project | What is in it |
| --- | --- |
| `Ares.Structs.Core` | Reading and writing bits, vectors and rotations, how cooked assets store their values |
| `Ares.Structs.Net` | The game's Unreal network protocol, without anything of a particular class: `Session` (packets, bunches, handshake), `Control` (login), `Replication` (actors, properties, calls), `GameplayTags` |
| `Ares.Structs.Game` | What the game sends and stores: its classes, fields and calls, and its blackboards |
| `Ares.Structs.Backend` | The HTTP requests and replies of the game's backend |

In `Ares.Structs.Game`, most folders follow the game, such as `Characters`, `Inventory` or `Enemies` (the ARCs, one type
each, such as `TickArc`). The others build on these:

- `Pendulum`: the blackboards. A character's or ARC's state is one block of numbered slots, sent as changes from a state the
  client already has. `PendulumCodec` reads and writes them.
- `Replication`: the game's classes with their fields and calls (`GameReplication`), and their names.
- `Scripts`: the layouts of the game's script types, one long list.
- `GameNames` (in the root): game names code treats specially.

Members nobody has worked out yet are called `Unknown…`. A better name with evidence is a welcome contribution.
