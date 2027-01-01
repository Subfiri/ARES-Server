# Fork Content Map (Subfiri)

![Subfiri/ARES-Server fork content map](fork-content-map.svg)

_Visual treemap generated with upstream's `docs/content-map/map.js` layout and palette (2,373 entries). Status breakdown: `done`: 133, `almost`: 969, `working`: 330, `present`: 858, `missing`: 83 (`Weapons & gear`: 39 `done` + 140 `almost`, 0 `working`/`present`/`missing`)._ **[Open interactive map](https://subfiri.github.io/ARES-Server/fork-content-map/)**

This file is the fork-owned overlay tracking `Subfiri/ARES-Server` gameplay work, merged upstream PRs, active Wave #1–#4 / Wave #5 fork PRs and branches, merge-order stacks, verified `null`/absent game-data notes, paused cosmetic/UI extraction batches, and remaining upstream `Not implemented` gaps.

It lives outside `docs/content-map/` so future upstream syncs never conflict with upstream's generated content-map files.

- **Upstream sync base (`fork/main`):** `7f90d427` (merged upstream `1aa3f659` + 216 PRs merged on GitHub incl. `#246`–`#248` + 7 fork PRs & 6 upstream unmerged PRs merged locally)
- **Snapshot date:** `2027-01-01`
- **Upstream map:** [`docs/content-map/README.md`](content-map/README.md)

## Weapons & Gear Completion Sweep (`#246`–`#248`, 2027-01-01)

- **`#246` (`24679557`)** — Replicated weapon mod visuals (`ContainedModVisualIndices`, handle 34) on dropped weapon pickups (`PickupTests` 13/13, `WeaponModHandoffTests` 10/10). Promotes `weapon-mods` core mechanic and all 38 weapon mods to `done`.
- **`#247` (`71e186c5`)** — Applied Raider Tool swings and weapon bashes to the struck ARC hull part from `ArcHull.Meet` (with `StandingPart` broken-part redirection and `FramePartId` fallback for non-hull ARCs; all `*Melee*` tests passed). Promotes `melee` core mechanic and Raider Tool to `done`.
- **`#248` (`7f90d427`)** — Added end-to-end `ScriptedPlayer` equip charge-up tests across Light (40 HP), Medium (70 HP), and Heavy (90 HP) shields (`PlayerHealingTests` 13/13, `ShieldTests` 27/27). Promotes all 3 shields to `almost` (waiting only on `durability`).
- **Weapons & gear factual breakdown (179 items):** 39 `done` (38 Weapon mods + 1 Melee Raider Tool), 140 `almost` (115 Firearms, 6 Ammunition, 3 Shields, 16 Augments — own behaviour implemented & tested, waiting only on shared core mechanics), 0 `working`, 0 `present`, 0 `missing`.

## Upstream Sync, Audit Bug Fixes & Unmerged PRs Merged (`#211`–`#233` + Upstream `#945`/`#947`–`#950`/`#956`, 2026-12-31)

- **Fork main base:** `a7bf2c54` (upstream `1aa3f659` + **213 PRs merged on GitHub**, **7 fork PRs merged locally** [`#52`, `#221`, `#228`–`#232`], and **6 upstream unmerged PRs merged locally** [`#945`, `#947`–`#950`, `#956`]; **12 PRs open**: `#234`–`#245`)
- **Merged on GitHub (`#211`–`#220`, `#222`–`#227`, `#233`):**
  - `#211`–`#220`, `#222`–`#227` — hardening guards and synthetic test coverage across Common, Content, Host, and Raid.
  - `#233` (`56717406`) — synced 75 upstream `origin/main` commits (`c565a688`: Outpost, Projects, Reward Passes, Amplified Research, Onboarding raid, Codex, Weapon Skins, Frigate weak points, healing others) + resolved 20 audited throwable, deployable, raid, and host bugs (`bfc2608b`, `06dd894a`).
- **Merged locally from fork PRs (`#221`, `#228`–`#232`):**
  - `#221` (`a6e338a3`), `#228` (`e5b4a61c`), `#229` (`09d18fae`), `#230` (`2786b74e`), `#231` (`c38043d0`), `#232` (`86f9dfba`) — cloud holes/smoke guards, ARC spawner tests, death/grappling/vault guards, beam/windup guards, content null guards, and voice ticket/RTP guards.
