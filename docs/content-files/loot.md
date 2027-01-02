# Loot

[All content files](README.md)

The game files say where loot can be and what each loot table can give. They don't say how often containers spawn or
which tables fill which container, so three files decide that:

| File | Decides |
| --- | --- |
| [`loot-spawn.json`](#how-much-spawns) | Whether each container or loose item appears. |
| [`loot-contents.json`](#what-it-holds) | What it holds. |
| [`loot-rules.json`](#rules-for-chosen-containers) | Exceptions for the containers you choose. **Start here for small changes.** |

[ARES-Editor](https://github.com/NobodyByName/ARES-Editor) edits all three and shows the result on a 3D map. It saves into
[`my-changes/`](my-changes.md).

A **loose item socket** is a spot where a single item can lie in the open, such as on a table.

## Rules for chosen containers

`loot-rules.json` overrides the other two files for the containers and loose item sockets you pick:

```json
{
  "rules": [
    { "name": "More tech", "tags": ["Socket.LootContainer.Tech"], "spawnChance": 0.5 },
    {
      "name": "Armory",
      "containers": ["<cell>/<actor>/<component>/<socket>", "<cell>/<actor>"],
      "spawnChance": 1,
      "loot": {
        "stacks": { "min": 2, "max": 4 },
        "items": [
          { "item": "DA_Item_BattleRifle_BreachAction_01", "weight": 1 },
          { "item": "DA_Item_HeavyAmmo", "weight": 3, "amount": { "min": 10, "max": 30 } }
        ]
      }
    }
  ]
}
```

### Which containers a rule covers

- **`tags`**: every container or loose item socket with one of these tags, or a tag below it.
- **`containers`**: specific ones, by id.
- **Neither**: all of them.

Rules apply in order. When several cover the same container, **the last one wins**, separately for each setting.
`spawnChance` and `groupFill` count as one setting.

### What a rule can set

At least one of these:

| Field | What it does | Loose items |
| --- | --- | --- |
| `spawnChance` | Chance to appear, 0 to 1. Replaces every other spawn rule: area multipliers, group caps and limiters. | Yes |
| [`groupFill`](#group-fill) | How many containers of a group appear. | No |
| `loot` | Replaces the contents, see below. | Yes, one stack |
| `revealDelaySeconds` | Wait between the end of the first search and the first item showing. Default: the game's lid opening time. | No |

Inside `loot`:

| Field | Meaning |
| --- | --- |
| `stacks` | How many stacks to draw, up to the container's slots. Default: `targetStacks` of `loot-contents.json`. |
| `items[].item` | An item's technical name. Any item players can carry in a raid. |
| `items[].weight` | How often it's drawn. Default 1. The same item can be drawn more than once. |
| `items[].amount` | Amount per stack. Default 1, at most the item's stack size. |

A loose item socket can't hold weapons or shields. If your list has nothing it can hold, it keeps its normal loot.

### Finding a container's id

Raid logs a container's id when it's first opened. You can also look it up in the map tables of your game data:

| Kind | Id | Table |
| --- | --- | --- |
| Container on a prop | `cell/actor/component/socket` | `loot-sockets.json` |
| Loose item socket | `cell/actor/component/socket` | `loose-item-sockets.json` |
| Placed container | `cell/actor` | `placed-loot.json` |
| Dynamic spawner (its containers share the id) | `cell/actor` | `dynamic-loot-spawners.json` |

`cell` is empty for the map's persistent level.

### Group fill

Some props hold several containers, such as the doors of a locker rack. `groupFill` gives a weight to each number of
filled doors:

```json
{ "name": "Server racks", "tags": ["Socket.LootContainer.Tech.Server.Door"], "groupFill": { "0": 6, "1": 4, "2": 9 } }
```

Here 2 filled doors is the most common result (9 in 19), then none (6 in 19), then 1 (4 in 19). Which doors are filled is
random. The shipped rules use this for server racks, locker racks, filing cabinets and electrical transformers, and for
the cellar of the Blue Gate's Ancient Fort: the room the fuel cells open always has 2 to 4 drawers and doors to search. That
number is our guess, the game files don't say it.

- With `tags`, each prop is its own group. With `containers`, all the listed ones form a single group.
- Placed containers and dynamic spawners ignore it.
- The weights are for places without a loot value. In a richer area, each weight is multiplied by the
  [area multiplier](#how-much-spawns) once per filled door: with ×2, the weight of 1 door doubles and the weight of 2 doors is
  multiplied by 4.

## How much spawns

`loot-spawn.json`:

| Field | Meaning |
| --- | --- |
| `chances` | Spawn chance per container tag. A tag that isn't listed uses its nearest parent's. |
| `conditionChances` | Chances that replace those of `chances` in raids under a [map condition](map-conditions.md), by the condition's name. Optional. |
| `looseChances` | The same as `chances` for loose item sockets. |
| `areaMultipliers` | Multiplies the chance by the area's loot value. `Unknown` is anywhere outside a valued area. Some areas of Pendola Pass draw their value in every raid; the players' map shows it. Containers that the map places with a loot type of their own, such as the code printers, keep their chance everywhere. |
| `groupCaps` | `true` applies the game's limit on containers per group. |
| `maxPerGroup` | That limit for container types that don't set one. |
| `limiters` | `true` applies the map's placement limiters, which cap the loot in a zone. |
| `limiterDefaults` | What a limiter uses for values its map leaves out: `shape`, `radius`, `unlimited` and `limit`. |
| `spawnerClasses` | Container classes that dynamic spawners may place. |
| `spawnerCount` | How many containers a dynamic spawner places when it sets no number. |
| `allBuriedLoot` | [Map conditions](map-conditions.md) whose raids have [buried loot](#buried-loot) at every place the map has for some, instead of at a few of them. Optional. |

## What it holds

`loot-contents.json` fills a container in this order:

1. Draw a number of stacks (`targetStacks`).
2. Draw each stack's tier (`tiers`), then an item of that tier from the container's loot tables (`tablePools`).
3. Sometimes add an extra stack (`extraStack`).

[Profiles](#profiles) adjust any of this per container type.

| Field | Meaning |
| --- | --- |
| `targetStacks` | Weighted numbers of stacks, for pools that don't set their own. |
| `tiers` | Item tiers: `name`, `dropTag`, `weight` and optional `areaMultipliers`. Exactly one tier has no `dropTag`: it takes every other item. |
| `firstStackTier` | The tier of a container's first stack. |
| `tablePools` | The loot tables each container category (`tag`) draws from. Can set its own `stacks`, or `extraStack: false`. |
| `typePools` | Item lists for containers without loot tables, such as ammo boxes, by `classes` or `tags`. |
| `extraStack` | The `chance` of an extra stack, and what it can be (`entries`). |
| `excludedDropTags` | Items that no container gets. |
| `looseItems` | What loose item sockets hold, see below. |
| `singleItemShares` | How often (0 to 1) a loot table that gives one item, such as those of buried single items, gives a certain one, by item name. The table's other items share the rest. |

An entry of `typePools`, `extraStack` or a loose item pool has a `dropTag` or an `item`, an `amount`, and optionally a
`weight` and `excludedDropTags`. An `item` is the technical name of one item, which the entry gives even when it has no drop
tag. In `typePools` and `extraStack` an entry can also set the `durability` of its items in percent (`min` and `max`, 100
without it), and `ammo`: how many rounds of its own ammunition a weapon brings as a stack of its own.

### Weapon cases and security lockers

Weapon cases hold weapons, weapon mods, gun parts and ammunition. Security lockers, the weapon racks that need the Security
Breach skill, hold grenades instead of mods, and now and then an epic weapon. A container holds at most one weapon, and its
ammunition comes with it. Legendary weapons are in neither.

| Pool of `typePools` | Containers | Weapons | Durability |
| --- | --- | --- | --- |
| `RaiderWeapons` | Ordinary weapon cases, which ARES doesn't place by default | Not the high tier, nothing epic | 20 to 60 % |
| `RaiderWeaponsHigh` | The better weapon cases, and the buried ones | Not the low tier, nothing epic | 60 to 100 % |
| `SecurityLockers` | Security lockers | Every tier; about one locker in 25 has an epic one | 60 to 100 % |

The game files give every weapon a tier and a rarity for drawing loot, but don't say which container gives what. So all of this
is a guess: what is in them, how often, how much ammunition and how worn. Only the 20 to 60 % have a source: it is what the game
files set for the common weapons that lie buried.

### Code printers

In a raid with the Locked Gate condition, eight code printers stand around the Blue Gate, two at each of four places. They have
the container tags `Loot.Container.CodePrinter.A` to `D`, and a pool of `typePools` says what each prints: the code of its
place. The game files say how long printing takes and that a printer works again 90 seconds after it was emptied. They don't
say which printer gives which code, so ARES goes by the names: each code is named after a place, and the printers of that
place give it. Players can't put items in a printer.

Loot files of your own can leave a raid without printers, or without a code. The gate can't be opened then, and the raid's log
has a warning that names the missing codes. Add the chance `Loot.Container.CodePrinter` to `loot-spawn.json` and the pools of
the four tags to `loot-contents.json`, as in the files ARES comes with.

### The onboarding raid

The raid a new player starts with has nine things to search, at fixed places: five backpacks, a medical bag, a container to
breach, a downed raider and a torch ginger. They are always there. The game files give each a container tag, but don't say what
is in it, so ARES guesses by what it is: the medical bag holds what medical bags hold, the torch ginger gives one, and the others
hold what raiders' backpacks hold.

| Tag | What |
| --- | --- |
| `Loot.Container.OnboardingBackpack` | The backpacks; `.A` to `.E` below it are the single ones |
| `Loot.Container.OnboardingMedicalBag` | The medical bag |
| `Loot.Container.OnboardingTutorialContainer` | The container to breach |
| `Loot.Container.OnboardingDownedRaider` | The downed raider |
| `Loot.Container.TorchGinger` | The torch ginger |

Loot files of your own need the chances of these tags in `loot-spawn.json` and a pool for each in `typePools`, as in the files
ARES comes with. Without a chance, they stay away.

### Snow piles, plants, fruit trees and bird nests

Snow piles and plants have no loot screen. What they hold goes into the backpack when the raider has finished collecting, and
what doesn't fit stays for the next search. Fruit falls off its tree instead.

- **Snow piles** are where the map places them, in Cold Snap (`Loot.Container.SnowPile`) and Snowblind
  (`Loot.Container.SnowPileBlizzard`). Frozen Trail has some in every raid. The game files set two or three stacks. What is in
  them is ARES's guess. The code of the [Storm Huts](map-conditions.md#snowblind) is not among it. An emptied
  pile fills up again with new contents, after 3 seconds in Cold Snap and on Frozen Trail and 10 in Snowblind, as the game
  files say.
- **Candleberries** grow in Cold Snap, and on Frozen Trail in every raid. A bush gives one to three, as the game files say.
  How many bushes there are is a guess. Picked berries disappear for everyone, and the bare bush stays.
- **Torch ginger, agave, mushrooms, moss and resin** grow in every raid. A plant gives one, and is gone for everyone once it was
  picked.
- **Apricot, lemon and olive trees** stand on the Dam (apricots only), the Buried City, the Spaceport, the Blue Gate and Riven
  Tides (apricots only). Olives grow only at the Blue Gate. A raider kicks the tree, and the fruit falls to the ground, where
  anyone can pick it up. The game files say where on each tree it falls from, and that a tree bears nothing more in the raid. How
  many trees bear fruit (one in four, the tags `Socket.LootContainer.Nature.Apricot`, `.Lemon` and `.Olive` in
  `loot-spawn.json`) and how much falls (one to three, in `typePools`) are guesses. Game data extracted before ARES read those
  places leaves the trees bare, with a warning in the raid's log.
- **Prickly pears** are loose items at the cacti of the Dam, the Buried City, the Spaceport and Riven Tides, which is the only
  place the game files give them. Some fruit also lies loose under the fruit trees. `profiles` keeps other items away from those
  places, which is a guess, and so is how many there are (`Socket.Loot.Nature` in `looseChances`).
- **Bird nests** are in every raid on the Buried City and the Blue Gate. They hold the trinkets that the game files mark for
  nests. Bird City has more of them; how many more is a guess, set in `conditionChances`.

### Buried loot

Every map but Stella Montis has loot under the ground in every raid. The game files say where, how much and what it looks like.
A raider finds it with a metal detector, the Dockmaster's or the Mountaineer's, by holding fire: the detector beeps faster the
nearer the next find is. Within 2 metres they can dig it up, which takes 6 seconds and goes on where they stopped. Nobody else
gets the prompt before their own detector found the place. A detector that is on takes gadget power and wears.

- **Ammo boxes, medical bags, weapon cases and suitcases** come up and are searched like others. Each has a pool of `typePools`
  by its class. What is in a suitcase is a guess.
- **Single items** come to lie on the ground. The game files have a table for them: a trinket, a worn common weapon, a material
  or red coral jewelry. In Snowblind, some places have only the code of the [Storm Huts](map-conditions.md#snowblind). The
  others there give a valuable trinket or a better weapon, and the code in 3 of 100. The game files list the code for them
  too, but not how often it comes: that is a guess, set in `singleItemShares`.
- Three in ten (fewer in Snowblind) also bring up a Tick or a mine, as the game files say. The mine starts to count down once a raider stands on it, for
  10 seconds, and goes off at the end or as soon as they step off. Anyone can disarm it in 3 seconds, or shoot it.

How the signal grows with the distance is a guess, and so is that a Tick or a mine comes on top of the loot instead of in its
place. To leave buried loot out, take its classes (`BP_BuriedDetectableItem_…`) out of `spawnerClasses`.

### ARC husks

The maps place wrecks of ARCs, called husks, which have nothing to do with the ARCs raiders destroy (see
[Destroyed ARCs](#destroyed-arcs)). Each has a pool of `typePools`. The game files don't say what is in them, so all three
pools are a guess.

| Tag | Husks | Where |
| --- | --- | --- |
| `Loot.Activity.Husk.Rocketeer` | Rocketeers | Frozen Trail, and the piles of ARC Frigate raids |
| `Loot.Activity.Husk.Wasp` | Wasps | Frozen Trail, the Dam, the Spaceport, and the piles of ARC Frigate raids |
| `Loot.Activity.Husk` | Barons, and every husk without a pool of its own | The Dam, the Spaceport and the Blue Gate |

A pile has six husks, each with contents of its own. A Baron's hatch must be breached before anyone can search it.

### Crashed ARC Couriers and Probes

ARC Couriers and Probes lie crashed under a plume of smoke on every map but Stella Montis; Frozen Trail has only Couriers.
The game files say where they can lie and how many a raid has, which depends on the map condition: about 20 to 25 in a
regular raid on the Dam or the Spaceport, and 5 to 10 on the Buried City. Raiders breach the hatch, 10 seconds for a Courier
and 15 for a Probe, then anyone can search the wreck.

| Tag | Wrecks |
| --- | --- |
| `Loot.Activity.CourierWreckage` | ARC Couriers |
| `Loot.Activity.ARCProbeCrashed` | ARC Probes |

Each has a pool of `typePools`. The game files don't say what is in them, so both are a guess, with ARC Alloy, Powercells
and, in a Courier, Spotter Relays.

Other [ARC Probes](arc-probes.md) land during the raid. They have pools of their own, which are guesses too:

| Tag | Probes |
| --- | --- |
| `Loot.Activity.ARCProbeLanded` | Those that land in most raids |
| `Loot.Activity.ARCProbeLandedHighTier` | Those with better loot |

### Containers aboard the ARC Frigate

The Frigate has 65 containers to search once it has come down. The game files split them in two kinds, each with a pool of
`typePools`:

| Tag | Containers |
| --- | --- |
| `Loot.Activity.Frigate.Hatches` | 33 of them |
| `Loot.Activity.Frigate.HatchesLow` | The other 32, with poorer loot |

The game files don't say what is in them, so both pools are a guess: ARC parts, and now and then an item the game files tie to
the Frigate.

### Loose items

Each socket holds one stack. By default it's an item of the listed `tables` that is allowed at that spot, drawn by tier,
with `amount` per stack.

`pools` add items for certain tags: each pool has its own `entries`, drawn against the table items' `tableWeight`. A higher
`tableWeight` means fewer pool items.

### Profiles

A profile changes the defaults for one container type, or one loose item socket type. It targets one `tag` or one container
`class`, and can set:

| Field | What it does | Loose items |
| --- | --- | --- |
| `only` | Keeps only the matching items. | Yes |
| `weights` | Multiplies how often matching items are drawn (`multiplier`). 0 removes them. | Yes |
| `add` | Adds items the tables don't offer, with an `amount` and optional `tier`. | Yes |
| `tiers` | Multiplies tier weights. | Yes |
| `firstStackTier` | Changes the first stack's tier. `null` turns it off. | No |
| `stacks` | Number of stacks. | No |
| `extraStack` | `chance` and `entries` of the extra stack, even for pools without one. | No |

`only`, `weights` and `add` match items by `dropTag` or by `item` (technical name), one of the two per entry.

A container combines the profiles of its tag, of every parent tag and of its class. The most specific one wins for each
setting, except `weights`, which multiply together. A `loot` list in `loot-rules.json` replaces all of it.

## Destroyed ARCs

`arc-loot.json` decides what players find in a destroyed ARC. The game files don't have these lists, so the items, odds
and amounts it ships with are a guess at the official ones.

| Field | Meaning |
| --- | --- |
| `enabled` | `false` leaves destroyed ARCs without anything to search. |
| `openSeconds` | From the press to the open wreck. |
| `revealDelaySeconds` | Before the first item shows, the first time a wreck is searched. |
| `removeEmptiedSeconds` | A wreck left empty goes this long after the ARC's death, or at the next multiple of it. |
| `default` | The list of every ARC that has none of its own. |
| `arcs` | Lists by enemy type (technical name, `DA_EnemyType_...`). |

A list has these fields:

| Field | Meaning |
| --- | --- |
| `guaranteed` | Items that are always there. |
| `extraStacks` | How many more stacks: a random number from `min` to `max`. |
| `extra` | The items those stacks are drawn from, each at most once. `weight` (1 when left out) makes one more or less likely. |
| `otherParts` | Only for an ARC whose wreck is searched part by part, such as the Bastion with 17, the Turbine with 11 or the Rocketeer with its four thrusters: the list each part gets but the first, its head, core, frame or hull. Left out, they get `default`. |

Each item has an `item` (technical name) and an `amount`, a random number from `min` to `max` (1 when left out).
Two players can search two parts of the same wreck at once, and the wreck goes once all of its parts are empty.
A part that breaks off such an ARC, a leg for example, can be searched where it lies while the ARC lives on. It holds what it would in the wreck, and what
was taken from it is gone from the wreck too.

## Breaches

A player with the skill A Little Extra gets items from the first breach of a door or container. The game files list which
items each door and container can give, and the odds. `breach-items.json` decides the rest:

| Field | Meaning |
| --- | --- |
| `draws` | How many stacks a breach gives: a random number from `min` to `max`, up to 10. With 1, a breach gives the 1 or 2 materials of the official game. |
| `placement` | `ground` drops them in front of the player. `backpack` puts them in the player's inventory, like items picked up, and drops what doesn't fit. The game files don't say which, so `ground` is a guess. |

## Checking your changes

Raid's `raid_loot` log event counts what spawned. `loose.decided_by_rule` is the number of loose item sockets your rules
decided.
