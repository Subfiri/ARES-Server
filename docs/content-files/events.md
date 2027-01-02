# Live events

[All content files](README.md)

`events.json` holds the live events: when each is on, and which [Reward Passes](reward-passes.md) and [projects](projects.md) belong to it.
While an event is on, those are open. While it is off, nobody can go on with them.

## Fields

Each of the `events` has:

| Field | Meaning |
| --- | --- |
| `name` | Its English name. The console finds it by this name. |
| `state` | `dates`: on by its dates. `on`: always on, with 30 days left on the game's clock, today and every day. `off`: always off. |
| `rewardPasses` | Its Reward Passes, by `battlePassId`. |
| `projects` | Its projects, by `id`. |
| `startAt`, `endAt` | Optional. When it starts and ends, in Unix seconds. Without them, each pass and project keeps the dates of its own file. |

A pass or project belongs to one event at most. One that belongs to none only follows its own dates.

This `my-changes/events.json` switches Flickering Flames on:

```json
{ "events": [ { "name": "Flickering Flames", "state": "on" } ] }
```

And this has it on from 1 to 15 December 2027:

```json
{ "events": [ { "name": "Flickering Flames", "startAt": 1827619200, "endAt": 1828828800 } ] }
```

## Console commands

| Command | What it does |
| --- | --- |
| `event list` | Shows the events, until when they are on, and when their Reward Passes and projects are open. |
| `event on <event>` | Switches an event on for good, whatever its dates. |
| `event on <event> <days>` | Switches it on for that many days, from 1. It ends at the end of the day (UTC) that comes so many days after today, so the game reads the full number all day today. Then it stays off, whatever its dates, until you switch it again. |
| `event off <event>` | Switches it off, whatever its dates. |
| `event dates <event>` | Lets it start and end by its dates again. |

No restart of Host is needed, and the switch stays after one. It counts more than `state` in the file, until the console puts the event back
into the state the file has. Players see the change after restarting the game: it reads its passes and projects once, when it starts.

The game shows the event only with an end that is still to come. An event that is `on` therefore gets one 31 days after the start of the
day (UTC), which the game rounds down to 30 days, all day long. It moves on every day, and Host never closes the event.

## What players keep

- The rewards they got, the points in the pass, and what they gave to a project. All of it is there when the event is on again.
- Points they earn while the event is off go into the next open pass. It stays their pass when the event is back, until they choose the other one.
- A raid that began while the event was on still counts for the quests of its projects.

## Not like the official game

- The event's own screen and its currency are missing.
- Flickering Flames ended on 28 December 2026, so it is off until you switch it on.
- The [Expeditions](expeditions.md) are off too, as the official game has them on a pause. They are no event there.
