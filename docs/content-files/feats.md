# Feats

[All content files](README.md)

`feats.json` holds the feats and the weekly milestones, and when they change. Their words are in
[`quest-texts.json`](quests.md#texts), by the feat's id.

Every player has one feat of each tier, Easy, Medium and Hard, for a day. They run from the start, count in raids like the
goals of [quests](quests.md), and pay when the raid that finished them is over, whether the player got out of it or not. Each
gives pass points and milestone points. The milestones ask for 4, 8 and 12 milestone points in a week, and pay pass points too.
The points go into a [Reward Pass](reward-passes.md).

## Fields

| Field | Meaning |
| --- | --- |
| `enabled` | `false` takes feats and milestones away. The feats players had rest until it is `true` again. |
| `resetHour` | The hour, in UTC, at which feats change: 0 to 23. |
| `weeklyResetDay` | The day on which the milestones start over at that hour, in English. Players lose their milestone points then. |
| `rerolls` | How many of their feats a player may swap for another one of the same tier, a day. Swapping is free. |
| `currencies` | The points feats give, by their technical names. |
| `feats` | The feats players can get. |
| `milestones` | The milestones. Every player has all of them. |

A feat is written like a [quest](quests.md#quests), with these differences:

- `cadence` is `DAILY`, or `WEEKLY` for a milestone.
- `tags` holds one tag, the tier. Players get one feat of each tier there is.
- Only `completeRewardPackage` gives something. The menu shows its first item as the points of the pass, so keep that one first.
- `questEdges` stays empty, and `Deliver` goals are not allowed.
- A feat with a goal marked `notCounted` is never given to anyone, because raids can't count it yet.

This `my-changes/feats.json` changes the feats at 13:00 UTC and gives five swaps:

```json
{ "resetHour": 13, "rerolls": 5 }
```

Changing the hour or the day gives players new feats, or new milestones, the next time they are in the menu.

## Not like the official game

- When the official feats and milestones change isn't known: 00:00 UTC and Monday are guesses, and so are the three swaps a
  day and that the milestone points go with the week.
- Which feats a player gets is drawn for each player and day. How the official game chooses them isn't known.
- For the feat of destroying several ARCs with one Wolfpack, everything its missiles destroy counts, however long they fly.
  Wolfpacks need game data extracted with this version; with older data the feat is given out but can't be done.
- Damage to raiders counts what it takes from their shield too, which is a guess.

## Console commands

| Command | What it does |
| --- | --- |
| `feat <account> list` | Shows the player's feats and milestones, how far they are and when they end. |
| `feat <account> complete <feat>` | Completes a feat and gives its reward, and that of the milestones it reaches. |
| `feat <account> reset <feat>` | Starts a feat over. The player keeps what it gave. |
| `feat <account> roll <feat>` | Gives the player another feat of the same tier. |

A feat is named by its id or its English title; `all` stands for the three feats of the day. None of them but `list` work while
the player is in a raid. The player sees the change when they next return to the menu.
