# Fork Content Map (Subfiri)

![Subfiri/ARES-Server fork content map](fork-content-map.svg)

_Visual treemap generated with upstream's `docs/content-map/map.js` layout and palette (102 tiles updated relative to upstream `8ba59a87`, including `#769` Reward Pass tracking items, `#770` Bully enrage/fire/self-destruct, `#771` DeadEye multi-target laser, and `#772` Noisemaker/SoundTrap; see also `#773` XP/score persistence IDs and `#774` `FEmbarkComponentSelection`)._ **[Open interactive map](https://subfiri.github.io/ARES-Server/fork-content-map/)**

This file is the fork-owned overlay tracking `Subfiri/ARES-Server` gameplay work, open PRs authored by `Subfiri` on `NobodyByName/ARES-Server`, merge-order stacks, verified `null`/absent game-data notes, paused cosmetic/UI extraction batches, and remaining upstream `Not implemented` gaps.

It lives outside `docs/content-map/` so future upstream syncs never conflict with upstream's generated content-map files.

- **Upstream base (`origin/main`):** `8ba59a87` (includes merged PRs `#30`, `#113`–`#118`, `#134`, `#138`, `#142`)
- **Fork `main` base:** `15fe3dfe` (docs synced after `26d79687`)
- **Live PR snapshot:** `2026-12-28` via `gh.exe` against `NobodyByName/ARES-Server` (`--author Subfiri --state open`)
- **Upstream map:** [`docs/content-map/README.md`](content-map/README.md)

## Gameplay Areas Overlay

### Deployables, Traps & Barriers

