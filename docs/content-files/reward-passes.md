# Reward Passes

[All content files](README.md)

`reward-passes.json` holds the Reward Passes and what their levels give.

[Feats and milestones](feats.md) pay pass points. When the player is back in the menu, those go into the pass they chose, and every level
they reach takes its points and gives its reward by itself. Players who bought the Premium Pass in the [store](store.md) get its premium
reward too. Once a pass is done, the points go on with the next one that is open. A reward the stash has no room for waits, with
everything after it.

## Fields

| Field | Meaning |
| --- | --- |
| `enabled` | `false` takes the passes away. Points are kept, and so is what players have of the passes. |
| `pointsFrom` | The currency that becomes points of a pass, by its technical name. It is the one feats pay. |
| `items` | Items the passes need that no other file or the game data has: the ones that show that a player has a pass, and things to learn that they give. |
| `passes` | The passes. The first open one is the one new players start with. |

### Passes

| Field | Meaning |
| --- | --- |
| `battlePassId` | The pass's id. The game finds its name and pictures by it, so a new id has none. |
| `name` | Its English name, only for the messages of ARES. |
| `assetId` | An item every pass names. Keep it. |
| `points` | The currency of the points in this pass. |
| `startAt`, `endAt` | When it is open, in Unix seconds. Players keep what they got from a pass that is over. |
| `freeItem`, `premiumItem` | The items that show that a player has the pass, and that they bought it. Both are in `items`. |
| `pages[].pageId` | The page's id. |

### Entries

Each of a page's `entries` is one reward:

| Field | Meaning |
| --- | --- |
| `entryId` | The entry's id. Accounts keep what they got under it, so don't change it. |
| `level` | Its level, from 1. |
| `cost` | The points it takes. |
| `rewards` | What it gives: `item`, a number from the [item ids](README.md#item-ids), `amount` when it is more than 1, and `parts` for what sits in it, such as the parts of an outfit. |
| `premium` | Optional. `true` for players who bought the pass only. |
| `shown` | Optional. What the menu shows instead of `rewards`, such as an outfit in the color the entry gives. `hidden` leaves an item out of the list. |
| `style` | Optional. How its card looks. |

This `my-changes/reward-passes.json` opens Flickering Flames again, until 2030:

```json
{ "passes": [ { "battlePassId": 105471473, "endAt": 1893456000 } ] }
```

And this gives five Raider Tokens at the first level of Frozen Trail, for 50 points:

```json
{
  "passes": [
    {
      "battlePassId": 138034030,
      "pages": [ { "pageId": 170179020, "entries": [ { "entryId": 675242460, "cost": 50, "rewards": [ { "item": 941631263, "amount": 5 } ] } ] } ]
    }
  ]
}
```

## Not like the official game

- Raids play only the eight emotes every raider has. The ones a pass gives are owned, but can't be played yet.
- Flickering Flames ended with its event. What becomes of the points in a pass that ends isn't known: ARES keeps them.
