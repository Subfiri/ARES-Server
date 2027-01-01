# Quests

[All content files](README.md)

`quests.json` holds the quests of Shani, Celeste, Apollo, Tian Wen, Lance and the Nomadic Envoys, and those of the
[amplified research](workshop.md#amplified-research), `quest-texts.json` their words. The quests of [projects](projects.md) are in a file of their own. Items, goals and quests appear as numeric ids, the way the game's backend names them.

A quest opens once every quest before it is completed. The player accepts it from its trader, and hands it in there once its
goals are done. Every account starts with the quests that nothing comes before, whatever its level. A quest can also open with
something the player does in a raid, such as going to a place, see [below](#hidden-quests).

## Quests

`quests.json` is a list of quests. What a quest leaves out has the game's default.

| Field | Meaning |
| --- | --- |
| `gameAssetId` | The quest's id. Accounts keep their progress under it, so don't change it. |
| `ownerGameAssetId` | The trader who gives it. |
| `questEdges` | The quests that must be completed before it, each with `requiredState` `COMPLETED`. |
| `acceptRewardPackage` | What the player gets for accepting it. |
| `completeRewardPackage` | What the player gets for completing it. |
| `optionalsCompleteRewardPackage` | What the player gets on top when every optional goal is done too, or when the quest has none. |
| `rootObjectiveGameAssetId` | The goal or group everything starts at. |
| `questObjectiveNodes` | The goals and groups, see [below](#goals). |
| `mapIds`, `imageId`, `voiceOver`, `onOpenVideoTag`, `onClaimVideoTag` | What the menu shows and plays with it. |
| `hidden`, `autoAccept`, `autoComplete` | All `true` for a [hidden quest](#hidden-quests), else left out. `autoComplete` alone makes a quest [complete itself](#quests-that-complete-themselves). |

Rewards are items, coins, Raider Tokens, experience (item `1672558715`), cosmetics and unlock items. A cosmetic or unlock the player has
already isn't given again. Without room in the stash for the reward, the quest stays as it is until there is.

### Goals

| Field | Meaning |
| --- | --- |
| `gameAssetId` | The goal's id, unique over all quests. |
| `kind` | `ATOMIC` for a goal. A group is `ALL_OF`, `ANY_OF`, `ANY_OF_EXCLUSIVE` (only the one begun first goes on), `SEQUENCE` (one after the other) or `N_OF`. |
| `childGameAssetIds` | The goals and groups in a group. |
| `requiredCount` | How many of an `N_OF` group must be done. |
| `optional` | The quest is done without it. |
| `notCounted` | ARES can't count the goal yet: it counts as done as soon as the player gets to it. Only for goals that count in raids. |
| `hidden` | The game shows it only once the player gets to it. |
| `roundConstraint` | `IN_ONE_ROUND` when a group must be done within one raid. |
| `action` | What to do: `type`, `amount`, the maps it counts on (`mapIds`, all when empty) and `parameters`. |

`Deliver` goals take the items from what the player owns, stash first, when the quest is completed. `Obtain` goals only want
the player to own them. The other goals count in raids, except the ones marked `notCounted`, see
[below](#not-like-the-official-game).

### Quests that complete themselves

A quest with only `autoComplete` is accepted by the player, but not handed in: it completes itself and gives its reward after
the raid in which its goals are done. Without room in the stash for the reward, it waits for the end of the next raid. When
raids can count none of its goals, accepting it is enough. It can't have `Deliver` or `Obtain` goals, or a reward for optional
goals. The quests of the amplified research work this way, and the game only shows them at the Research Station.

### Hidden quests

A hidden quest never shows in the game. It runs from the moment it opens and completes itself after the raid in which its goals
are done. A quest that names it in its `questEdges` stays away from the player until then.

"The First Nomads" opens this way: the hidden quest before it, `270411957`, asks for a visit to the sphere in the Hidden Bunker
of the Spaceport.

```json
{
  "gameAssetId": 270411957,
  "ownerGameAssetId": 0,
  "hidden": true,
  "autoAccept": true,
  "autoComplete": true,
  "questEdges": [],
  "acceptRewardPackage": {"rewardedItems": []},
  "completeRewardPackage": {"rewardedItems": []},
  "rootObjectiveGameAssetId": 819093792,
  "questObjectiveNodes": [
    {
      "gameAssetId": 819093792,
      "kind": "ATOMIC",
      "childGameAssetIds": [],
      "action": {
        "type": "VisitPOI",
        "amount": 1,
        "mapIds": [594749606],
        "parameters": [
          {"name": "POIVolume", "value": "622524548"},
          {"name": "ExtractionRequired", "value": "false"},
          {"name": "SquadMatesCount", "value": "true"}
        ]
      }
    }
  ]
}
```

- `POIVolume` is the area, by its `assetId` in `quest-targets.json` of the [game data](../game-data.md). Host doesn't start with
  an area the game doesn't have, in any quest.
- `ExtractionRequired` `false` counts the visit even when the player doesn't get out of the raid.
- `SquadMatesCount` `true` counts it for the whole squad when one of them goes there.

A hidden quest can't give rewards yet, and its goals must be ones that raids count. It needs a title too, for the console.

To offer "The First Nomads" from the start, change it in [my-changes](my-changes.md):
`[{"gameAssetId": 848824044, "questEdges": []}]`.

## Texts

`quest-texts.json` holds the words by language, then by quest id. Every quest needs an English title.

```json
{
  "en": {
    "560330958": {
      "title": "Picking Up The Pieces",
      "description": "…",
      "goals": {
        "588563237": { "title": "Loot {0} containers" }
      }
    }
  }
}
```

A goal's `title` is its line, its `description` what the game shows with the mouse on it, and its line when it has no title.
`{0}` stands for the goal's amount.

The file has the official texts in all of the game's languages: `en`, `de`, `es`, `fr`, `it`, `ja`, `ko-KR`, `pl`, `pt-BR`,
`ru`, `tr`, `uk`, `zh-Hans` and `zh-Hant`. Players get those of the language their game is in, from the next time they sign
in. What a language leaves out shows in English, so a quest of your own only needs English texts.

Some languages change a word with the amount. `{0}|plural(one=машину,few=машины,many=машин,other=машины)` picks the word that
goes with `{0}`.

To change one line, name only that line in [my-changes](my-changes.md):
`{"fr": {"560330958": {"title": "Ramasser les morceaux"}}}`.

## Not like the official game

- Raids can't count some goals yet. Where a quest needs one, it's marked `notCounted` and counts as done:
  - Kills with a thrown Fireball Burner: "What Goes Around".
  - The Frigate's guards, power cores and cargo: "Boarding the Frigate" and "Disrupting the Frigate".
  - Scans of crashed ARCs, Supply Drops, armored patrol cars and Deforesters: "To The Skies", "A Better Use", "Armored
    Transports" and "A Prime Specimen".
  - ARC Turbines, Vaporizers and Blaze Grenades: the researches "High-Voltage Exposure", "Beam Resonance Tech" and "Compact
    Combustion Charges".
- Damage to raiders counts by the health and the shield it takes, as in the Codex. That the shield counts is a guess.
- Photos count, but not yet shown in a live run. How much of its target a photo has to show may differ a little from the
  official game. Raid logs each photo as a `raid_photo` event, with how well it shows the targets of open goals.
- The optional goals of "The Trifecta" (a Firefly's fuel tank) and "Sparks Fly" (a sticky grenade) can't be done yet, so
  nobody gets the reward for them.
- Objects of quests don't change when a player uses them: recordings, for example, stay silent.
- The quests of the Outpost are missing. The daily and weekly ones are [feats](feats.md), and [Trials](trials.md) and [projects](projects.md) have files of
  their own.
- Some quests officially open only after a number of raids. In ARES they only wait for the quests before them. For "The First
  Nomads", officially, the visit to the sphere only counts from 18 raids on; in ARES it counts from the first. "Nothing
  Ventured" officially also waits until the player has damaged a Queen or a Matriarch.
- A visit that opens a quest shows its effect after the raid: the trader offers the quest when the player is back in the menu.
  That the official game doesn't say so earlier is a guess.
- "Bombing Run" and "The Right Tool" don't give their emotes: in ARES every player has the same eight and can't own others
  yet.

If a quest can't be finished for any other reason, `quest <account> complete <quest>` completes it by hand.

## Console commands

| Command | What it does |
| --- | --- |
| `quest <account> list` | Shows the open and accepted quests. `list all` shows every quest. |
| `quest <account> accept <quest>` | Accepts a quest for the player, even one that isn't open yet. |
| `quest <account> complete <quest>` | Completes a quest, whatever its goals: gives its reward and takes no items. |
| `quest <account> reset <quest>` | Starts a quest over. The player keeps what it gave. `reset all` starts every quest over. |

`list` shows hidden quests too. To open "The First Nomads" for a player by hand, use `quest <account> complete 270411957`.
To take it away from a player who hasn't been at the sphere, `reset` it.

A quest is named by its id or its English title. None of them but `list` work while the player is in a raid. The player sees
the change when they next return to the menu.
