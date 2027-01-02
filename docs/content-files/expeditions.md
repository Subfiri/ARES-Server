# Expeditions

[All content files](README.md)

An Expedition is a project at the end of which the Raider leaves for good: the player builds a caravan, signs up, and departs with it.
They go on with a new Raider, who starts without experience and with an empty stash, and gets rewards that stay.

The caravans are projects of `projectType` `EXPEDITION` in [`projects.json`](projects.md#expeditions). `expeditions.json` holds the rest: when
players can leave, what a departure takes and what it gives.

**Expeditions are paused in the official game, so they are off.** Type `event on Expeditions` in the console of Host to open them for good,
without waiting for a season.

## When players can leave

The [live event](events.md) "Expeditions" in `events.json` decides:

| State | Meaning |
| --- | --- |
| `off` | Nobody sees an Expedition. Players keep their caravans, and the buff they have. |
| `on` | The caravans can be built and the window is always open. Whoever signs up can leave at once. After the last Expedition comes the first again. |
| `dates` | The caravans can be built from the first window on. Players sign up while one of the `windows` is open, and leave once it is over. |

Nobody leaves at another time than they signed up for. When the state changes, or the window of a player who signed up is gone from the file,
they have to sign up again. So does whoever plays a raid while the event is off.

## Fields

| Field | Meaning |
| --- | --- |
| `windows` | For the state `dates`: when players sign up, from `startAt` until `endAt`, in Unix seconds. Accounts keep the `id`. They must not overlap. |
| `level` | The level that opens the Expeditions, for good. |
| `unlockItem` | The item that shows them in the menu. Players get it at that level. |
| `currencies` | Wallet items that come with them. |
| `skillPoints.worth` | The worth of the stash, the carried items and the coins, in coins, that gives one skill point. |
| `skillPoints.most`, `skillPoints.mostInAll` | The most skill points of one departure, and of all together. |
| `buffs` | What one, two and three departures in a row give, see below. |
| `takes.currencies` | The wallet items a departure takes. |
| `takes.bonusStash` | `true` also takes the stash slots bought from the Nomadic Envoys. |
| `takes.outpost` | `true` also takes the Outpost with everything placed in it. |
| `takes.limitedOffers` | `true` lets the player buy limited offers again. |

This `my-changes/expeditions.json` adds a window in June 2027 and gives a skill point for every 300,000 coins:

```json
{
  "windows": [ { "id": 6, "startAt": 1812067200, "endAt": 1813276800 } ],
  "skillPoints": { "worth": 300000 }
}
```

It needs the event on `dates`.

## What a departure does

| | |
| --- | --- |
| Gone | Level and experience, skills, stash, carried items, stash upgrades, coins, blueprints, the workshop, Scrappy's levels and what he found, the Raider's own statistics. |
| Gone if the player says so | Quests. |
| Kept | Cosmetics and emotes, other currencies, messages with their items, Codex, Reward Passes, Trials, the account's statistics, other projects, unlocked maps, bonus stash slots, the Outpost, limited offers, what Research unlocked. |
| New | 12 stash slots, skill points, the rewards of the caravan and of its departure challenge, and the buff. |

- The stash slots, up to 60, and the skill points stay through all later departures.
- The challenge of a caravan gives a reward for each of its objectives the player has done. None is needed to leave.
- The buff has three parts: `experience` multiplies the experience of a raid, `scrappy` what Scrappy brings, and `repair` adds to the durability a
  repair gives back: 1.1 is 10 % more of a new item. Each departure in a row gives the next one. Who doesn't leave with the next window loses it.
- The [Trials](trials.md) keep the rank and the points, but the new Raider needs their level again to go on with them.
- Nobody can leave during a raid or while looking for one.

Before every departure, Host keeps a copy of the account in its database. Deleting the account deletes its copies too.

## Console commands

| Command | What it does |
| --- | --- |
| `expedition <account> show` | Shows the caravan, the state of the departure, and what the departures so far gave. |
| `expedition <account> build` | Finishes the caravan up to the departure. Takes no items. |
| `expedition <account> signup` | Signs the player up. Needs an open window. |
| `expedition <account> cancel` | Takes the sign-up back. The caravan stays. |
| `expedition <account> depart [quests]` | Lets a signed-up player leave as soon as the window is over. With `quests`, those start over too. |
| `expedition <account> copies` | Lists the copies of the account. |
| `expedition <account> restore <number>` | Puts the account back to one of them. How it is now is kept as another copy. |

The player has to start the game again after `depart` and `restore`. Everything earned since the copy is gone after a `restore`, except in the
new copy, and what the player gave to others since then is there twice.

## Not like the official game

- Expeditions are on a pause there, and nothing says when or how they return.
- The windows opened and closed on the official days; the hour is a guess.
- The amounts of the skill points and the buffs are not confirmed.
- Not known, and so a guess: everything under `takes`, which items count for the four kinds of the Load Stage, which one of two items named
  "Sirena Dorata" Ship Model the fourth caravan takes, and how the Zenith outfit was split over the last two.
- That a defeated Raider gets the experience of the buff too is a guess.
- The chance to catch up on skill points of an earlier Expedition is missing, and so is leaving after a missed sign-up.
