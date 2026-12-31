# Workshop

[All content files](README.md)

Items appear in these files as numeric asset ids (`gameAssetId`), the way the game's backend names them.

## Stations

`workshop.json` defines the workshop's room and every level of every station.

| Field | Meaning |
| --- | --- |
| `room` | The room every account has. Its `slotConfig.numberOfSlots` is how many stations fit. |
| `startingStations` | The stations every account has from the start. |
| `stationOrder` | Optional. The stations the room shows, in slot order, by their first level. The others can't be built, and are kept but not shown if already built. Without it, each station stands where the player built it. |
| `currencies` | Items kept in the wallet instead of the stash, by technical name. |
| `definitions` | The room's parts and the station levels. A station's `upgrade` holds the price of its next level. |

A player builds the other stations with the offers in `workshop-offers.json`. Each station can be built once.

The default `stationOrder` is the game's own: Workbench, Gunsmith, Gear Bench, Utility Station, Medical Lab, Refiner,
Explosives Station.

**Don't put the Research Station (`117037428`) in this room.** The game's workshop doesn't have it: its place is the
[Outpost](outpost.md). With it in the room, clicking Workshop breaks the main menu. Removing `stationOrder` can bring it
back, because each station then stands where it was built. An account that already has one keeps it, but doesn't see it.

The game's files also have a Recycle Station with three levels, but nothing builds it and it makes nothing, so ARES doesn't
offer it.

Host can't warn about a station the room can't show, because nothing in the game data says which ones it can. Try any other
change to the room or its stations in the game first.

**Keep the room (`-725542566`).** The game has no 3D scene for the room with 8 slots (`-159098122`): its menus work, but no
station stands in the workshop.

In an `upgrade`, `cost` is the price Host charges and `costPackage` is the same price for the game client. In
[`my-changes/`](my-changes.md) set only `cost`: the other follows. Host refuses to start when they differ. An empty price can't be bought in the game's menus.

## Recipes

`workshop-offers.json` lists everything the workshop sells: building stations, crafting, learning blueprints and research.
The offers are grouped by what sells them: `owner` is a station level (`name` says which), and its `offers` are the recipes
that level brings.

| Field | Meaning |
| --- | --- |
| `offerId` | The offer's id. Every offer needs its own, across all the other offer files too. |
| `title` | A name for you. The game shows the item's own name. |
| `orderIndex` | The offer's place in the station's list, lowest first. |
| `cost` | The price. An empty list is free, but the game's menus can't buy a free offer. |
| `rewards` | What the player gets. |
| `requiredItems` | Optional. What the player must own first, such as a learned blueprint. |
| `isVisible` | Optional. `false` hides the offer until the player owns the `requiredItems`. |