| PR | State | Branch | Summary |
| --- | --- | --- | --- |
| [#141](https://github.com/NobodyByName/ARES-Server/pull/141) | `SUCCESS` | `feat/extract-deployable-traps` | `DeployableTrapReader` + `deployable-traps.json` for 11 remaining deployable traps |
| [#174](https://github.com/NobodyByName/ARES-Server/pull/174) | `SUCCESS` | `feat/deployables-batch-1` | `Barricade`, `DoorBlocker`, `FlareTrap`, `Noisemaker`, `Deadline`, `WhiteFlag` definitions |
| [#176](https://github.com/NobodyByName/ARES-Server/pull/176) | `SUCCESS` | `feat/traps-tesla-zipline` | `Tesla Coil`, `LaserTrap` variants, and `Zipline` definitions |
| [#177](https://github.com/NobodyByName/ARES-Server/pull/177) | `SUCCESS` | `feat/firework-box-trap` | Extracted `RemoteTrap_FireworkBox` definitions |
| [#749](https://github.com/NobodyByName/ARES-Server/pull/749) | `PENDING` | `feat/wire-firework-box-trap` | Wire health-triggered deployable traps (Firework Box) |
| [#753](https://github.com/NobodyByName/ARES-Server/pull/753) | `PENDING` | `fix/extract-tesla-coil-trap` | Allow Tesla Coil trap without `Server_ActivationTriggerName` |
| [#755](https://github.com/NobodyByName/ARES-Server/pull/755) | `PENDING` | `feat/extract-door-blocker` | Read Door Blocker items (`UDoorBlockerItem`) |
| [#758](https://github.com/NobodyByName/ARES-Server/pull/758) | `PENDING` | `feat/laser-traps-lifecycle` | `WorldLaserTraps` lifecycle for 4 extracted laser traps |
| [#759](https://github.com/NobodyByName/ARES-Server/pull/759) | `PENDING` | `fix/extract-timed-mine-fx-handle` | Register `FEmbarkFXHandle` to unblock `DA_Item_TimedMine_Explosive` |
| [#762](https://github.com/NobodyByName/ARES-Server/pull/762) | `PENDING` | `feat/wire-tesla-coil-trap` | Wire Tesla Coil emitter trap with periodic zaps and self-damage |
| [#763](https://github.com/NobodyByName/ARES-Server/pull/763) | `PENDING` | `feat/raid-world-timed-mines` | `WorldTimedMines` lifecycle for `DA_Item_TimedMine_Explosive` |
| [#764](https://github.com/NobodyByName/ARES-Server/pull/764) | `PENDING` | `feat/world-door-blockers` | `WorldDoorBlockers` lifecycle for `DA_Item_DoorBlocker` |
| [#767](https://github.com/NobodyByName/ARES-Server/pull/767) | `PENDING` | `feat/raid-world-remote-flare-trap` | `WorldRemoteFlareTraps` lifecycle for `DA_Item_Deployable_RemoteFlareTrap` |

### Barricades & Ziplines

| PR | State | Branch | Summary |
| --- | --- | --- | --- |
| [#123](https://github.com/NobodyByName/ARES-Server/pull/123) | `SUCCESS` | `feat/deployables-barricades-ziplines` | Barricades and placed ziplines actors, bunches, and tests |
| [#748](https://github.com/NobodyByName/ARES-Server/pull/748) | `PENDING` | `feat/deployable-barricades-e2e` | Deployable barricades end-to-end (split from `#123`) |
| [#752](https://github.com/NobodyByName/ARES-Server/pull/752) | `PENDING` | `feat/placed-ziplines-e2e` | Player-placed ziplines end-to-end in `RaidWorld` (split from `#123`) |

### ARCs & Bosses

| PR | State | Branch | Summary |
| --- | --- | --- | --- |
| [#132](https://github.com/NobodyByName/ARES-Server/pull/132) | `PENDING` | `feat/stationary-arcs-hydra-frigate` | Hydra stationary ARC |
| [#151](https://github.com/NobodyByName/ARES-Server/pull/151) | `SUCCESS` | `fix/arc-retarget-after-down` | Drop unperceivable ARC targets and re-pick immediately |
| [#169](https://github.com/NobodyByName/ARES-Server/pull/169) | `PENDING` | `feat/courier-monolith-rose` | Extracted `Courier`, `Monolith`, and `Rose` enemy definitions |
| [#170](https://github.com/NobodyByName/ARES-Server/pull/170) | `SUCCESS` | `feat/vaporizer-snitch-onboarding` | Extracted `Vaporizer` and `Snitch Onboarding` definitions |
| [#751](https://github.com/NobodyByName/ARES-Server/pull/751) | `PENDING` | `feat/matriarch-gas-flashbang-smoke` | Extracted Matriarch (`Spearmint`) gas, flashbang, and smoke definitions |
| [#756](https://github.com/NobodyByName/ARES-Server/pull/756) | `PENDING` | `feat/raid-matriarch-special-attacks` | Matriarch gas, flashbang, and smoke attack state machines |
| [#757](https://github.com/NobodyByName/ARES-Server/pull/757) | `PENDING` | `feat/vaporizer-raid-wiring` | Decoded Vaporizer specs and runtime wrapper (stacked on `#170`) |
| [#766](https://github.com/NobodyByName/ARES-Server/pull/766) | `PENDING` | `fix/part-damage-event-callback` | Decode `FPartDamageEventCallback` as native delegate (unblocks `Bully` / `C_Tarragon_01`) |
| [#768](https://github.com/NobodyByName/ARES-Server/pull/768) | `PENDING` | `feat/arc-laser-procedural` | Support procedural activation patterns on ARC lasers (e.g., Vaporizer `FocusedBeam`) |

### Augment Skills & Abilities

| PR | State | Branch | Summary |
| --- | --- | --- | --- |
| [#126](https://github.com/NobodyByName/ARES-Server/pull/126) | `SUCCESS` | `feat/remaining-augment-skills` | Combined Emergency Smoke, Running Repair, and Cloud of Renewal augment skills |
| [#135](https://github.com/NobodyByName/ARES-Server/pull/135) | `SUCCESS` | `feat/augment-aux-grenade-slot` | Populate augment Auxiliary grenade slots in Host and Raid |
| [#429](https://github.com/NobodyByName/ARES-Server/pull/429) | `PENDING` | `feat/running-repair` | Support Running Repair for shield rechargers |
| [#750](https://github.com/NobodyByName/ARES-Server/pull/750) | `PENDING` | `feat/emergency-smoke` | Wire Emergency Smoke cloud trigger on shield break |
| [#754](https://github.com/NobodyByName/ARES-Server/pull/754) | `PENDING` | `feat/cloud-of-renewal` | Support Cloud of Renewal healing cloud on revive |

### Fallen Emperor Interior, World Lifts & Maps

| PR | State | Branch | Summary |
| --- | --- | --- | --- |
| [#125](https://github.com/NobodyByName/ARES-Server/pull/125) | `DRAFT` / `PENDING` | `feat/fallen-emperor-interior` | Read loot, traversal, and power actors in placed levels |
| [#133](https://github.com/NobodyByName/ARES-Server/pull/133) | `DRAFT` / `PENDING` | `feat/map-lifts-platforms` | Lifts and moving platforms foundation |
| [#157](https://github.com/NobodyByName/ARES-Server/pull/157) | `SUCCESS` | `feat/extractor-map-rule-sources` | Support `MapRuleSources` in `inspect` command |
| [#162](https://github.com/NobodyByName/ARES-Server/pull/162) | `SUCCESS` | `feat/practice-range-extract` | Support `PracticeRangeArray` level-instance map extraction |
| [#166](https://github.com/NobodyByName/ARES-Server/pull/166) | `SUCCESS` | `feat/practice-range-extraction-details` | Practice Range metro extraction details and turret constants |
| [#167](https://github.com/NobodyByName/ARES-Server/pull/167) | `SUCCESS` | `feat/fallen-emperor-hazards` | Fallen Emperor hazard definitions |
| [#760](https://github.com/NobodyByName/ARES-Server/pull/760) | `PENDING` | `feat/fallen-emperor-raid-runtime` | Wire `LI_Walker_01_Int_04` trap and lift CDO defaults into Raid runtime |

### Core Gameplay, Progression & Codex

| PR | State | Branch | Summary |
| --- | --- | --- | --- |
| [#24](https://github.com/NobodyByName/ARES-Server/pull/24) | `SUCCESS` | `pr/raid-validation` | Configurable movement and shot validation |
| [#40](https://github.com/NobodyByName/ARES-Server/pull/40) | `SUCCESS` | `fix/gunfire-shot-window` | Align bullet commit frame and widen shot match window |
| [#43](https://github.com/NobodyByName/ARES-Server/pull/43) | `SUCCESS` | `fix/heavy-landing-unsettled` | Keep character unsettled while heavy landing ticks remain |
| [#119](https://github.com/NobodyByName/ARES-Server/pull/119) | `SUCCESS` | `feat/raider-ammo-boxes` | Serve raider ammo boxes and android lids |
| [#124](https://github.com/NobodyByName/ARES-Server/pull/124) | `SUCCESS` | `feat/husk-graveyard` | Enable Husk Graveyard condition with shocking husks |
| [#127](https://github.com/NobodyByName/ARES-Server/pull/127) | `SUCCESS` | `feat/uncovered-caches` | Add Uncovered Caches condition and unstable cache lifecycle |
| [#129](https://github.com/NobodyByName/ARES-Server/pull/129) | `SUCCESS` | `feat/remaining-throwables` | Timed stun, impact throwables, and blast pushback |
| [#136](https://github.com/NobodyByName/ARES-Server/pull/136) | `SUCCESS` | `feat/appearance-missing-63` | Expose all 63 missing emotes in Raid and Host |
| [#140](https://github.com/NobodyByName/ARES-Server/pull/140) | `SUCCESS` | `feat/remaining-core-gadgets` | Wire binoculars into `GadgetCatalog` with 10/s drain |
| [#143](https://github.com/NobodyByName/ARES-Server/pull/143) | `SUCCESS` | `feat/birds-scared-by-impacts` | Scare birds on explosions, landings, and big impacts |
| [#145](https://github.com/NobodyByName/ARES-Server/pull/145) | `SUCCESS` | `fix/pings-dead-raider-voice` | Dead-raider ping identity and non-squad global ping voice lines |
| [#146](https://github.com/NobodyByName/ARES-Server/pull/146) | `SUCCESS` | `feat/tracker-rounds-mark` | Mark hit ARCs and players with Tracker Rounds (`TaggingTime`) |
| [#147](https://github.com/NobodyByName/ARES-Server/pull/147) | `SUCCESS` | `feat/extractor-landing-damage-collision` | Landing damage and walking-ARC collision for extractors/probes |
| [#148](https://github.com/NobodyByName/ARES-Server/pull/148) | `SUCCESS` | `feat/multiprobe-landing-knockback` | Knock back raiders and clear mines on MultiProbe capsule landing |
| [#149](https://github.com/NobodyByName/ARES-Server/pull/149) | `SUCCESS` | `feat/fossilized-lightning-glow` | Attach Fossilized Lightning glow component when configured |
| [#152](https://github.com/NobodyByName/ARES-Server/pull/152) | `SUCCESS` | `fix/raider-hatch-map-ping` | Resolve raider hatch targets for map pings |
| [#153](https://github.com/NobodyByName/ARES-Server/pull/153) | `SUCCESS` | `feat/defeat-finalize-inventory` | Populate real loadout data on defeat (`ClientFinalizeInventory`) |
| [#154](https://github.com/NobodyByName/ARES-Server/pull/154) | `SUCCESS` | `feat/incendiary-fire-spread` | Extracted incendiary fire-spread launcher definitions |
| [#155](https://github.com/NobodyByName/ARES-Server/pull/155) | `SUCCESS` | `feat/extraction-finalize-inventory` | Populate real loadout data on extraction (`ClientFinalizeInventory`) |
| [#156](https://github.com/NobodyByName/ARES-Server/pull/156) | `SUCCESS` | `feat/patrol-car-door` | Cover extracted patrol car door and weapon case open delay |
| [#158](https://github.com/NobodyByName/ARES-Server/pull/158) | `SUCCESS` | `feat/harvester-core-shockwave` | Extracted Harvester Core venting and heat parameters |
| [#159](https://github.com/NobodyByName/ARES-Server/pull/159) | `SUCCESS` | `feat/trigger-nade` | Trigger 'Nade remote detonation defaults |
| [#160](https://github.com/NobodyByName/ARES-Server/pull/160) | `SUCCESS` | `feat/impact-blast-throwables` | Verified damaging impact grenades |
| [#161](https://github.com/NobodyByName/ARES-Server/pull/161) | `SUCCESS` | `feat/homing-grenades` | Extracted homing, scatter, and comet grenade definitions |
| [#163](https://github.com/NobodyByName/ARES-Server/pull/163) | `SUCCESS` | `feat/lure-tagging-grenades` | Lure, tagging, firecracker, and tether throwables |
| [#164](https://github.com/NobodyByName/ARES-Server/pull/164) | `SUCCESS` | `feat/impact-push-throwables` | Snowball, VolcanicRock, and CrashPad throwables |
| [#165](https://github.com/NobodyByName/ARES-Server/pull/165) | `SUCCESS` | `feat/cloud-gas-grenades` | Smoke and gas grenade definitions |
| [#168](https://github.com/NobodyByName/ARES-Server/pull/168) | `SUCCESS` | `feat/heavy-fuze-pushback` | Heavy Fuze Grenade pushback and fuse definitions |
| [#171](https://github.com/NobodyByName/ARES-Server/pull/171) | `SUCCESS` | `feat/world-loot-containers` | Extracted world loot container definitions |
| [#172](https://github.com/NobodyByName/ARES-Server/pull/172) | `SUCCESS` | `feat/map-interactables-batch-1` | Terminal, breaker switch, and extraction point definitions |
| [#173](https://github.com/NobodyByName/ARES-Server/pull/173) | `SUCCESS` | `feat/weapons-mods-batch-1` | Tracker Rounds weapon, Heavy Shield, and mod definitions |
| [#175](https://github.com/NobodyByName/ARES-Server/pull/175) | `SUCCESS` | `feat/consumables-batch-1` | Extracted healing and stamina consumable definitions |
| [#178](https://github.com/NobodyByName/ARES-Server/pull/178) | `SUCCESS` | `feat/gadgets-batch-3` | Camera, BasicCamera, MetalDetector, and integrated item definitions |
| [#179](https://github.com/NobodyByName/ARES-Server/pull/179) | `SUCCESS` | `feat/gadgets-batch-2` | Photoelectric Cloak, Descender, FlameSpray, TetherGun, GrapplingHook definitions |
| [#180](https://github.com/NobodyByName/ARES-Server/pull/180) | `SUCCESS` | `feat/augments-instruments-batch-1` | T3/T4 augment and instrument gadget definitions |
| [#765](https://github.com/NobodyByName/ARES-Server/pull/765) | `PENDING` | `feat/rounds-extracted` | Track and project `RoundsExtracted` for Codex player stats |

### Schemas & Extractor Fixes

| PR | State | Branch | Summary |
| --- | --- | --- | --- |
| [#150](https://github.com/NobodyByName/ARES-Server/pull/150) | `SUCCESS` | `fix/schema-physics-spread` | Include `APreloadableEmbarkActor` native base in `ItemAssetSchemas.Natives` |
| [#753](https://github.com/NobodyByName/ARES-Server/pull/753) | `PENDING` | `fix/extract-tesla-coil-trap` | Allow Tesla Coil trap without `Server_ActivationTriggerName` |
| [#755](https://github.com/NobodyByName/ARES-Server/pull/755) | `PENDING` | `feat/extract-door-blocker` | Read Door Blocker items (`UDoorBlockerItem`) |
| [#759](https://github.com/NobodyByName/ARES-Server/pull/759) | `PENDING` | `fix/extract-timed-mine-fx-handle` | Register `FEmbarkFXHandle` to unblock `DA_Item_TimedMine_Explosive` |
| [#761](https://github.com/NobodyByName/ARES-Server/pull/761) | `PENDING` | `feat/constructable-gameplay-effect` | Support `ConstructableGameplayEffect` in `GameplayEffectSchemas` |
| [#766](https://github.com/NobodyByName/ARES-Server/pull/766) | `PENDING` | `fix/part-damage-event-callback` | Decode `FPartDamageEventCallback` as native delegate (`NativeLayout.Delegate`) |

## Recommended Merge Order / Stacking Map

1. **Finalize inventory:** `#153 → #155` (defeat loadout finalization → extraction loadout finalization)
2. **Fallen Emperor:** `#125` *(draft)* → `#760` → rebase `#167` (placed level actors → `LI_Walker_01_Int_04` Raid runtime defaults → hazard definitions)
3. **Deployable traps stack:** `#141 → #749 / #753 / #755 / #758 / #759 / #762 / #763 / #764 / #767`
   - Pairings: `#753 → #762` (Tesla Coil), `#755 → #764` (Door Blocker), `#759 → #763` (Timed Mine)
4. **Matriarch special attacks:** `#751 → #756` (extracted gas/flashbang/smoke definitions → Raid attack state machines)
5. **Vaporizer & ARC lasers:** `#170 → #757` (definitions → Raid runtime wrapper; pairs with `#768` procedural ARC laser activation patterns)
6. **Bully weakpoints & enrage:** `#766 → Bully` (`FPartDamageEventCallback` delegate decoding unblocks `C_Tarragon_01` 4 leg chain destructions and head-break enrage trigger)
7. **Split PR choices (pick one path, avoid double-merging):**
   - Barricades & ziplines: `#123` (combined) vs `#748` + `#752` (split e2e)
   - Augment skills: `#126` (combined) vs `#750` + `#754` + `#429` (split)

## Verified `null` / Absent Game-Data Notes

No constants are invented for absent or undecoded fields:

- **`MatriarchSmoke` (`#751` / `#756`):** 4 fields remain `null` (`ProjectileRadius`, `MuzzleSpeed`, `CloudRadius`, `CloudDurationSeconds`) because `GA_Spearmint_Smoke` returned no CDO overrides. Smoke state activations emit `MuzzleSocket: null`, `HasBallisticData: false`, and `HasCloudData: false` without spawning a projectile or cloud.
- **`Courier`, `Monolith`, `Rose` (`#169`):**
  - `PerceptionRange` (`ConstructablePerceptionServiceConfig`) remains `null`.
  - `BarrageCount` (`GA_Rose_Barrage` / `IntVector2`) was `null` in `#169` (later decoded as `Rose.BarrageCount=16` in fork README notes).
  - `CooldownSeconds` (`GE_Monolith_SpiralMineCooldown` and `GE_Monolith_StunPlayer`) remains `null` in `#169`; `#761` adds `ConstructableGameplayEffect` support. `Rose.CooldownSeconds` is absent in `SM_Rose_BarrageCapability`.
- **`SoundTrap` (`DA_Item_Deployable_SoundTrap`) & `WhiteFlag` (`DA_Item_WhiteFlag`) (`#141` / `#174`):** Absent/undecoded properties are left explicitly `null` (no invented defaults).
- **`DA_HeavyDroneLaser_AI`:** Unmapped float fields remain undecoded pending verified layout.

## Paused `/Game/Pioneer/` `DA_*` Cosmetic/UI Extraction Folders

Extraction batch PRs for cosmetic/UI folders are currently paused (total: **97** open PRs):

| Folder | Branch Pattern | Open PRs | Range |
| --- | --- | ---: | --- |
| `Items/Characters` | `items-characters-batch-*` | 14 | `#624`–`#747` |
| `Characters/Assets` | `characters-assets-batch-*` | 15 | `#628`–`#744` |
| `InventoryAssets/LoadoutFrames` | `inventory-loadoutframes-batch-*` | 32 | `#532`–`#745` |
| `UI/MetaData` | `ui-metadata-batch-*` | 36 | `#460`–`#746` |

## Remaining Upstream `Not implemented` Gaps

Exact row counts scanned from `docs/content-map/categories/*.md` at upstream `8ba59a87` (**385** `Not implemented` entries total across 13 categories; 0 in `blueprints.md`, `items.md`, `traders-npcs.md`, `weapons-gear.md`, and `workshop.md`):

| Category File | `Not implemented` | Notable Items / Fork Coverage |
| --- | ---: | --- |
| `outpost.md` | 121 | Outpost & Research Stations (not yet implemented) |
| `codex.md` | 92 | Stats (`Rounds extracted` covered by `#765`), round history, rank, codex unlocks |
| `appearance.md` | 63 | 63 missing emotes (covered by `#136`) |
| `quests.md` | 27 | POI quest areas not yet tied to trader quests |
| `world-objects.md` | 26 | Harvestable flora & miscellaneous interactive props |
| `events.md` | 15 | Live events and event currencies |
| `core-mechanics.md` | 12 | `Uncovered Caches` (`#127`), `Husk Graveyard` (`#124`), plus macro meta-systems: `Feats`, `Amplified research`, `Expeditions`, `Outpost`, `Projects`, `Trials`, `Store`, `Reward Pass`, `Codex`, `Mail` |
| `maps.md` | 7 | `Inside the fallen Emperor` (`#125` / `#167` / `#760`), `Practice Range` (`#162` / `#166`), `Onboarding`, `Riventides Frigate Overcast` |
| `arc-enemies.md` | 6 | `Snitch (Onboarding)` (`#170`), `Vaporizer` (`#170` / `#757`), `Hydra` (`#132`), `ARC Reclaimer`, `ARC Turbine`, `Frigate Cannon` |
| `projects.md` | 6 | Sheltered Retreat, Trophy Display, Soul's Offering, Expedition project/reward/stash |
| `store-reward-pass.md` | 6 | Raider Tokens & Reward Pass points |
| `skill-tree-levels.md` | 4 | `Sure-Footed Scrambler` (steep-slope scrambling, still open); `Emergency Smoke` (`#126` / `#750`), `Running Repair` (`#126` / `#429`), `Cloud of Renewal` (`#126` / `#754`) |
| `blueprints.md` | 0 | — |
| `items.md` | 0 | — |
| `traders-npcs.md` | 0 | — |
| `weapons-gear.md` | 0 | — |
| `workshop.md` | 0 | — |

## CI & Lint Sweep Summary

Live snapshot of all open PRs authored by `Subfiri` on `NobodyByName/ARES-Server`:

| Metric | Count |
| --- | ---: |
| Total open PRs (`#24`–`#768`) | 641 |
| Draft PRs (`#125`, `#133`) | 2 |
| `SUCCESS` | 172 |
| `PENDING` | 287 |
| `FAILURE` | 182 |
