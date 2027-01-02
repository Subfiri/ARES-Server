# Playable ARCs and Bot Raiders (Base Infrastructure)

[Back to Plugins](plugins.md)

This document describes the minimal, opt-in server-side foundation in `Ares.Raid.World` for **Bot Raiders** (with emotes) and **Playable ARCs**. Normal player spawning, squad accounting, extraction, and unpossessed ARC AI loops are unchanged.

## Bot Raiders

Bot raiders live in `Ares.Raid.World.Players` (`BotRaider`, `BotRaiderPose`, `BotRaiderController`) with lifecycle methods on `RaidWorld` (`RaidWorld.BotRaiders.cs`). They are tracked separately from `RaidWorld.Players` so squad sizes, party indices, `MaxPlayers`, and `RaidWorld.Ended` never include or crash on synthetic bots.

### Public API

- `RaidWorld.BotRaiders` — snapshot of active `BotRaider` instances.
- `RaidWorld.BotRaider(long botId)` — lookup by synthetic id (negative ids `-1`, `-2`, … are assigned by default).
- `RaidWorld.SpawnBotRaider(string name, Vector3D location, Rotator rotation = default, BotRaiderController? controller = null, long? id = null)` — adds a bot raider and invokes `controller.OnSpawned`. Rejects blank names, id `0`, or ids colliding with a real player or active bot.
- `RaidWorld.DespawnBotRaider(long botId)` — removes the bot, marks `Despawned = true`, and invokes `controller.OnDespawned`.
- `RaidWorld.SetBotRaiderPose(long botId, BotRaiderPose pose)` — updates position, rotation, velocity, stance, and locomotion mode.
- `RaidWorld.TriggerBotRaiderEmote(long botId, EmoteDefinition emote, EmoteQuickReplyState quickReply = EmoteQuickReplyState.None, double? now = null)` — updates `BotRaider.Emote` using the same `PlayerEmote` state transitions as real players (incrementing `Activation`, flipping `DirtyFlag`, stamping `ServerTimeStamp`, and setting `EndsAt` for timed emotes).
- `RaidWorld.EndBotRaiderEmote(long botId)` — ends an active emote on the bot.
- `BotRaiderController` — abstract lifecycle base class with virtual `OnSpawned`, `OnTick`, and `OnDespawned` hooks driven by `RaidWorld.Tick(now)`.

### Current Limitations

- **Server-side state only:** Bot raiders are not yet replicated as observed player pawns (`PlayerObserved` / actor channels). Clients will not see a bot mesh, movement, or emote animations until dedicated bot replication channels and pawn exports are wired up.
- **No inventory, vitals, or weapon simulation:** `BotRaider` intentionally excludes `RaidPlayer` connection state, inventory, and party profiles to keep the base layer lightweight and safe.

## Playable ARCs

ARC possession bindings live in `Ares.Raid.World.Enemies` (`ArcPossession`, `WorldArcs.Possession.cs`) with convenience wrappers on `RaidWorld` (`RaidWorld.PlayableArcs.cs`). Each living ARC can be possessed by at most one player id, and each player id can possess at most one ARC.

### Public API

- `WorldArcs.Possessions` — snapshot of active `ArcPossession` records.
- `WorldArcs.Possess(WorldArc arc, long playerId, double now)` / `RaidWorld.PossessArc(long playerId, WorldArc arc)` — binds a player id to a living ARC (idempotent for the same pair; returns `null` when refused).
- `WorldArcs.Release(WorldArc arc)` / `RaidWorld.ReleaseArc(WorldArc arc)` — releases possession on an ARC.
- `WorldArcs.ReleasePlayer(long playerId)` / `RaidWorld.ReleaseArc(long playerId)` — releases any ARC possessed by a player id (also called automatically by `RaidWorld.ReleaseHolds`).
- `WorldArcs.PossessionOf(WorldArc arc)` / `RaidWorld.ArcPossessor(WorldArc arc)` — inspects the active owner of an ARC.
- `WorldArcs.PossessionBy(long playerId)` / `RaidWorld.PossessedArc(long playerId)` — inspects the ARC owned by a player id.
- `WorldArcs.IsPossessed(WorldArc arc)` / `RaidWorld.IsArcPossessed(WorldArc arc)` — checks whether an ARC is currently possessed.

### Current Limitations

- **AI sensing pause only:** Possessed ARCs skip autonomous sensing in `WorldArcs.Sense`. Movement/control routing from client inputs to an ARC's body, weapon firing triggers, and camera/UI possession on the unmodified game client are not implemented yet.
- **No client pawn re-possession:** The stock client expects its own raider pawn on `ChannelLayout.Pawn`; controlling an ARC directly in the client requires either client-side support or server-driven input/camera forwarding.
