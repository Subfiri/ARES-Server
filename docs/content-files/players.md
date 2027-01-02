# Players

[All content files](README.md)

- [Damage and death](#damage-and-death)
- [Experience](#experience)
- [Skill tree](#skill-tree)
- [Starting cosmetics](#starting-cosmetics)
- [Emotes](#emotes)
- [Downed flare](#downed-flare)
- [Carried objects](#carried-objects)
- [Mines and traps](#mines-and-traps)
- [Bull Rush](#bull-rush)
- [Augment skills](#augment-skills)
- [Grappling Hook](#grappling-hook)
- [Missiles of throwables](#missiles-of-throwables)

## Damage and death

`player-damage.json` holds what the game data doesn't say. Weapon damage, each zone's multiplier and what shields cover come
from the game data.

| Field | Meaning |
| --- | --- |
| `damageMultiplier` | Multiplies all damage to players. |
| `lethal` | `true`: losing all health downs the player. `false`: health never drops below `healthFloor`. |
| `healthFloor` | The lowest health when `lethal` is `false`. |
| `hitZones.headTop` | Top share of the player's height that counts as the head. |
| `hitZones.legsBottom` | Bottom share that counts as the legs. The body is what's between. |

The hit zones are estimates: the server tests a simple capsule, not the character's bones.

The `downed` section only matters when `lethal` is `true`:

| Field | Meaning |
| --- | --- |
| `carryExcessDamage` | `true`: damage beyond the last health point also reduces the downed health. |
| `immunitySeconds` | How long a player can't be hurt after going down. |
| `bodyLifetimeSeconds` | How long a dead player's body stays. 0: until the raid ends. |
| `keepSafePocketOnDeath` | Whether a dead player keeps what's in their safe pocket. |

## Experience

`experience.json` sets what earns experience in a raid. Host adds it to the player's total when their raid ends,
extracted or not.

Each level gives skill points, set in the [skill tree](#skill-tree). [Quests](quests.md) give experience of their own. Selling, crafting and buying give none.

| Field | Meaning |
| --- | --- |
| `levels` | Total experience each level needs, from level 1. Each must be higher than the one before. |
| `survivalPerSecond` | Experience per second in the raid. |
| `extractionBonus` | Bonus for extracting, as a share of everything else earned (0.2 = 20 %). |

Only the total is saved, so changing `levels` changes the level of every existing account.

**`raiders`**: fighting players outside the squad.

| Field | Meaning |
| --- | --- |
| `damagePerPoint` | Per point of damage. |
| `knockdown` | For downing someone. |
| `knockdownAssist` | For each squadmate who had damaged them. |
| `repeatKnockdownSeconds` | Downing the same player again within this time gives nothing. |

**`arcs`**: fighting each ARC, by name. An ARC that isn't listed gives nothing, but every ARC that ARES spawns must be listed.

| Field | Meaning |
| --- | --- |
| `damagePerPoint` | Per point of damage to its frame. |
| `kill` | For destroying it. |
| `killAssist` | For each squadmate who had damaged it. |

**`interactions`**: using objects, by the game's interaction name (`DA_InteractQuest_…`). One that isn't listed gives nothing.
When an object counts as several interactions, they add up.

| Field | Meaning |
| --- | --- |
| `amount` | Experience given. |
| `category` | Its line on the end-of-round screen: `explore` or `scavenge`. |
| `firstOnly` | `true`: only the first player to use an object earns it. Default `false`. |
| `repeats` | `true`: a player can earn it again from the same object. Default `false`. |

`DA_InteractQuest_BreachDoor` is breaching a door. `DA_InteractQuest_HiddenBunker_DownloadInformation` is retrieving data at a
console of the [Hidden Bunker](hidden-bunker.md). `DA_InteractQuest_LootRaider` is searching a dead raider; the shipped file
doesn't list it. The interactions of each container and destroyed ARC are in the game data's `loot-container-classes.json`.

### Which values are guesses

The official value isn't known for:

- `damagePerPoint` of every ARC except the wasp, hornet, surveyor, leaper, bastion, bombardier, rocketeer and matriarch
- everything for the Frigate's cannon, so it gives nothing
- everything for the Reclaimer
- every `killAssist`
- `knockdown` and `knockdownAssist`
- the amounts for breaching a door, for retrieving data in the Hidden Bunker and for the supply depots

### Console commands

| Command | What it does |
| --- | --- |
| `experience <account>` | Shows the player's total and level. |
| `experience <account> set <total>` | Replaces the total. The player sees it from their next sign-in or raid. |
| `level <account>` | Shows the player's level and total. |
| `level <account> set <level>` | Moves the player to the start of a level, up or down: 0 to the last one in `levels`. The player sees it from their next sign-in or raid. |

## Skill tree

`skill-tree.json` sets the skill points a player earns and what the menu's skill tree offers. What a skill does in a raid
comes from the game data. For now only Broad Shoulders does anything there; the other skills can be unlocked, but have no
effect yet.

| Field | Meaning |
| --- | --- |
| `pointsPerLevel` | Skill points each player level gives. |
| `firstRoundPoints` | Skill points a player gets once they have any experience. In the game this is a reward for the first round played. ARES doesn't count rounds. |
| `tree.nodes` | The skills of the three branches. |
| `tree.groups` | Skills of which a player can take only some. |
| `tree.rootNodeIds` | The first skill of each branch. |

Each node:

| Field | Meaning |
| --- | --- |
| `nodeId` | The node's id. The other lists name nodes by it. |
| `category` | The branch: `Conditioning`, `Mobility` or `Survival`. |
| `characterSkillId` | The skill, by asset id (`character-skills.json` in the game data). |
| `maxLevel` | The most points a player can spend on it. At most what the game's skill has. |
| `minTotalInvestment` | Points the player must have spent in the branch first. |
| `parentNodeIds`, `childNodeIds` | What leads to it, and what it leads to. Both sides must name each other. |
| `requireAllParents` | `true`: every parent needs a point, not just one of them. The menu doesn't show this. |

Each group:

| Field | Meaning |
| --- | --- |
| `nodeIds` | The skills in the group. |
| `maxSelectable` | How many of them a player can take. |
| `minTotalInvestmentOverridePerUnlock` | Points spent in the branch to take the first one, the second one and so on. |

- Keep the shape of the tree. The game's menu has a fixed layout and fits the nodes to it in order.
- Only the skills are saved. The points left are the points earned minus the points spent, never below 0, so an existing
  account gets what its experience is worth.
- A skill you remove, or a rank above a lower `maxLevel`, gives its points back when the player's inventory is next loaded.
  Every other skill already taken is kept, also when the player could no longer take it: after a change of groups, branch
  points or parents, or when the points of a level are lowered. A reset clears it.
- A reset costs coins for each point spent: `skill-reset-coins` in `ares-host.conf`. To hide the reset button, add
  `!enable_skilltree_reset_ui` to `client-feature-flags`.

### Console commands

| Command | What it does |
| --- | --- |
| `skills <account>` | Shows the player's skills and the points left. |
| `skills <account> reset` | Takes back every point, for free. Not during a raid. The player sees it from their next sign-in or raid. |

## Starting cosmetics

`cosmetics-seed.json` sets what a new account's raider and Scrappy start with. Existing accounts don't change.

| Field | Meaning |
| --- | --- |
| `owned` | The cosmetics every new account owns, by technical name (`DA_OI_…`). |
| `look` | What each slot starts with: slot name → item name. |

- Every item in `look` must also be in `owned`, and fit that slot.
- A slot missing from `look` starts with the game's default, which must be in `owned` too.
- To give an item that goes on a skin, such as a colour, list the skin in `owned` as well.

## Emotes

Every player owns the eight emotes of the game's default wheel. The others come from the [store](store.md), the
[Reward Passes](reward-passes.md), [quests](quests.md), [Trials](trials.md), [projects](projects.md) and the
[Nomadic Envoys](stash-and-traders.md#nomadic-envoys), which name them by asset id like any other reward. The player puts the
owned ones on the emote wheel in the menu, also while waiting for a raid, and everybody near sees and hears them there. An
emote is in one slot at a time: the one it takes the place of stays owned. The three emotes for the turned camera belong to
everybody and are on no wheel.

`inventory <account> emotes <name>` gives a player an emote, without putting it on the wheel. Press Tab to go through the
names, or write `all` for every one.

What is not like the official game, or not known:

- The game data has a second wheel, which the menu of the game never fills. ARES shows it empty and takes nothing for it.
- What happens to an emote that gives up its slot isn't known for certain; that it goes back to the other owned ones is a guess.

## Downed flare

`downed-flare.json` sets how a downed player's flare flies. It climbs while drifting in a random direction, then falls until
its time is up. A ceiling stops it.

The shipped flight follows the official one: it climbs about 349 m in 9.5 seconds, drifts 39 to 65 m and falls at about
10 m/s.

| Field | Meaning |
| --- | --- |
| `lifetimeSeconds` | How long the flare exists. |
| `verticalSpeeds` | Climb speed over time, one value every `sampleSeconds`. Positive is up. |
| `sampleSeconds` | Time between those values. |
| `sideSpeedShares` | Drift over time, as shares of the peak drift speed. As many values as `verticalSpeeds`. |
| `peakSideSpeed` | The peak drift speed, drawn between `min` and `max`. |
| `fallSpeed` | Fall speed after the last value. |
| `updatesPerSecond` | How often players receive its position. |
| `cullDistance` | How far away players can see it. `null`: the whole raid. |

## Carried objects

Some objects are carried in both hands: field crates, fuel cells and the power cells of a Harvester. The game files say where
they stand, how hard they are thrown and what a player can't do meanwhile. `carrying.json` sets the rest:

| Field | Meaning |
| --- | --- |
| `lettingGoSeconds` | How long an object stays in the hands of a player who puts it down, from 0 to 0.8. Any longer and it would jump back into their hands on their screen. |
| `cullDistance` | How far away players see an object, in centimetres. |
| `leftOut` | Objects no raid spawns, by technical name (`BP_Carryable_Object` is the field crate). The raid server refuses a name the game doesn't have. |
| `depotsRefill` | Whether a supply depot takes another field crate after its first. Without this field it does. |

These are ARES's guesses:

- Both numbers above.
- A player who dies, extracts or leaves the raid drops the object where they were.
- An object lies where it fell for the rest of the raid, and is never moved back.

### Supply depots

A field crate goes into the hatch of a supply depot. The Dam has six depots, the Spaceport five, the Buried City three and
Riven Tides one. The hatch shuts, the depot's lamps go on, and anyone can take what is inside. Three seconds after it shut, the
hatch opens again.

The game files say which object a depot takes, how long the hatch moves and stays shut, and that there is loot. These are
ARES's guesses:

- What is inside: the pool with the tag `Loot.Activity.ColonyDrop` in [`loot-contents.json`](loot.md#what-it-holds).
- The experience: `DA_InteractQuest_DropColonySupply` in `experience.json` for each crate, which only the player who brought it
  gets, and `DA_InteractQuest_SearchColonySupply` for looking inside.
- The loot is there once the hatch has shut. The lamps go off when someone looks inside.
- A depot takes any number of crates. The loot of a new one joins what is left, as far as there is room, and waits while someone
  is looking inside.

## Mines and traps

The game files say how long a mine or a trap takes to put down and to arm, what sets it off and what it does then. `mines.json`
sets the rest:

| Field | Meaning |
| --- | --- |
| `most` | Most mines in a raid at once, and most traps, at least 1. One more takes the oldest away, but never one that was set off. What is left of a broken trap counts as one and goes first. |
| `cullDistance` | How far away players see a mine or a trap, in centimetres. |
| `jumpSlowing` | Share of its speed a mine that jumped loses each second, besides what gravity does. 0: only gravity slows it. |
| `pushesThroughWalls` | Whether a Pulse Mine, or the blast of a trap, also pushes players and ARCs behind a wall. |
| `arcStunSeconds` | How long a Jolt Mine or a Showstopper stuns an ARC, in seconds. |
| `coilArcStunSeconds` | How long a shock of a Surge Coil stuns an ARC, in seconds. 0: not at all. |
| `arcStunThrust` | Share of their force the thrusters of a stunned flying ARC keep, from 0 to 1. With little of it the ARC sinks to the ground. |
| `gasThroughWalls` | Whether a Gas Mine's cloud also takes stamina from players behind a wall. |

What is missing so far:

- Players don't see on an ARC that it is stunned, only that it sinks or stands still and stops shooting.
- Only bullets damage a mine or a trap. Explosions, another mine's included, and melee attacks do nothing to it.
- A Surge Coil doesn't lure ARCs, which it does in the game.
- In the game, some of the twelve rockets of a Fireworks Box explode and do damage. Which ones isn't in the game files, so here
  all of them are only for show. The box itself does explode when it is shot.

These are ARES's guesses:

- All values above.
- A Pulse Mine pushes its owner and their squad like everyone else. An ARC it pushes doesn't go for its owner.
- A Jolt Mine stuns every kind of ARC as a whole and equally long, big ones included. In the game each part of an ARC can take
  a stun of its own, and a Bully's self-destruct, its fire and the heat of its charge go on. Here everything a stunned ARC does
  is cut short, a charge, a call for others or the wind-up of a self-destruct too. Only one in the air comes down first, and an
  explosion already set off goes off. It doesn't go for the mine's owner.
- A Gas Mine's cloud works on its owner and their squad too, but not on downed players or ARCs. It works from the moment it
  spreads, and staying in it doesn't make it worse.
- A mine stays when the player who put it down dies, extracts or leaves the raid.
- ARCs a mine hurts go for its owner where they stood when they put it down.
- A wall between a mine and an ARC keeps the mine from noticing it, whatever the ARC's size.
- Each shock of a Surge Coil goes to the nearest player or ARC in its sight, its owner included. It stuns every kind of ARC as a
  whole and equally long.
- ARCs hear a Noisemaker from about one and a half times as far as an ordinary gun. The game says how much louder it is; that
  this works as it does for guns is the guess. Each rocket of a Fireworks Box is as loud as that.
- A Remote Raider Flare flies like the flare of a downed raider and burns five seconds longer, as the game says; that it exists
  that much longer too is the guess.
- Traps stay, and are noticed by ARCs, as mines are. What is left of a Surge Coil, a Remote Raider Flare or a Fireworks Box stays
  until the raid ends.
- A Door Blocker fits every door the game says it does, locked doors and doors without power too. Anybody can breach the door,
  which then opens if it would without the blocker. A door that power opens by itself opens and loses its blocker. A door that
  was breached before gives no breach items and no first-time quest progress when a blocker on it is breached.
- No mine or trap does anything to a player in the pod of an extraction capsule while `podProtection` in
  [`extraction-capsules.json`](extraction-capsules.md) is on.

## Bull Rush

`bull-rush.json` sets how hard a raider with the Bull Rush skill pushes the first raider or ARC they run into. The rush does
no damage, and an ARC turns on the raider who rushed it.

| Field | Meaning |
| --- | --- |
| `raider` | The push of another raider, squadmates included. |
| `arc` | The push of an ARC. It works like a [bullet's](arc-combat.md#bullet-force), so heavy ARCs hardly move. |
| `full` | The force of an ordinary rush: `verySmall`, `small`, `medium`, `heavy`, `veryHeavy` or `none`. |
| `weak` | The force of a rush that starts with less than 40 stamina, or right at the start of a sprint. |

All four values are guesses, and so is that an ARC gets the same push as a raider and turns on whoever rushed it.

## Augment skills

`augment-skills.json` sets what the skills of augments do where the game data doesn't say. All values must be above 0.

| Field | Meaning |
| --- | --- |
| `antiTickDetachDelaySeconds` | Looting Mk. 2: seconds until Ticks that hold on to the raider are thrown off. |
| `emergencyAdrenalineStamina` | Looting Mk. 3 (Cautious): stamina the raider gets in all when their shield breaks. |
| `emergencyAdrenalineSeconds` | Seconds over which that stamina comes in. |
| `emergencyAdrenalineCooldownSeconds` | Seconds before another break of the shield gives stamina again. |
| `emergencySmokeCooldownSeconds` | Tactical Mk. 2 and Mk. 3 (Smoke): seconds before another break of the shield drops a Li'l Smoke Grenade again. |
| `revivalTopUpDurationSeconds` | Tactical Mk. 3 (Healing): seconds the cloud heals after a revive. |
| `revivalTopUpMaxEffectDurationSeconds` | Seconds the cloud can be seen. |
| `revivalTopUpHealthPerSecond` | Health everyone in the cloud gets back per second. |
| `revivalTopUpPeriodSeconds` | Seconds between two steps of that healing. |
| `revivalTopUpRadiusCm` | How far the cloud reaches, in centimeters. |
| `revivalTopUpCooldownSeconds` | Seconds before another revive leaves a cloud again. |

The stamina and how long it takes are those of the game's weak Adrenaline Shot. The seconds before the next stamina and before
the next smoke grenade are guesses: the game only says that there is a fixed time. The smoke itself is that of a Li'l Smoke
Grenade. That it drops from the middle of the raider's body, and that it also does when the hit downs the raider, are guesses too.

## Grappling Hook

`grappling-hook.json` sets what using the Grappling Hook costs. How far it flies, how fast it reels in and how a raider swings
on its rope are the game's own rules, which players' games run themselves, so they can't be changed here.

| Field | Meaning |
| --- | --- |
| `durabilityPerHook` | Durability lost for each hook that held on to something, once it is back in hand, as a share of a new item's durability: from `0` (never wears) to `1` (gone after one). |

A throw that catches nothing costs nothing. At no durability the hook can't be thrown any more. The setting `gear-wear-rate`
in `ares-host.conf` multiplies this loss, as it does that of weapons and shields: with `0` nothing wears.

The value is a guess: the game gives a wear of 0.02 for a use of this item, but not what counts as a use.

## Missiles of throwables

`thrown-missiles.json` sets what the game data leaves open about the missiles that a Seeker Grenade, a Wolfpack and a Comet
Igniter send out. How far they look for ARCs, how many there are, how they steer and what they do come from the game data.

| Field | Meaning |
| --- | --- |
| `seekerAimsAfterSeconds` | Seconds until the missile of a Seeker Grenade turns to its ARC. Until then it flies straight on and does no harm. |
| `wolfpackSpeed` | The fastest a Wolfpack's missile flies, in centimeters per second. |
| `lifetimeSeconds` | Seconds after which a missile that hit nothing is gone. |

All three are guesses. The game data names 0.2 seconds for the first, but nothing in it seems to use that. For a Wolfpack's
missiles it names two speeds: 1000 when they leave, which is the value here, and 2000 as the most they can do.

That a missile no longer steers once the part it flies at has broken off is a guess too.

What is simpler than in the official game: on ARCs that fly, every missile goes for the middle instead of a part; other ARCs don't
hide one from a Wolfpack; and a Wolfpack's missile that hits a raider doesn't push them.
