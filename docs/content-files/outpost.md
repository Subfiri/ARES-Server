# Outpost

[All content files](README.md)

`outpost.json` holds the Outpost: its rooms, their slots, the furniture and how a player moves in. `outpost-offers.json` lists what it sells.

A player gets there with the project [Sheltered Retreat](projects.md). Once it is done, the game moves them in by itself with the offer
`moveIn`: the workshop goes, its stations stand in the first room from then on, and Scrappy has a place there too. Every room more opens the
next level, whose reward pays for another room. Six pieces of furniture and stations can be stored at a time, as the menu of the game shows no
more.

## Fields

| Field | Meaning |
| --- | --- |
| `project` | The project a player finishes first. `0` lets everybody move in, but the game only asks for it after its own project. |
| `levelGroup`, `roomCounter` | How the game finds the levels and counts the rooms. Keep them. |
| `levels[].rooms` | How many rooms reach the level. |
| `levels[].rewards` | What it gives, by its number in `recipe-unlocks.json`. |
| `moveIn` | The offer that moves a player in. `rewardPackage` is the first room, with what stands in it: each of the room's `slots` names an item by its `aliasInstanceId`. |
| `definitions` | The rooms (`OutpostRoom`), slots (`OutpostSlot`) and furniture (`OutpostFurniture`). |

A room or piece of furniture lists its slots in `slotConfig.slotAssetIDs`. A slot lists what it takes in `slotConfig.allowedSlotAssetIds`. The
game has a 3D scene for each room, so its slots must stay as they are. The slots of shelves, tables and the like take items from the stash.

What taking furniture apart gives is in `item-recycling.json`, with [all other items](stash-and-traders.md#other-item-files).

## Offers

`outpost-offers.json` has the fields of the [workshop's offers](workshop.md#recipes), in these groups:

| Group | What it sells |
| --- | --- |
| Rooms | The rooms. An unlock in the `cost` is used up with it. |
| Furniture | Every piece of furniture. Each asks for its unlock. |
| Furniture designs | Turning a design into that unlock. |
| Research Station I to III | Designs for research points. |

This `my-changes/outpost-offers.json` makes the first bed cost a single wooden plank:

```json
[ { "name": "Furniture", "offers": [ { "offerId": 929822656, "cost": [ { "gameAssetId": 1086410133, "amount": 1 } ] } ] } ]
```

## Not like the official game

- 24 of the 103 furniture designs can't be found yet: nothing in ARES drops or sells them.
- Nobody can visit the Outpost of someone else.
- What stood in a slot is stored when something else is put there. That is a guess.
- The items on a piece of furniture go back to the stash when the piece is stored, and it can't be stored while they don't fit there. That is a
  guess too.
- Four upgrades of workshop stations are rewards of the rooms, as in the official game. Accounts that had them before the Outpost keep them.
