# Your changes: the `my-changes` folder

[All content files](README.md)

ARES ships its content in `content/`, and every update replaces that folder. Put what you want different in `my-changes/`
instead. ARES reads that folder and never writes to it, so your changes are still there after an update.

## Start here

1. Make a folder `my-changes` next to your `ares-host.conf`.
2. Find the file that holds the value in [the list](README.md#i-want-to-change), and make a file with the same name in
   `my-changes`. A file in a folder, such as `arcs/wasp.json`, goes into the same folder: `my-changes/arcs/wasp.json`.
3. Write only what should be different, with the names around it as in the shipped file.
4. Restart Host.

This `my-changes/player-damage.json` makes players take double damage and leaves everything else as shipped:

```json
{ "damageMultiplier": 2 }
```

Host's log then shows what it changed, with the number of values per file:

```json
{"content_layer":"my-changes","content_changes":"player-damage.json: 1"}
```

## Three examples

### Change a price

`my-changes/trader-offers.json`: Light Ammo costs 500 coins.

```json
[
  { "offerId": 785423269, "cost": { "itemAmounts": [{ "gameAssetId": -898439395, "amount": 500 }] } }
]
```

`offerId` says which offer you mean; look it up in `content/trader-offers.json`. You only set `cost`: the price the game
shows (`costPackage`) follows by itself.

### Add a loot rule

`my-changes/loot-rules.json`: half of all tech containers spawn, and a locker rack is never empty.

```json
{
  "rules": [
    { "name": "More tech", "tags": ["Socket.LootContainer.Tech"], "spawnChance": 0.5 },
    { "name": "Locker racks", "groupFill": { "0": 0 } }
  ]
}
```

There is no rule called "More tech" yet, so it is added, after the shipped ones. "Locker racks" is a shipped rule, so it is
changed: the weight of no filled door is now 0, the other weights stay. What rules can do is in
[Loot](loot.md#rules-for-chosen-containers).

### Take out an offer

`my-changes/trader-offers.json`: nobody sells Bandages any more.

```json
[
  { "offerId": 481024298, "$remove": true }
]
```

Don't take out a limited offer that players already bought:
[their account stops loading](README.md#if-one-player-gets-errors-after-a-change).

## How a file is merged

- **Names and values** (`{ … }`): what you write replaces the shipped value, and everything you leave out stays.
- **Lists whose entries have an id or a name**: write that id or name, and the entry with it is changed. An id or name that
  isn't there yet adds an entry at the end, which then needs all its fields. The table below lists them.
- **All other lists** are replaced whole: a price, a reward, tags, places, the kits of the free loadout. Write the full list.
- **`"$remove": true`** takes out the entry it stands in. It also takes out a single value, such as an optional field or the
  loot of one ARC: `"arcs": { "DA_EnemyType_Tick": { "$remove": true } }`.
- To switch a price between items and scrap value, write the whole `cost`, with its `discriminant`.

| List | File | Entries are found by |
| --- | --- | --- |
| Offers, recipes, salvaged items, what Scrappy finds and eats | `trader-offers.json`, `envoy-offers.json`, `workshop-offers.json`, `outpost-offers.json`, `skin-offers.json`, `field-crafting.json`, `field-salvage.json`, `scrappy.json` | `offerId` |
| Weeks of the Envoys, sellers of the workshop | `envoy-offers.json`, `workshop-offers.json`, `outpost-offers.json`, `skin-offers.json` | `name` |
| Recycling, repairs, upgrades | `item-recycling.json`, `item-repairs.json`, `item-upgrades.json` | `gameAssetId` |
| The upgrades of one item | `item-upgrades.json`, `upgrades` | `nextItemGameAssetId` |
| Definitions, unlocks, Scrappy's levels | `stash.json`, `loadout.json`, `workshop.json`, `outpost.json`, `unlock-items.json`, `recipe-unlocks.json`, `scrappy.json` | `gameAssetId` |
| Items, passes, pages and entries of the Reward Passes | `reward-passes.json` | `gameAssetId`, `battlePassId`, `pageId`, `entryId` |
| Products, pages, sections and entries of the store | `store.json` | `productId`, `viewId`, `sectionId`, `entryId` |
| Seasons, their weeks, ranks and Trials | `trials.json` | `id` |
| Quests, feats, milestones and their goals | `quests.json`, `feats.json`, `quests` of `projects.json` | `gameAssetId` |
| Projects, their phases, steps and goals | `projects.json` | `id` |
| Live events | `events.json` | `name` |
| Windows of the Expeditions | `expeditions.json` | `id` |
| The parameters of a goal | `quests.json`, `feats.json`, `action.parameters` | `name` |
| Skills and skill groups | `skill-tree.json` | `nodeId`, `groupId` |
| Loot rules, tiers, pools and profiles | `loot-rules.json`, `loot-contents.json` | `name` |
| Loot of destroyed ARCs | `arc-loot.json` | `item` |
| ARC spawners | `maps/<map>/arc-spawners.json` | `id` |
| The legs of a walking ARC | `arcs/<name>.json`, `walking.stance` | `bone` |
| Shockwaves and lasers | `arcs/<name>.json` | `capability` |

An added entry goes last. That matters in three places:

- a later **loot rule** wins over an earlier one, so yours wins, also over the shipped rules for containers it covers;
- an earlier **type pool** or **pool of loose items** wins over a later one for the same container or tag. Change the
  shipped pool instead of adding a second one for it;
- a new **week of the Envoys** comes after the shipped ones.

## When Host refuses to start

Host merges and checks everything before it starts, and names your file, the place in it and the problem:

```text
my-changes: /srv/ares/my-changes/player-damage.json: damageMultiplyer: ARES knows no such field
my-changes: /srv/ares/my-changes/trader-offers.json: [offerId 5]: $remove has nothing to take out: the content below does not have it (any more)
```

This can also happen after an update, when ARES renamed or dropped something you change. Nothing is lost: compare your
file with the new one in `content/`, and correct or delete the entry it names.

Files that don't end in `.json` are ignored, so you can keep notes or backups in the folder.

## Good to know

- **Changes somebody else made** come as [plugins](../plugins.md). Yours win over them. The settings of a plugin go into
  `my-changes/plugins/<id>.json`, [with only what differs](../plugins.md#change-a-plugins-settings).
- **Updating ARES:** delete the old `content/` and put the new version over the old one ([step by step](../../README.md#update)). No version holds a
  `my-changes/`, `plugins/` or `ares-host.conf`, so yours stay.
- **You edited `content/` before:** copy only the values you changed into `my-changes/`, then put the shipped `content/`
  back.
- **Where the folder is:** `my-changes-dir` in `ares-host.conf`, relative to that file.
- **What the raids read:** with changes, Host writes the merged files to `ares-host.run/content` next to
  `ares-host.conf` at every start and passes that folder to every Raid. Look there to see the result. Don't edit it: the next
  start replaces it. Without changes, Host and the raids read `content/` directly.
- **Prefer a window over JSON?** [ARES-Editor](https://github.com/NobodyByName/ARES-Editor) edits everything in `content/` and saves
  only your changes into this folder.
