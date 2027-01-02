# Projects

[All content files](README.md)

`projects.json` holds the projects of the Projects tab and the quests they ask for, `project-texts.json` their words. The words of the quests
are in `quest-texts.json`, with [those of all others](quests.md#texts).

## Fields

| Field | Meaning |
| --- | --- |
| `enabled` | `false` takes the projects away. Players keep how far they are, and what they got. |
| `projects` | The projects, in the order the menu gets them. |
| `quests` | The quests of the projects. They have the fields of [every quest](quests.md#quests), with `cadence` `PROJECT` and `autoAccept` `true`. |

### Projects

| Field | Meaning |
| --- | --- |
| `id` | The project's id. Accounts keep their progress under it, so don't change it. |
| `dataAssetId` | The game's own data of the project, with its pictures. The game has it only for its own projects. |
| `projectType` | `GENERAL`, `SEASONAL` for one of an event, or `EXPEDITION` for a [caravan](#expeditions). |
| `startDate`, `endDate` | When it is open, in Unix seconds, unless its [live event](events.md) says otherwise. |
| `requirements.projecRequirements` | The projects that must be done first. The game spells it this way. |
| `phases[].steps` | The steps, done one after the other. |
| `rewards` | What the last step gives on top. |

### Steps and goals

| Field | Meaning |
| --- | --- |
| `id` | The id of the step or goal, unique over all projects. Accounts keep their progress under it. |
| `goals[].goalType` | `CONTRIBUTE_AMOUNT_OF_ITEMS` takes items, `CONTRIBUTE_VALUE_OF_ITEMS` items worth an amount, `COMPLETE_QUESTS` asks for quests. |
| `goals[].targetIds` | The items it takes, by [item id](README.md#item-ids), or the quests. |
| `goals[].targetTags` | The items it takes, by display tag, for a goal that counts their worth. |
| `goals[].amount` | How many of them, or how many coins they are worth when sold. |
| `goals[].rewardPackage` | What reaching the goal gives. |
| `rewardPackage` | What finishing the step gives. |
| `completionVideo`, `completionVideoSources` | The video that plays once the step is finished. |

The quests of a step belong to the player once they get to it, count in raids and complete themselves. An item in a reward that names another
one in its `slots` is a weapon that wears that skin. Without room in the stash for a reward, the goal or step waits.

This `my-changes/projects.json` makes the first goal of Trophy Display take one item instead of three:

```json
{
  "projects": [
    { "id": 530841945, "phases": [ { "id": 200524492, "steps": [ { "id": 892178673, "goals": [ { "id": 393217959, "amount": 1 } ] } ] } ] }
  ]
}
```

### Expeditions

A project of the type `EXPEDITION` is the caravan of an [Expedition](expeditions.md). Players build one at a time, in the order of their
`startDate`. Its last step is the departure, with one goal: the quest `targetIds` names is the departure challenge. Nobody has to do it.
`rewardPackage` comes once for each objective that is done when the Raider leaves, at most `maxRewards` times. `rewards` comes with the
departure too.

## Texts

`project-texts.json` holds the words by language, then by project. Every project and step needs an English title.

```json
{
  "en": {
    "530841945": {
      "title": "Trophy Display",
      "description": "…",
      "longDescription": "…",
      "completedTitle": "Trophy Display Built",
      "completedDescription": "…",
      "about": { "title": "Trophy Display", "description": "…" },
      "steps": { "892178673": { "title": "Roaming Threats", "description": "…" } }
    }
  }
}
```

The file has the official texts in English and Brazilian Portuguese. Other languages show English until somebody adds theirs, and so do
the quests of the projects.

## Not like the official game

- The two projects of Flickering Flames are open while [their event](events.md) is on.
