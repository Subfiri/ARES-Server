# ARES content files

[Back to ARES-Server](../../README.md) · [Game data](../game-data.md) · [Content map](../content-map/README.md) (what works)

Some data ARES needs isn't in the installed game: trader offers, loot odds, ARC behaviour, experience and more. ARES
ships it as JSON files in `content/`, next to ARES-Host, as close to the official game as known. To change your server, put
the values that differ in [`my-changes/`](my-changes.md), a folder of your own that no update touches.

## I want to change…

| What | File | Guide |
| --- | --- | --- |
| How many containers spawn | `loot-spawn.json` | [Loot](loot.md#how-much-spawns) |
| What containers and loose item spots hold | `loot-contents.json` | [Loot](loot.md#what-it-holds) |
| One specific container, or one type | `loot-rules.json` | [Loot](loot.md#rules-for-chosen-containers) |
| What destroyed ARCs hold | `arc-loot.json` | [Loot](loot.md#destroyed-arcs) |
| What breaching gives players with A Little Extra | `breach-items.json` | [Loot](loot.md#breaches) |
| Trader offers and prices | `trader-offers.json` | [Stash and traders](stash-and-traders.md#trader-offers) |
| The Nomadic Envoys' weekly offers | `envoy-offers.json` | [Stash and traders](stash-and-traders.md#nomadic-envoys) |
| Trader tier unlocks | `unlock-items.json` | [Stash and traders](stash-and-traders.md#unlock-items) |
| Workshop stations and their upgrades | `workshop.json` | [Workshop](workshop.md#stations) |
| Building stations, crafting, blueprints and research | `workshop-offers.json`, `recipe-unlocks.json` | [Workshop](workshop.md#recipes) |
| The Outpost: its rooms and furniture, and moving in | `outpost.json` | [Outpost](outpost.md) |
| What the Outpost sells | `outpost-offers.json` | [Outpost](outpost.md#offers) |
| Stencils and weapon skins | `skin-offers.json`, `recipe-unlocks.json` | [Workshop](workshop.md#weapon-skins) |
| Weapon and item upgrades | `item-upgrades.json` | [Workshop](workshop.md#item-upgrades) |
| Repairs | `item-repairs.json` | [Workshop](workshop.md#repairs) |
| Crafting and repairs during a raid | `field-crafting.json` | [Workshop](workshop.md#crafting-in-a-raid) |
| What recycling an item during a raid gives | `field-salvage.json` | [Workshop](workshop.md#recycling-in-a-raid) |
| What Scrappy finds and eats, and his upgrades | `scrappy.json` | [Workshop](workshop.md#scrappy) |
| Stash size and upgrades | `stash.json` | [Stash and traders](stash-and-traders.md#stash) |
| Loadout slots | `loadout.json` | [Stash and traders](stash-and-traders.md#other-item-files) |
| What a free loadout holds | `free-loadout.json` | [Stash and traders](stash-and-traders.md#free-loadout) |
| What recycling an item gives | `item-recycling.json` | [Stash and traders](stash-and-traders.md#other-item-files) |
| Item quality levels in menus | `item-quality-levels.json` | [Stash and traders](stash-and-traders.md#other-item-files) |
| Damage to players, going down, dying | `player-damage.json` | [Players](players.md#damage-and-death) |
| Experience and player levels | `experience.json` | [Players](players.md#experience) |
| Skill points and the skill tree | `skill-tree.json` | [Players](players.md#skill-tree) |
| Quests: their goals, rewards and order | `quests.json` | [Quests](quests.md) |
| Feats and weekly milestones, and when they change | `feats.json` | [Feats](feats.md) |
| The Reward Passes and what their levels give | `reward-passes.json` | [Reward Passes](reward-passes.md) |
| What the store sells, for how much, and where it stands | `store.json` | [Store](store.md) |
| What the sections of the store are called, in each language | `store-texts.json` | [Store](store.md#titles) |
| The Trials of every week, the ranks and the seasons | `trials.json` | [Trials](trials.md) |
| What Trials and ranks are called, in each language | `trial-texts.json` | [Trials](trials.md#texts) |
| Projects: their steps, quests and rewards | `projects.json` | [Projects](projects.md) |
| Live events: when each is on, and its passes and projects | `events.json` | [Live events](events.md) |
| Expeditions: when players can leave, what it takes and what it gives | `expeditions.json` | [Expeditions](expeditions.md) |
| What projects and their steps are called, in each language | `project-texts.json` | [Projects](projects.md#texts) |
| What quests, feats and their goals are called, in each language | `quest-texts.json` | [Quests](quests.md#texts) |
| Codex entries and what unlocks them | `codex.json` | [Codex](codex.md) |
| What the Codex says, in each language | `codex-texts.json` | [Codex](codex.md#texts) |
| Starting cosmetics | `cosmetics-seed.json` | [Players](players.md#starting-cosmetics) |
| The flare of a downed player | `downed-flare.json` | [Players](players.md#downed-flare) |
| The objects players carry in their hands | `carrying.json` | [Players](players.md#carried-objects) |
| The mines and traps players put down | `mines.json` | [Players](players.md#mines-and-traps) |
| How hard the Bull Rush skill pushes | `bull-rush.json` | [Players](players.md#bull-rush) |
| What the skills of some augments do | `augment-skills.json` | [Players](players.md#augment-skills) |
| What using the Grappling Hook costs | `grappling-hook.json` | [Players](players.md#grappling-hook) |
| How the missiles of the Seeker Grenade, the Wolfpack and the Comet Igniter fly | `thrown-missiles.json` | [Players](players.md#missiles-of-throwables) |
| Where ARCs spawn on a map | `maps/<map>/arc-spawners.json` | [ARC movement](arc-movement.md#spawners) |
| How many ARCs a raid has, and whether they come back | `arc-population.json` | [ARC population](arc-population.md) |
| Which map conditions (Night Raid…) a map offers, and when | `map-conditions.json` | [Map conditions](map-conditions.md) |
| The big landings of a raid's last minutes, the lights and the smoke | `distant-landings.json` | [Distant landings](distant-landings.md) |
| When the extraction capsules of Pendola Pass leave, and what protects players in them | `extraction-capsules.json` | [Extraction capsules](extraction-capsules.md) |
| How ARCs come for whoever uses an antenna of the Hidden Bunker or a box on a launch tower | `hidden-bunker.json` | [Hidden Bunker](hidden-bunker.md) |
| How ARCs come for whoever breaches an extractor of Close Scrutiny | `landed-extractors.json` | [Landed extractors](landed-extractors.md) |
| Whether ARC Probes land, and how ARCs come for whoever breaches one | `arc-probes.json` | [ARC Probes](arc-probes.md) |
| When the panels of Redirection shut, and how long the ARCs they call follow | `emperor-beacons.json` | [Emperor Beacons](emperor-beacons.md) |
| Whether blizzards come and go on Pendola Pass, and how long before one its shelters open | `flash-freezes.json` | [Flash freezes](flash-freezes.md) |
| Whether the levers of the bridges also raise them, and how long a lever stays down | `bridges.json` | [Bridges and lifts](bridges.md) |
| How fast the raider on the roof shoots in a new player's first raid, and how the ARCs arrive there | `onboarding.json` | [A new player's first raid](onboarding.md) |
| How an ARC flies, idle and in combat | `arcs/<name>.json`, `movement` | [ARC movement](arc-movement.md#movement) |
| How an ARC sees and hears players | `arcs/<name>.json`, `awareness` | [ARC awareness](arc-awareness.md) |
| How much bushes and trees hide | `visibility-blockers.json` | [ARC awareness](arc-awareness.md#bushes-and-tree-canopies) |
| How a Pop, a Fireball, a Comet or a Surveyor rolls | `arcs/<name>.json`, `rolling` | [ARC movement](arc-movement.md#rolling) |
| How a Tick, a Shredder or a Skulker moves over the ground | `arcs/<name>.json`, `crawling` | [ARC movement](arc-movement.md#crawling) |
| How a Leaper, a Bastion, a Bombardier, a Queen, a Bully or a Matriarch walks | `arcs/leaper.json`, `arcs/bastion.json`, `arcs/bombardier.json`, `arcs/queen.json`, `arcs/bully.json`, `arcs/matriarch.json`, `walking` | [ARC movement](arc-movement.md#walking) |
| Where a Skulker shoots from and hides | `arcs/skulker.json`, `crawling.skirmish` | [ARC movement](arc-movement.md#shooting-and-hiding) |
| How a Turret or a Sentinel looks around | `arcs/<name>.json`, `standing` | [ARC movement](arc-movement.md#standing) |
| When and how an ARC shoots | `arcs/<name>.json`, `shooting` | [ARC combat](arc-combat.md#shooting) |
| When and how a Firefly or a Fireball burns | `arcs/firefly.json`, `arcs/fireball.json`, `flame` | [ARC combat](arc-combat.md#flamethrower) |
| When a Pop or a Comet blows itself up | `arcs/pop.json`, `arcs/comet.json`, `selfDestruct` | [ARC combat](arc-combat.md#self-destruct) |
| When a Comet, a Surveyor or a Bully charges | `arcs/comet.json`, `arcs/surveyor.json`, `arcs/bully.json`, `ram` | [ARC combat](arc-combat.md#charging) |
| Whether walking ARCs hurt players they run into | `arcs/leaper.json`, `arcs/bastion.json`, `arcs/bombardier.json`, `arcs/bully.json`, `bodyHits` | [ARC combat](arc-combat.md#walking-into-players) |
| When a Bully, a Skulker, a Bastion or a Bombardier throws off players who stand on it | `arcs/<name>.json`, `throwOff` | [ARC combat](arc-combat.md#throwing-players-off) |
| Which broken parts make a Bastion, a Bombardier, a Bully, a Queen or a Matriarch stagger | `arcs/<name>.json`, `staggers` | [ARC combat](arc-combat.md#staggering) |
| When a Bully fires its shotgun | `arcs/bully.json`, `shotgun` | [ARC combat](arc-combat.md#shotgun) |
| When a Shredder throws shrapnel | `arcs/shredder.json`, `shrapnel` | [ARC combat](arc-combat.md#shrapnel) |
| How a Snitch or a Spotter alerts others | `arcs/snitch.json`, `arcs/spotter.json`, `reinforcement` | [ARC combat](arc-combat.md#calling-others-in) |
| Whom a Bombardier or a Matriarch calls to its side, and when | `arcs/bombardier.json`, `arcs/matriarch.json`, `backup` | [ARC combat](arc-combat.md#calling-others-in) |
| When a Tick jumps, and how it holds on | `arcs/tick.json`, `pounce` | [ARC combat](arc-combat.md#jumping-at-players) |
| When a Leaper jumps or lets out a shockwave | `arcs/leaper.json`, `jump` and `shockwaves` | [ARC combat](arc-combat.md#shockwaves-and-long-jumps) |
| Which laser a Queen fires, and when | `arcs/queen.json`, `lasers` | [ARC combat](arc-combat.md#lasers) |
| When a Matriarch shields herself | `arcs/matriarch.json`, `shield` | [ARC combat](arc-combat.md#shield) |
| When a Queen or a Matriarch stomps | `arcs/queen.json`, `arcs/matriarch.json`, `stomp` | [ARC combat](arc-combat.md#stomping) |
| How the feet of a Queen or a Matriarch hurt | `arcs/queen.json`, `arcs/matriarch.json`, `trample` | [ARC combat](arc-combat.md#trampling) |
| What a crash does to an ARC | `arcs/<name>.json`, `damage` | [ARC combat](arc-combat.md#damage-to-arcs) |
| How ARC parts resist damage | `arc-damage.json` | [ARC combat](arc-combat.md#damage-to-arcs) |
| How hard bullets push ARCs | `bullet-impacts.json` | [ARC combat](arc-combat.md#bullet-force) |

Each ARC has its own file in `content/arcs/`: `wasp.json`, `hornet.json`, `pop.json`, `firefly.json`,
`rocketeer.json`, `snitch.json`, `turret.json`, `sentinel.json`, `fireball.json`, `tick.json`, `comet.json`, `surveyor.json`,
`shredder.json`, `spotter.json`, `skulker.json`, `leaper.json`, `bastion.json`,
`bombardier.json`, `queen.json`, `bully.json`, `matriarch.json`, `vaporizer.json`, `turbine.json`,
`reclaimer.json` and `frigatecannon.json`.

Each map has its own folder in `content/maps/`, by its world name:

| Folder | Map |
| --- | --- |
| `TheDam_02_P` | Dam Battlegrounds |
| `BuriedCity_01_P` | Buried City |
| `Spaceport_01_P` | Spaceport |
| `TheBlueGate_01_P` | Blue Gate |
| `RivenTides_01_P` | Riven Tides |
| `FrozenTrail_01_P` | Pendola Pass |
| `MountainCompound_P` | Stella Montis |

## Making a change

1. Make a file with the same name in `my-changes/` and write only the values that differ.
   [Your changes](my-changes.md) shows how, with examples.
2. Restart Host. Host and every Raid read the files once, when they start.

Don't edit `content/` itself: the next update replaces it. If you keep a complete copy of your own, set `content-dir` in
`ares-host.conf` to it (default `content`). You then have to bring it up to date with every update yourself.

## If Host refuses to start

Host and Raid check every file and stop with exit code 2 when something is wrong. The error names the file and the
problem; for one of your changes it names [your file](my-changes.md#when-host-refuses-to-start). The usual causes:

- A file of `content/` is missing: all 90 must be there, the 22 in `arcs/` and the seven in `maps/` included.
- The folder holds a `.json` file that isn't a content file. Give backups another extension, such as `loot-rules.json.bak`.
- The JSON is broken. Comments and trailing commas aren't allowed.
- A field is misspelled, unknown or missing.
- A value is out of range, or names an item, tag, map or class the game data doesn't have.
- The two prices of an offer or station upgrade, `cost` and `costPackage`, differ.
- A container of `stash.json` or `loadout.json` got [another number of slots](stash-and-traders.md#stash).

## What players have that you remove

You can remove an item, mod, station level, unlock item or limited offer that a player has or bought, and a level, find or food of their
Scrappy. Host keeps it with the player's data, but the game doesn't show it, and it can't be sold or used. When you put it back and
restart Host, the player has it again the next time Host loads them; an item comes back to the stash, once that has room. Host's log
tells about it, each line with the player's id:

| `player_data` | What happened |
| --- | --- |
| `set_aside` | These `items`, `unlocks`, `stations`, `offers` and what is Scrappy's (`scrappy`) are kept but not shown: they are unknown by now, or no stash or wallet has room for them |
| `set_aside_returned` | The player has `count` of them back |
| `stack_over_limit` | A stack of these `items` was over today's limit. The rest is in stacks of its own in the stash, or set aside until there is room |
| `carried_without_slot` | `count` items went to the stash, because their slot is gone or no longer takes them |
| `unknown_stash_container` | The player's stash size is gone, so they got the largest one |

## If Host can't load a player

Host refuses data that is damaged, or that a newer version of ARES saved. The game gets errors, and console commands for that player
fail. Host's log has a line with `"player_data":"unreadable"`, the player's id and the `problem`. The player's data is
unchanged. `share-log` keeps the line, without the id.

## Units

Unless a guide says otherwise:

| Kind | Unit |
| --- | --- |
| Distance, height, radius | cm (100 = 1 m) |
| Speed | cm/s |
| Angle | degrees |
| Time | seconds |
| Chance, share | 0 to 1 (0.25 = 25 %) |
| Weight | Relative: weight 3 is picked three times as often as weight 1 |

**Technical names** (`DA_Item_…`) are the game's own item names. **Tags** (`Socket.LootContainer.Tech`) form a tree: a tag
also covers everything below it, such as `Socket.LootContainer.Tech.Server`.

## Item ids

Some files name items by a number, `gameAssetId`. The [game data](../game-data.md) you extracted tells which item it is:

| To find | Look in |
| --- | --- |
| An item's id | `usable-items.json`: `assetId` next to its `technicalName`. An item with quality levels has one id for each in `qualityAssetIds`, from the lowest |
| The name players see | `item-display-names.json`, by `assetId` |
| Cosmetics | `cosmetics.json`, by `assetId` |

An id in none of them is not an item a player holds, such as a container of the loadout or the unlock item of a trader tier.
Keep those as they are.
