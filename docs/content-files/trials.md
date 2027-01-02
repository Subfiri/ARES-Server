# Trials

[All content files](README.md)

`trials.json` holds the Trials of every week, the ranks and the seasons, `trial-texts.json` their words.

Trials open at player level 15. Raids count the five of the week for whoever extracts, and a player's best raid of the week stands. Each star
gives an item at once. The points of the week put a player into a table with everybody on the server who has the same rank, and their place
moves the rank when the week ends. A week without points takes it one down. The end of a season gives what the rank is worth, and the next
season begins two ranks lower.

The weeks have the official dates. The last one ends on 12 January 2027, and on the 14th they start over with the first.

A full stash takes rewards over its slots. A currency that is too much for the wallet is kept with the player's data and comes once there is
room and the menu asks for the Trials again, also after the weeks started over.

An operator can try stars and ranks without a raid:

```text
trial <account> list
trial <account> add 1 3000
trial <account> end-week
```

`add` puts points on top of the player's best raid in a Trial, by its number in the list or its id. `end-week` ends the week for that player
only, and they can earn its points again. The game shows both from its next sign-in or raid: it doesn't ask for the Trials when the player
opens them.

## Fields

| Field | Meaning |
| --- | --- |
| `enabled` | `false` closes the Trials. Players keep their ranks and what they got. |
| `level` | The player level that opens them. |
| `unlockItem` | The item this level gives, by which the game opens them. Leave it as it is. |
| `idleSteps` | How many ranks a week without points costs. |
| `seasonSteps` | How many ranks lower a new season begins. |
| `rewards` | What stars draw from, by name: one of the `item`s, a number from the [item ids](README.md#item-ids), with its `amount` when it is more than 1. One with twice the `weight` comes twice as often. |
| `seasons` | The seasons with their weeks, the `windows`, one after the other. Dates are in Unix seconds. |
| `ranks` | The ranks of every season. |
| `trials` | The Trials of every week. |

### Trials

| Field | Meaning |
| --- | --- |
| `id` | The Trial's id. Accounts keep their progress under it. No quest or goal may have the same. |
| `windowId` | Its week. |
| `imageId` | Its picture, one of the game's. |
| `type`, `parameters`, `mapIds` | What to do, as in the [goals of quests](quests.md#goals). |
| `mapCondition` | Optional. The map condition a raid must have for it, by its asset id. |
| `multiplier` | The points for one of what it counts: one point of damage, one container, one hit. |
| `stars` | The `points` each star takes, and the name of the `reward` it draws from. |

### Ranks

| Field | Meaning |
| --- | --- |
| `id`, `seasonId` | The rank's id, and its season. |
| `index` | Its place, 0 for the lowest. A season needs every number once. |
| `color`, `iconAssetId` | How it looks. |
| `size` | How many players the game says a table has. A table of ARES has as many as there are. For a rank with `topN`, how many get into it. |
| `shares` | What a table does at the end of a week, from the top: this `share` of the players goes `up` so many ranks, or down below zero. They are 1 together. |
| `topN` | Optional. The rank is for the first players of the table below it, whatever that table says. |
| `rewards` | Optional. What it gives at the end of the season, written like those of the [store](store.md#products). |

This `my-changes/trials.json` opens the Trials from the first level on and keeps ranks through idle weeks:

```json
{ "level": 1, "idleSteps": 0 }
```

And this makes the first Trial of the file give twice the points:

```json
{ "trials": [ { "id": 110160484, "multiplier": 400 } ] }
```

Whoever plays alone is first in every table. The plugin [Trials ranks by points](../../SamplePlugins/RanksByPoints/) raises ranks by points
instead.

## Texts

`trial-texts.json` holds the words by language. Every Trial needs an English `description` and every rank an English `title`.

```json
{
  "en": {
    "trials": { "411648073": { "description": "Search Snowpiles", "longDescription": "Search Snowpiles" } },
    "ranks": { "858088362": { "title": "Rookie I", "description": "Rookie I" } }
  }
}
```

The file has the official texts in English and Brazilian Portuguese. Other languages show English until somebody adds theirs.

## Not like the official game

- A table officially has 100 players. On ARES it has everybody with the same rank, however many or few.
- What an idle week and a new season cost is not certain, and neither is that nobody gets a reward for a season they scored nothing in.
- What a single item does, for Trials such as "Damage ARC using a single Trailblazer", is what comes in blows no more than 1.5 seconds apart.
  Only for ARCs destroyed with one throwable, such as a Wolfpack, the raid knows which one it was.
- A raider rides an ARC when their game says that they stand on something that moves, and an ARC is right below them.
- Some Trials can't be done yet, because raids don't have what they ask for: Trailblazers and most parts of ARCs that can be
  thrown, such as Pop Triggers and Fireball Burners; searching destroyed ARCs, Supply Drops and Raider Caches; and disarming the mines of a Locked Gate.
  They stay in their weeks and count nothing.