`recipe-unlocks.json` defines the invisible items a player gets by learning a recipe. An offer that asks for one in
`requiredItems` stays locked until then. To give a recipe to everyone, move its unlock item to
[`unlock-items.json`](stash-and-traders.md#unlock-items).

## Weapon skins

`skin-offers.json` has the same shape as `workshop-offers.json` and holds two groups:

- `Stencils`: learning one. It takes the stencil and gives the skin's invisible unlock item from `recipe-unlocks.json`.
- `Weapon skins`: putting one on a weapon. It asks for that unlock item, and the `cost` is what the player pays each time.

Which skins a weapon can wear comes from the game itself, so a new skin can't be added here. A skin belongs to the weapon it was
put on. It goes where the weapon goes, also to a raider who loots it. The game has no way to take a skin off, only to put on
another.

Adding `!enable_weapon_skins` to `client-feature-flags` in `ares-host.conf` turns weapon skins off in the game. What players
have learned and put on stays saved.

## Amplified research

The Research Station (`117037428`) earns research points and spends them on amplified weapons.

- Its first level sells research points for items: the offers whose reward is `1206014721`. Points are kept in the wallet.
- Its last level (`-1861284649`) has 15 amplified researches. For each, the player accepts a [quest](quests.md) at the station.
  Completed, it gives an unlock item that the research's offer has in `requiredItems`. The offer costs research points and
  parts, and gives the research's own item.
- [`item-upgrades.json`](#item-upgrades) asks for that item in the `requirements` of the weapons it is for.

The unlock items of the researches are in `recipe-unlocks.json`. To let players skip the quests, move them to
[`unlock-items.json`](stash-and-traders.md#unlock-items). Accounts from before the quests keep the ones they have.

Officially, a player can only do a number of these quests at the same time. The game itself keeps to that limit, with 5 when
the server names no other; ARES doesn't check it.

## Item upgrades

`item-upgrades.json` lists what each weapon or other item can become.

| Field | Meaning |
| --- | --- |
| `gameAssetId` | The item. |
| `upgrades` | What it can become. The first is the normal upgrade. |
| `upgrades[].nextItemGameAssetId` | The upgraded item. |
| `upgrades[].cost` | The price. |
| `upgrades[].requirements` | Items or station levels the player must own. |

An upgraded item keeps its durability and its attachments. Attachments that no longer fit go to the stash.

## Repairs

`item-repairs.json` lists what one repair of an item costs, and the `durability` it gives back: `0.5` is half. Items not
listed can't be repaired.

## Crafting in a raid

`field-crafting.json` sets what a raider can craft from the inventory during a raid, and how repairs work there.

| Field | Meaning |
| --- | --- |
| `owner` | The seller the game reads the recipes of. Keep it: the game looks for this id. |
| `craftTimeoutSeconds` | A raider whose game goes silent in the middle of a craft stops crafting for the others after this long. An ARES guess. |
| `repairMultiplier` | How much of a Workshop repair one in a raid restores: `0.6` is 60%. An ARES guess: the official value isn't known. |
| `recipes` | The recipes, with the same fields as the [Workshop's](#recipes). |
| `recipes[].requiredItems` | The skills and learned blueprints the recipe needs. Nothing else works here: the raid doesn't know what else a player owns. |

- All crafting in a raid needs the skill In-Round Crafting (`2030726706`), whatever a recipe asks for. Traveling Tinkerer
  (`905837212`) and Nomadic Crafting (`1693112598`) add recipes only because the recipes ask for them.
- How long a craft takes is decided by the game, not by this file.
- The materials come from the backpack, the quick-use slots and the safe pocket, and are taken when the craft is done. Letting
  go of the button, going down or losing the connection before that costs nothing.
- Recipes and recycling can only use items a raider can carry, so no coins, and give at most 100 stacks at once.
- What a craft gives goes into the inventory, the slots its materials leave included. What finds no room there is dropped.
- Repairs in a raid need the skill Field Repair and cost what [`item-repairs.json`](#repairs) says. Adding
  `!field_repair` to `client-feature-flags` in `ares-host.conf` only hides them from the game's screens: a raid still accepts
  a repair from a player who has the skill.

## Recycling in a raid

`field-salvage.json` lists what one item gives when a raider recycles it during a raid. It needs no skill, and always takes the
whole stack. Items not listed can't be recycled there.

| Field | Meaning |
| --- | --- |
| `owner` | The seller the game reads the list of. Keep it: the game looks for this id. |
| `items[].offerId` | The entry's id. Every offer needs its own, across all offer files. |
| `items[].title` | A name for you. |
| `items[].gameAssetId` | The item. |
| `items[].outputs` | What one of it gives. |

With the skill Road Warrior, a raider gets what [`item-recycling.json`](stash-and-traders.md#other-item-files) says instead,
also for items this file doesn't list, as long as raiders can carry what it gives. The mods and the loaded rounds of a
recycled weapon always come back. What doesn't fit in the inventory drops at the raider's feet.

## Scrappy

`scrappy.json` sets what Scrappy gathers while his owner is in a raid, what he eats, and what his upgrades cost. Every
account has him from the start.

| Field | Meaning |
| --- | --- |
| `storedRounds` | How many raids of finds he keeps. When full, he gathers and eats nothing until the player collects. |
| `foodQueue` | How much food can wait for him. |
| `levels` | His levels, in order. |
| `levels[].gameAssetId` | The level's item. |
| `levels[].upgradeCost` | The price of the next level. Empty for the last level. |
| `levels[].finds` | What a raid gives. He brings one find a raid: the one with the most `minutes` the player stayed for. |
| `levels[].finds[].minutes` | How long the player must have been in the raid. |
| `levels[].finds[].extracted` | `true` for raids the player extracted from, `false` for the others. |
| `foods` | What he eats, one piece a raid, oldest first. `minutes` is how long that raid must be. He only eats in a raid that also gives a find. |
| `foods[].food` | The item he eats. |
| `foods[].extras` | What else the food can bring. Each piece brings one of them; a higher `weight` makes it more likely. Leave it out for none. |
| `items` | What a find or a food brings. |

Finds, foods and rewards can only be items that fit in the stash. Each `offerId` is the game's own id for that find or food.

A player can still have a level, find or food you removed or gave another id. They lose those finds and that food without
getting anything for them, and an unknown level becomes Scrappy's first. Host's log says what was left out, and for which
player (`"scrappy":"left_out_unknown_content"`). It becomes final with the player's next inventory change: until then, putting
it back and restarting Host brings it back. To keep what players have, change the `minutes` or `items` instead.

Food waits for the next raid that is long enough, and what it brought then joins his finds. The extra item goes to the stash
with the rest when the player collects, but the game's screen doesn't show it beforehand.

## Console commands

`inventory <account> add <name>` also takes the technical name of a station level. It builds the station, or sets the level
of the one the player has. With the technical name of one of Scrappy's levels, it sets his level.

`station <account>` lists the stations a player has. `station <account> set <technical-name>` builds a station or sets its
level, like `inventory <account> add` does.

`inventory <account> skins <name>` teaches a player a [weapon skin](#weapon-skins) without its stencil, and
`inventory <account> stencils <name>` puts the stencil in the stash. Press Tab to go through the names, or write `all` for every
one. Neither works while the player is in a raid.

| Command | What it does |
| --- | --- |
| `research <account>` | Shows the player's research points, and how far each [amplified research](#amplified-research) is. |
| `research <account> points <amount>` | Sets the player's research points. |
| `research <account> complete <research>` | Completes an amplified research, named by its English title: its quest too. Takes no points and no parts. `complete all` completes every one. |

The last two don't work while the player is in a raid. The player sees the change when they next return to the menu.