- **Merged locally from upstream unmerged PRs (6 PRs) + alignment (`a7bf2c54`):**
  - [`NobodyByName/ARES-Server#945`](https://github.com/NobodyByName/ARES-Server/pull/945) (`b72b7a50`) — Store: Raider Tokens, bundles, and Premium Pass.
  - [`NobodyByName/ARES-Server#947`](https://github.com/NobodyByName/ARES-Server/pull/947) (`eb7cb217`, `59e0075b`) — Count items crafted at stations in player statistics & swap station/raid craft IDs.
  - [`NobodyByName/ARES-Server#948`](https://github.com/NobodyByName/ARES-Server/pull/948) (`8b91accb`) — Raiders eat apricots, lemons, olives, and prickly pears.
  - [`NobodyByName/ARES-Server#949`](https://github.com/NobodyByName/ARES-Server/pull/949) (`201d93f0`) — Trials: weeks, stars, ranks, and seasons.
  - [`NobodyByName/ARES-Server#950`](https://github.com/NobodyByName/ARES-Server/pull/950) (`9152c3f1`) — Live events: Flickering Flames on and off, by hand or by date.
  - [`NobodyByName/ARES-Server#956`](https://github.com/NobodyByName/ARES-Server/pull/956) (`3ea89754`) — Raiders use Agave Juice and Fruit Mix.
- **Open standalone upstream issue-fix PRs on `Subfiri/ARES-Server` (12 PRs):**
  - `#234` (`#920` project completion), `#235` (`#927` ARC grenade detonation alerts), `#236` (`#796` bird flocks scared by drops/debris), `#237` (`#925` emote rate-limiting), `#238` (`#923` selfie emote replication), `#239` (`#931` extraction/MultiProbe ping targets), `#240` (`#910` onboarding loose item sockets), `#241` (`#858` ARC Probe/extractor touchdown damage & knockback), `#242` (`#921` refuse forbidden free loadouts), `#243` (`#937` ControlFailure on graceful stop), `#244` (`#924` prune dropped/consumed held items), `#245` (`#912` preset `AccountCreatedSeen`).

## Hardening & Synthetic Tests Sweep Merged (`#139`, `#143`–`#210`, 2026-12-30)

- **Fork main base:** `1bc77eef` (upstream `b4506f33` + **196 PRs merged on GitHub**, plus `#52` merged locally at `c85056af`; open queue continuing from `#211`)
- **Merged in this sweep (69 PRs, all squash-merged into `Subfiri/ARES-Server:main`):**
  - `#139` (`40e7f43d`) — fix(raid): ЁЯРЫ guard gadget power drain/spend and weapon switch timer underflow
  - `#143` (`4ba2abec`) — fix(raid): ЁЯРЫ guard non-finite revive, stamina, and slide-steering inputs
  - `#144` (`f1f84a78`) — test(raid,host): тЬЕ Add synthetic coverage for Leaper walker profile, carryable rest, and emote defaults
  - `#145` (`e7706ff7`) — fix(common): ЁЯРЫ Guard FreeLoadoutContent, RollKit weight overflow, and negative WorkshopContent.ShownSlot
  - `#146` (`487e5936`) — fix(host): ЁЯРЫ Guard store cost overflow/negative prices and reward pass XP cap overflow
  - `#147` (`e456b604`) — fix(host): ЁЯРЫ Guard notification cursors, token lifetimes, and invite normalization
  - `#148` (`c61e9045`) — fix(raid): ЁЯРЫ guard melee and weapon bash speed scale and stamina cost
  - `#149` (`2d498681`) — fix(raid): ЁЯРЫ Guard non-finite inputs in ARC scanner, beacon panels, and extraction points
  - `#150` (`2f2c0c00`) — fix(raid): ЁЯРЫ guard non-finite fall damage, wall-run, and knockback inputs
  - `#151` (`e2aee0cd`) — test(raid): тЬЕ Add synthetic coverage for grenade classification, ARC seeking, and buried loot classes
  - `#152` (`709d9a07`) — test(host): тЬЕ Add deterministic unit tests for rate limiter, voice tickets, registration modes, identity IDs, and readiness
  - `#153` (`e353726f`) — fix(common): ЁЯРЫ Guard null mod lists and entries in RaidResults, WeaponModifierSum, and FirearmStats
  - `#154` (`cd9852fc`) — fix(raid): ЁЯРЫ guard sound traps, laser traps, and tesla coil against non-finite values
  - `#155` (`2a09512f`) — fix(host): ЁЯРЫ Guard raid reconnect overflow, blank account keys, and lobby confirm ids
  - `#156` (`8f300e23`) — fix(raid): ЁЯРЫ Guard non-finite timestamps and volumes in supply depots, lifts, and MultiProbe capsules
  - `#157` (`84fb983c`) — fix(raid): ЁЯРЫ guard non-finite slide, grappling hook aim, and zipline geometry inputs
  - `#158` (`822b454f`) — fix(common): ЁЯРЫ Reject non-canonical trailing padding bits in RawCid.Decode
  - `#159` (`950a0fa6`) — fix(common): ЁЯРЫ Preserve and compare EquippedItemSkins in InventorySnapshots.Copy and Same
  - `#160` (`f334a597`) — test(raid): тЬЕ Add synthetic coverage for ARC blast occlusion, engaged flight, and awareness
  - `#161` (`8c5af4a4`) — fix(raid): ЁЯРЫ guard mines and remote flare traps against non-finite damage and null FriendlyFire
  - `#162` (`cd88dd3e`) — fix(common): ЁЯРЫ Enforce RFC 1123 label rules in ConnectionHost.Validate
  - `#163` (`37a49f9b`) — fix(raid): ЁЯРЫ Guard non-finite timestamps in power generators, zipline launchers, and bridges
  - `#164` (`f9d2d334`) — fix(raid): ЁЯРЫ guard non-finite dodge-roll, shield slowdown, and reported speed inputs
  - `#165` (`c2313f1b`) — test(raid): тЬЕ Add synthetic coverage for frigate doors, ARC roller pilot, and Pop profile
  - `#166` (`1a5960d0`) — fix(host): ЁЯРЫ Guard inbox ids, quest lookup/progress bounds, and skin equip ids
  - `#167` (`9b87fff3`) — fix(host): ЁЯРЫ Guard ItemSkinBranches.Equip, duplicate skin attachment, and null ItemSkinRules input
  - `#168` (`10364343`) — fix(common): ЁЯРЫ Guard LootFill.InArea against non-finite multipliers and weights
  - `#169` (`31b37227`) — fix(raid): ЁЯРЫ guard barricades, door blockers, and Trigger 'Nade against non-finite inputs
  - `#170` (`d513795d`) — fix(raid): ЁЯРЫ Guard non-finite timestamps in bunker downloads, power circuits, and signal circuits
  - `#171` (`410e0c29`) — test(raid): тЬЕ Add synthetic coverage for Shredder, Skulker, and Surveyor ARC profiles
  - `#172` (`8e085ab9`) — fix(raid): ЁЯРЫ guard non-finite air motion, scramble push, and ice movement inputs
  - `#173` (`4191ee1e`) — fix(host): ЁЯРЫ Guard CosmeticBranches.Equip and CosmeticDescriptions default child
  - `#174` (`8ed808a7`) — fix(raid): ЁЯРЫ guard smoke volumes, gas clouds, and beacons against non-finite inputs
  - `#175` (`83b461b6`) — fix(host): ЁЯРЫ guard level progression bounds, voice room ids, and condition turns
  - `#176` (`ea5f3af3`) — fix(common): ЁЯРЫ scope QuestProgress uniqueness by quest and reject empty CLI option names
  - `#177` (`8be6c854`) — fix(raid): ЁЯРЫ Guard non-finite inputs in power stations, launch tower boxes, and harvester core
  - `#178` (`aa1d2f27`) — test(raid): тЬЕ Add synthetic coverage for Comet, Frigate cannon, and RoundFrigate ARC definitions
  - `#179` (`ec47c714`) — fix(host): ЁЯРЫ Guard CosmeticRules default child/null inputs and eager-validate ItemSkinDescriptions.Of
  - `#180` (`7b616ae4`) — fix(common): ЁЯРЫ guard DownedFlareFlight against NaN inputs and avoid Int64 overflow in MapConditionClock
  - `#181` (`6ab7eed9`) — fix(raid): ЁЯРЫ Guard non-finite inputs in hidden bunker antennas, landed extractors, and harvester lockers
  - `#182` (`317cd6a0`) — fix(raid): ЁЯРЫ guard grenade throw/roll, bouncing ball steps, and placed zipline timestamps
  - `#183` (`a652c6ae`) — fix(raid): ЁЯРЫ Guard carried movement slowdown, movement modifiers, and flow state
  - `#184` (`17a446de`) — fix(host): ЁЯРЫ guard envoy rotation window math, stash tier costs, and party limits
  - `#185` (`407c44a2`) — fix(cosmetics): ЁЯРЫ guard SkinSelections missing metadata and cycles
  - `#186` (`9606d865`) — fix(common): ЁЯРЫ guard ArcDamageCalculator and PlayerDamageCalculator against non-finite inputs
  - `#187` (`ab1c3132`) — test(raid): тЬЕ Add synthetic coverage for cloud holes, ice blockers, and lifts
  - `#188` (`ece3fbef`) — fix(raid): ЁЯРЫ Guard non-finite inputs in bird flocks, frigate devices, and ARC husks
  - `#189` (`4f3b4580`) — fix(raid): ЁЯРЫ guard firework box trap and walker interior trap runtime against non-finite inputs
  - `#190` (`41b944ea`) — fix(raid): ЁЯРЫ Guard ship wind, ram movement, and root motion against non-finite inputs
  - `#191` (`6d5bf856`) — fix(host): ЁЯРЫ guard free-loadout rules, skill item bounds, and party match limits
  - `#192` (`0ed20d4c`) — fix(loot): ЁЯРЫ guard LootRules null arguments and EmperorBeacon debris container
  - `#193` (`e13f7782`) — fix(common): ЁЯРЫ guard ArcExplosionRules against non-finite shares and damage
  - `#194` (`f3ce6be0`) — test(raid): тЬЕ Add synthetic coverage for air navigation, sight blockers, and ice wall collision
  - `#195` (`e8694779`) — fix(raid): ЁЯРЫ Guard push, position reseed, and rope swing against non-finite inputs
  - `#196` (`38c5d756`) — fix(inventory): ЁЯРЫ guard LoadoutDefinitions frame and branch slot lookups
  - `#197` (`eec067e1`) — fix(raid): ЁЯРЫ Guard non-finite inputs in exploit areas, frigate rising core, and shared containers
  - `#198` (`3aa8926b`) — fix(host): ЁЯРЫ guard offer stock overflow, emote catalog, and inventory area nulls
  - `#199` (`e5a38c35`) — fix(common): ЁЯРЫ filter non-finite and non-positive weights in ArcLootList.Roll
  - `#200` (`5edb3810`) — fix(raid): ЁЯРЫ guard flares, timed mines, and weapon recoil against non-finite inputs
  - `#201` (`d48bacf8`) — fix(raid): ЁЯРЫ Guard pawn mood, descender use, and heavy landing edge cases
  - `#202` (`4d2b7e4d`) — fix(content): ЁЯРЫ guard BreachItemsContent and LootRulesContent against null fields
  - `#203` (`e9b06a1c`) — test(raid): тЬЕ Add synthetic coverage for shipped quests, map conditions, and long falls
  - `#204` (`0d30aa9f`) — fix(common): ЁЯРЫ reject blank dependency ids in PluginManifest.Read
  - `#205` (`d1a56d1f`) — fix(raid): ЁЯРЫ guard non-finite inputs in extractor operations, buried mines, and Tesla coil traps
  - `#206` (`7b342c2c`) — fix(host): ЁЯРЫ guard reward pass, store purchase overflow, and parent move nulls
  - `#207` (`dcd93a14`) — fix(content): ЁЯРЫ guard FieldCraftingContent null documents and non-positive outputs
  - `#208` (`11c54028`) — fix(raid): ЁЯРЫ guard metal detector wear, carryables timestamps, and spread blend against non-finite inputs
  - `#209` (`5b828302`) — fix(raid): ЁЯРЫ Guard ship wind, body motion, and snap hook throw edge cases
  - `#210` (`1bc77eef`) — test(common): тЬЕ Add synthetic coverage for ARC flames, weapons, and loot content
- **Rebase / hygiene fixes applied during sweep:**
  - `#145`: stripped UTF-8 BOM from `Common/tests/Ares.Common.Tests/FreeLoadoutContentTests.cs` (`6f3749df`) to clear `CHARSET` check.
  - `#167`: rebased onto `fork/main` after `#166` merged, resolving `Host/src/Ares.Host.Services/Inventory/ItemSkinRules.cs` (`9be4f387`) keeping both `ArgumentNullException.ThrowIfNull(ownedSkinIds)` and positive ID guards.

## Parallel Streams Batch Merged (`#96`–`#104`, 2026-12-30)

- **Fork main base:** `b6549782` (upstream `b4506f33` + **91 PRs merged on GitHub**, plus `#52` merged locally at `c85056af` — **1 PR open**: `#105`)
- **Merged in this batch (9 PRs, all squash-merged with emoji-compliant conventional commits):**
  - `#96` (`6fdc16b7`) — guard `PlayerDoors.Service` against absent door layers
  - `#97` (`e8f1938d`, inspect fixes `e99b9a88`) — `InboxService`, `RewardPassService`, `StoreService`
  - `#98` (`4a3ced18`) — portable `ItemSkinTests` synthetic coverage
  - `#99` (`3dd0ded2`) — cancel knockout hold on key release + fall-damage modifiers
  - `#100` (`2782e1f2`) — real-data integrity checks across all 7 raid maps
  - `#101` (`cd99f890`) — lobby readiness, raid lifecycle, and challenge tracker services
  - `#102` (`e49d6b7b`) — non-outpost blueprint and hidden crafting offer invariants
  - `#103` (`b6549782`) — incendiary launcher fire spread on ARC impact
  - `#104` (`015e0600`) — remaining 5 unsupported world loot containers
- **CI fixes pushed earlier (`3fe07fa8`):** cleared the previous 10 `inspect` annotations and raised `AccountStore.SetKeys` `MaxConflictAttempts` from `5` to `12` with `Thread.Yield()`.

## Final Merged State (2026-12-30)

- **Fork main base:** `84feed1e` (upstream `b4506f33` + **82 PRs merged on GitHub**, plus `#52` merged locally at `c85056af` — **0 PRs open**; 13 closed unmerged including `#95` superseded earlier and `#52` whose stacked base branch could not be retargeted on GitHub after its commits landed on `main`)
- **Solution build check:** `dotnet build ARES-Server.slnx --no-restore -v minimal` passed cleanly across all 28 projects (**0 warnings, 0 errors**)
- **Interactive viewer:** [subfiri.github.io/ARES-Server/fork-content-map](https://subfiri.github.io/ARES-Server/fork-content-map/) (`docs/fork-content-map/index.html`, `docs/fork-content-map/content.js`, `docs/fork-content-map.svg`)
- **Latest batch merged in this pass (12 PRs):**
  - Merged via GitHub: `#83` (`feat/unresolved-references-report`), `#56` (`feat/extract-heavy-drone-csm`, standalone reader with unit tests), `#48` (`fix/wave4-smoke-and-quickswitch`), `#80` (`fix/party-invite-idempotency`), `#88` (`fix/raid-plugin-teardown`)
  - Merged with conflict resolution on `main`: `#45` (`41783edc`), `#52` (`c85056af`, closed on GitHub after base-retarget block), `#54` (`6218a2f6`), `#29` (`c6e3958b`; `#24` subset auto-merged at `1961f9c6`), `#15` (`438adfe3`), `#2` (`c974e87f`), plus fixups at `84feed1e`
- **Notes:** Local Windows `Ares.Host.Tests` runs show a known DLL-teardown exit code `3` after all tests pass (Linux CI unloads cleanly). Historical `Commit messages / check` failures on already-merged commits (`37afaa31`, `#91`, `#90`, `#89`, `#87`, `#84`, `#72`) are left unrewritten because `main` is not force-pushed.

## Wave #8 Merged State (2026-12-30)

- **Fork main base:** `cab3bec4` (upstream `b4506f33` + **63 Wave #8 PRs merged**, rollback tag `rollback/pre-wave8-20261230`)
- **Solution build check:** `dotnet build` passed cleanly across all 28 projects (**0 warnings, 0 errors**)
- **Interactive viewer:** [subfiri.github.io/ARES-Server/fork-content-map](https://subfiri.github.io/ARES-Server/fork-content-map/) (`docs/fork-content-map/index.html` + `docs/fork-content-map.svg`)
- **Merged PRs (63):** `#3`, `#4`, `#8`, `#9`, `#10`, `#13`, `#17`, `#21`, `#22`, `#23`, `#26`, `#28`, `#30`, `#31`, `#32`, `#33`, `#35`, `#36`, `#37`, `#41`, `#42`, `#44`, `#46`, `#47`, `#49`, `#51`, `#53`, `#55`, `#57`, `#58`, `#59`, `#60`, `#61`, `#62`, `#63`, `#64`, `#65`, `#66`, `#67`, `#68`, `#69`, `#70`, `#71`, `#72`, `#73`, `#74`, `#75`, `#76`, `#77`, `#78`, `#79`, `#81`, `#82`, `#84`, `#85`, `#86`, `#87`, `#89`, `#90`, `#91`, `#92`, `#93`, `#94`
- **Closed as superseded (1):** `#95` (`docs/post-wave8-summary`, superseded by this direct update on `main`)
- **Remaining open (21):**
  - Merge conflicts against updated `main` (15): `#2`, `#11`, `#15`, `#16`, `#20`, `#24`, `#25`, `#29`, `#38`, `#39`, `#40`, `#43`, `#48`, `#50`, `#54`
  - Build/test failures on latest CI run (5): `#45`, `#52`, `#80`, `#83`, `#88`
  - Held pending cooked asset export fix (1): `#56` (`CSM_HeavyDrone*` `.uasset` export)
- **Blocked Wave #8 backlog items:** `#059` (missing `UFlashbangProperties`), `#062` (cooked `CSM_HeavyDrone*` export fix / PR `#56`), `#198` (`DESKTOP-4GM2HA0` offline)
- **Notes:** Local Windows `Raid` test runs show an OS-specific DLL-teardown quirk on `#192`/`#193` (Linux CI unloads cleanly); `#194` requires a fresh `gamedata` extract.

## Merged Upstream PRs (Synced into `fork/main` `6c543ec4`)

| PR | Merged | Summary |
| --- | --- | --- |
| [`#129`](https://github.com/NobodyByName/ARES-Server/pull/129) | `2026-12-28` | Add impact throwables and blast pushback |
| [`#133`](https://github.com/NobodyByName/ARES-Server/pull/133) | `2026-12-28` | Let raiders ride the lifts of the maps |
| [`#136`](https://github.com/NobodyByName/ARES-Server/pull/136) | `2026-12-28` | Describe every emote to the menus (63 missing emotes) |
| [`#147`](https://github.com/NobodyByName/ARES-Server/pull/147) | `2026-12-28` | Keep walking ARCs out of landed extractors |
| [`#157`](https://github.com/NobodyByName/ARES-Server/pull/157) | `2026-12-28` | List and inspect the game's packages (`MapRuleSources`) |
| [`#429`](https://github.com/NobodyByName/ARES-Server/pull/429) | `2026-12-28` | Support Running Repair for shield rechargers |
| [`#748`](https://github.com/NobodyByName/ARES-Server/pull/748) | `2026-12-29` | Let raiders put up barricades |
| [`#752`](https://github.com/NobodyByName/ARES-Server/pull/752) | `2026-12-29` | Let raiders put up ziplines |
| [`#754`](https://github.com/NobodyByName/ARES-Server/pull/754) | `2026-12-28` | Heal around a raider revived with Cloud of Renewal |
| [`#765`](https://github.com/NobodyByName/ARES-Server/pull/765) | `2026-12-28` | Track and project `RoundsExtracted` for Codex player stats |
| [`#766`](https://github.com/NobodyByName/ARES-Server/pull/766) | `2026-12-28` | Decode `FPartDamageEventCallback` as native delegate |
| [`#774`](https://github.com/NobodyByName/ARES-Server/pull/774) | `2026-12-28` | Register `FEmbarkComponentSelection` in `ItemAssetSchemas.Natives` |
| [`#778`](https://github.com/NobodyByName/ARES-Server/pull/778) | `2026-12-28` | Wire Crouched Stamina Regen character skill |

## Active Fork PRs & Branches (Wave #1–#4 Live / Wave #5 Prep)

| Fork PR / Branch | Commit | Summary & Honest Status |
| --- | --- | --- |
| `wave3/full-sync-base` | `6196c32c` | Full sync base merging `fork/main` (`6c543ec4`) + Wave #3 PRs (`#32`–`#41`) + skin catalog seam fixes |
| [`#32`](https://github.com/Subfiri/ARES-Server/pull/32) | `a67596eb` | Avoid quick-use page 33 collision and instant same-asset swap |
| [`#33`](https://github.com/Subfiri/ARES-Server/pull/33) | `a60f7735` | Keep installed mods on weapons when looting downed/dead players |
| [`#34`](https://github.com/Subfiri/ARES-Server/pull/34) | `dbbae619` | Real post-raid journey summary and defeat inventory snapshot |
| [`#35`](https://github.com/Subfiri/ARES-Server/pull/35) | `0e0c8e3c` | Full `ItemSkin` support, blueprint learning, equip and raid replication (21 weapon skin blueprints) |
| [`#36`](https://github.com/Subfiri/ARES-Server/pull/36)–[`#37`](https://github.com/Subfiri/ARES-Server/pull/37), [`#42`](https://github.com/Subfiri/ARES-Server/pull/42)–[`#43`](https://github.com/Subfiri/ARES-Server/pull/43), [`#47`](https://github.com/Subfiri/ARES-Server/pull/47) | `130068ce`–`7620fa9f` | Bug Hunt #1–#5 core, host, and combat fixes |
| [`#38`](https://github.com/Subfiri/ARES-Server/pull/38) | `5d6c5fcc` | Wire stun, smoke (350 cm, 20 s), and incendiary grenade cloud effects on detonation |
| [`#39`](https://github.com/Subfiri/ARES-Server/pull/39) | `e731fafd` | Wire Trigger 'Nade detonation for Apollo — *Sparks Fly* |
| [`#40`](https://github.com/Subfiri/ARES-Server/pull/40) | `e9245226` | Count *Armored Transports* door unlock interaction |
| [`#41`](https://github.com/Subfiri/ARES-Server/pull/41) | `90a29feb` | Enable Apollo — *To The Skies* crashed ARC scans |
| [`#44`](https://github.com/Subfiri/ARES-Server/pull/44) | `c068c24c` | Map script delegate signatures to `NativeLayout.Delegate` |
| [`#45`](https://github.com/Subfiri/ARES-Server/pull/45) | `b0b8d918` | Server-side `TaggingGrenade` and `TetherGrenade` effects (**client visuals not yet connected**) |
| [`#46`](https://github.com/Subfiri/ARES-Server/pull/46) | `17cd3b96` | Apply *Good As New* stamina regen multiplier while healing |
| [`#48`](https://github.com/Subfiri/ARES-Server/pull/48) | `c7d47b53` | Deploy Emergency Smoke on lethal/DBNO shield break (Wave #4) |
| [`#49`](https://github.com/Subfiri/ARES-Server/pull/49) | `16a99c58` | Trigger 'Nade vertical slice (`ThrowableReader` + `WorldTriggerNades`) |
| [`#50`](https://github.com/Subfiri/ARES-Server/pull/50) | `06cfc417` | Vaporizer vertical slice with flying procedural lasers |
| `feat/husk-graveyard` (`#124`) | `1ef8902b` | Husk Graveyard condition with stunning husk discharges via `CrashedArcs` |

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
