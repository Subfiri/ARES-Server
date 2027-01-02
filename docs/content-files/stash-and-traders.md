# Stash and traders

[All content files](README.md)

These files use the game backend's own format, so items appear as numeric asset ids (`gameAssetId`,
[how to find them](README.md#item-ids)).

## Stash

`stash.json` defines two chains of container tiers. Each tier has a number of slots
(`slotConfig.numberOfSlots`) and an `upgrade` to the next one.

| | Stash | Bonus stash |
| --- | --- | --- |
| What it is | The normal stash | The Stash Expansion sold by the Nomadic Envoys |
| New accounts own | The first tier | The first tier |
| Upgrades cost | Coins | Scrap value |
| Override prices in `ares-host.conf` | `stash-upgrade-coins` | `bonus-stash-upgrade-value` |

- **You can't change how many slots a container has**, neither here nor in `loadout.json`. The game knows the number of each
  container and shows it empty with any other, although the items are still there. Host refuses such a change in
  `my-changes/`, and also adding or removing a container. It can't check edits in `content/` itself.
- A player with more items than slots keeps them all. The game is told that the rest have no slot, and they take the next
  ones that get free. The player can swap items, but put nothing more in until there is room. Only the rewards of quests and
  projects still go in, and what they extract with from a free loadout, up to the slots of the largest stash. Host's log then has a line with `"player_data":"fuller_than_stash"`.
- A carried item whose slot is gone, for example after the backpack got its real size back, or no longer takes it moves to the stash, and
  so does an item on furniture of the Outpost. Host logs `"player_data":"carried_without_slot"`.
- A player who bought a size that is no longer one of the upgrades in the file gets the largest one that is. Host logs
  `"player_data":"unknown_stash_container"`.
- What a player extracts with from a free loadout is lost when it doesn't fit into a full stash. Host logs
  `"player_data":"loot_without_room"` with the number of stacks.
- Bonus stash slots count as stash slots, and so do the 12 that come with every departure of an [Expedition](expeditions.md):
  `expeditionContainers` lists their containers, from the first departure on.
- Both overrides take one price per upgrade in the file.

### Paying in scrap value

The player hands over accepted items worth at least the price. Accepted items are listed by id (`itemIds`) or by
display tag (`itemTags`). An item's worth scales with its durability, as when selling it. **Overpaying gives no change.**

## Trader offers

`trader-offers.json` lists every offer. The fields you'll most likely edit:

| Field | Meaning |
| --- | --- |
| `cost` | The price Host charges: item amounts, or a [scrap value](#paying-in-scrap-value). |
| `costPackage` | The same price for the game client. In [`my-changes/`](my-changes.md) set only `cost`: this one follows. A new offer needs both, and Host refuses to start when they differ. Empty for a scrap value. |
| `rewardPackage` | What the player gets. |
| `requiredItems` | Items the player must own to buy it, such as a trader tier. |
| `limited.maxAmount` | Stock per player. 0 is unlimited. |
| `limited.refreshInterval` | Seconds between restocks. 0 never restocks. |

Restocks are counted from 00:00 UTC on 1 January 1970, so a daily offer (86400) restocks at 00:00 UTC. Every `offerId`
must be unique, across the Envoys' offers too.

### Console commands

| Command | What it does |
| --- | --- |
| `offers <account>` | Lists the limited offers the player bought in the current period, and when they restock. |
| `offers <account> reset` | Restocks all of the player's limited offers. |
| `offers <account> reset <offer-id or title>` | Restocks one offer. |

The player sees a reset from their next sign-in.

## Nomadic Envoys

`envoy-offers.json` holds a list of weeks, each with its own offers in the trader offer format. Host sells one week at a
time, in order, and starts over after the last one.

| Setting in `ares-host.conf` | Meaning |
| --- | --- |
| `envoy-rotation-start` | When the first week goes on sale (UTC). |
| `envoy-rotation-days` | How many days each week lasts. |

- Leave `startDate` and `endDate` at their "no date" value (`-62135596800`): the rotation sets the dates.
- An offer with `refreshInterval` 0 has its full stock again when its week comes back around.
- Cosmetic rewards go to the player's customization and [emotes](players.md#emotes) to the emotes, not the stash.

## Unlock items

`unlock-items.json` defines the invisible items that `requiredItems` can ask for, such as trader tiers and some workshop
recipes.

Officially, player levels, quests and other progress grant them. In ARES every account owns them all, and gets any missing ones at sign-in. Each must
be unique, not stackable, have a `maxAmount` of 1, and not be an item the game data already has.

## Free loadout

`free-loadout.json` sets what a raider gets who goes into a raid with a free loadout. Items appear by technical name, not
by asset id.

| Setting | What it does |
| --- | --- |
| `augment`, `shield` | The augment and the shield of every kit. |
| `kits` | The kits to choose from; the raider gets one of them at random. |

Each kit has:

| Setting | What it does |
| --- | --- |
| `weapon` | The weapon. |
| `backpack`, `quickUse` | The items in the backpack and in the quick use slots. Each entry fills one slot with `quantity` of its `item`, so more than a full stack needs several entries. |
| `weight` | How likely the kit is, against the others. 1 when left out. |

- The kits are those the [ARC Raiders Wiki](https://arcraiders.wiki/wiki/Loadout) lists. It doesn't say how likely each one is, so all
  are equally likely, which is a guess.
- The raider's own loadout stays as it is.
- What the raider extracts with goes to the stash. What doesn't fit there is lost, which is a guess.

## Other item files

| File | What it holds |
| --- | --- |
| `loadout.json` | The loadout: its slots, the standard frame and its places (backpack, quick use, safe pockets, weapons, shield, melee). |
| `item-recycling.json` | What recycling one of each item gives. Items not listed can't be recycled. |
| `item-quality-levels.json` | The quality level of an item's menu description, by technical name. Items not listed have 0. |
