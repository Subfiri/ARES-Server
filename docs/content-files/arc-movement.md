# ARC spawners and movement

[All content files](README.md) · [ARC awareness](arc-awareness.md) · [ARC combat](arc-combat.md)

- [Spawners](#spawners): where ARCs appear
- [Movement](#movement): how they fly
- [Rolling](#rolling): how Pops, Fireballs, Comets and Surveyors roll
- [Crawling](#crawling): how Ticks walk and climb, and how Shredders and Skulkers hover over the ground
- [Walking](#walking): how Leapers, Bastions, Bombardiers, Queens, Bullies and Matriarchs walk on their legs
- [Standing](#standing): how Turrets and Sentinels look around
- [Floating](#floating): how a Turbine drifts through the sky, lands and takes off

## Spawners

`maps/<map>/arc-spawners.json` lists the ARC spawners of one map, in a folder by the
[map's world name](README.md) (such as `TheDam_02_P`). Which of them a raid uses, and when their ARCs come back, is in
[ARC population](arc-population.md).

| Field | Meaning |
| --- | --- |
| `id` | Unique on its map. |
| `label`, `class` | The spawner's name and class in the game. |
| `location`, `yaw` | Position (`[x, y, z]`) and heading. |
| `enemyTable` | The game's enemy table for this spawner: the ARCs it can spawn. |
| `routes` | The map paths its ARCs follow while idle. They must exist on the map. |
| `groupSearchRadius` | How far they wander from each home point along their route. |
| `spawnAreaRadius` | Radius of the area they spawn in. ARES doesn't use it yet. |
| `posts` | Optional: the places a [standing](#standing) ARC can spawn at instead of around the spawner. |

Each time a spawner with `posts` brings an ARC, it takes the next one, in an order drawn for the raid:

| Field | Meaning |
| --- | --- |
| `location` | A point just off the floor, wall or ceiling it stands on (`[x, y, z]`). The ARC stands on what is behind that point, at most 5 m away. |
| `rotation` | `[pitch, yaw, roll]` in degrees. Its up points away from the surface, so a roll of 180 hangs it from a ceiling. |
| `guardPoints` | The points it looks at by turns while idle. Empty: one ahead to either side. |
| `loops` | `true` to go from the last guard point to the first, `false` to go back the way it came. |

The positions on every map but the Dam come from an older build of the game, so some ARCs can appear a little off from
where they do in the supported one. Fifteen spawners the game names are left out because their position isn't known: nine
on Pendola Pass, three on Buried City, two on Spaceport and one on Blue Gate. A raid that picks one of them has no ARC
there.

| Map | Left out |
| --- | --- |
| Pendola Pass | `BP_SplineStaticSpawner_Large_C_UAID_ECE7A707B1813F1803_1420979986`, `…_1557467989`, `…_1602882991`, `…_1616647993`, `…_1669101995`; `BP_SplineStaticSpawner_Large_C_UAID_ECE7A707B181401803_1200798173`; `BP_SplineStaticSpawner_Large_C_UAID_ECE7A707B181810903_2078054604`, `…_2134540606`; `StaticSpawner_UAID_30C5995BDFEEA90C03_1968441896` |
| Buried City | `BP_SplineStaticSpawner_Large_C_UAID_ECE7A707B1813B1803_1641920281`, `…_1737822283`; `BP_SplineStaticSpawner_Large_C_UAID_ECE7A707B1813C1803_1154642461` |
| Spaceport | `BP_SplineStaticSpawner_Large_C_UAID_BCFCE753915F3C1803_1826968323`; `BP_SplineStaticSpawner_Large_C_UAID_BCFCE753915F431803_1717828479` |
| Blue Gate | `SplineStaticSpawner_UAID_BCFCE753915F4A1803_1729519940` |

## Movement

`movement` in a flying ARC's file, such as `arcs/wasp.json`. The others have one of these instead: [`rolling`](#rolling) (Pop,
Fireball, Comet, Surveyor), [`crawling`](#crawling) (Tick, Shredder, Skulker) or [`standing`](#standing) (Turret, Sentinel, the Frigate's cannon).

| Section | Covers |
| --- | --- |
| Top level | [Idle flight](#idle-flight) |
| `engagement` | [Alert and combat flight](#alert-and-combat) |
| `pathing` | [Finding a way around obstacles](#pathing) |
| `contact` | [Bumping into other ARCs](#contact-with-other-arcs) |
| `physics` | [Its body, and how it reacts to hits](#physics) |

**The useful ones for difficulty** are in `engagement`: `standOffDistance`, `minStrafeSpeed` / `maxStrafeSpeed`,
`transitSpeed`, `searchRadius` and `leashDistance`. The rest is fine tuning.

## Idle flight

An idle ARC wanders along its route from one home point to the next, pausing at each.

| Field | Meaning |
| --- | --- |
| `cruiseSpeed` | Top speed. |
| `acceleration`, `deceleration` | How fast it speeds up and brakes (cm/s²). |
| `velocityBlend` | How much of the new velocity it takes on each 1/30 s, 0 to 1. Lower is smoother. |
| `turnRate` | Turn speed, in **radians** per second. |
| `pitchPerSpeed` | Degrees it leans forward per m/s. |
| `bankPerTurnRate`, `maxBank` | Degrees it leans into turns per °/s of turn, and the most it leans. |
| `hoverHeight` | Height above the ground. |
| `bodyRadius` | Size of its body for collisions. |

Where it goes:

| Field | Meaning |
| --- | --- |
| `homePointSpacing` | Distance between home points, as a multiple of the spawner's `groupSearchRadius`. |
| `minHomePointSpacing` | The least distance between them. |
| `replanSeconds` | How often it picks a new direction. |
| `probeAngles`, `probeDistance` | Directions it checks for free space, and how far. |
| `wanderShare` | How far it strays from the home point toward free space, 0 to 1. |
| `arriveDistance` | How close counts as arrived. |
| `minDwellSeconds`, `maxDwellSeconds` | How long it pauses. |
| `turnBackChance` | Chance to turn back instead of moving on. |

## Alert and combat

What a flying ARC does once it notices something (`engagement`):

1. **Notices**: it brakes and turns toward it.
2. **Investigates**: if a noise is close enough, it flies to a point with a clear view and looks around.
3. **Fights**: it hovers at a distance from its target, strafing.
4. **Searches**: after losing its target, it checks spots around where the target was heading.
5. **Returns** to its route once idle.

### Flying

| Field | Meaning |
| --- | --- |
| `noticeSeconds` | Time it spends on step 1. |
| `transitSpeed` | Top speed when investigating, searching or catching up. |
| `transitDistance` | In combat, it catches up at that speed when farther than this from its position. |
| `acceleration`, `jerk` | How fast its speed changes (cm/s²), and how abruptly that starts and stops (cm/s³). |
| `arrivalResponse` | How quickly it settles at its destination. Lower is gentler. |
| `maxClimbSpeed` | Top speed up or down. |
| `maxYawRate`, `yawAcceleration` | Top turn speed (°/s), and how fast it gets there (°/s²). |
| `yawRateResponse` | How closely its turning follows. Replaces the one in `physics`. |
| `hoverSpeed`, `transitHoverSpeed` | Which of the [`physics.speeds`](#physics) it uses normally, and at `transitSpeed`. |
| `clearance` | Room it keeps around its body. |
| `reactionSeconds` | How far ahead it watches for obstacles, beyond its braking distance. |
| `leashDistance` | How far it goes from its route while alert or fighting. |
| `returnDistance` | How close to its route it must get to resume idling. |

### Fighting

| Field | Meaning |
| --- | --- |
| `standOffDistance`, `standOffSpread` | Distance it keeps from its target, and how much that varies between fights. |
| `minHeight`, `maxHeight` | Height it keeps above its target. |
| `minStrafeSpeed`, `maxStrafeSpeed` | Sideways speed. |
| `strafeSeconds` | Average time before it changes side and speed. |
| `repositionSpeed` | Top speed for small moves. |
| `dashDistance` | It dashes when its position is farther than this. |
| `minDashSpeed`, `maxDashSpeed` | Top speed of a dash, drawn each time. |
| `stopToShoot` | `true`: hovers in place from its wind-up until its weapon has cooled down, then moves on. |
| `moveInCoolDown` | Optional, `true`: one that stops to shoot moves on as soon as its weapon starts to cool down. |
| `shotMoveAngle` | How far around its target it may move after such a shot, 0 to 180. |
| `repositionSeconds` | How often it checks that it can still see its target from its position. |
| `probeAngles` | If it can't, the angles around the target it tries next. |

### Finding a point with a view

It tries points in rings around what it wants to see, and takes the one with the best score. A clear view is worth 1.

| Field | Meaning |
| --- | --- |
| `vantageRadii`, `vantageHeights` | Distances and heights to try. |
| `vantageBearings` | How many directions to try. |
| `sightClearness` | How clear of foliage the view must be. 1 is fully clear. |
| `vantageTravelWeight` | Score lost per 10 m it lies from the ARC. |
| `vantageHeightWeight` | Score lost per 10 m of height. |
| `vantageTurnWeight` | Score lost for being on the far side. |
| `vantageChecksPerStep` | Checks per 1/30 s. Higher finds a point sooner but costs more CPU. |

### Looking around and searching

| Field | Meaning |
| --- | --- |
| `lookAroundSeconds`, `lookAroundAngle` | How long it looks around when investigating, and how far it turns each way. |
| `stimulusLookSeconds` | How long a searching ARC looks toward a new noise. |
| `pursuitLeadSeconds` | It searches around where its target would be after this long at its last seen speed. |
| `searchRadius` | Size of the search area. |
| `searchProbes` | Number of spots it checks there. |
| `searchSightRange` | A spot is checked once seen clearly from at most this far. |
| `searchDwellSeconds` | Pause at each point it searches from. |

## Pathing

How it gets around trees, buildings and the ground (`pathing`).

| Field | Meaning |
| --- | --- |
| `clearance` | Room it tries to keep around its body. |
| `clearanceCost` | How strongly it avoids flying close to obstacles, 1 to 100. |
| `lookAhead` | How far ahead on its route it looks for obstacles. |
| `detourMargin` | How much of the route it keeps before and after a detour. |
| `cornerSeconds` | How wide it rounds corners: its speed × this. |
| `avoidBlockers` | `true`: also avoids [bushes and tree canopies](arc-awareness.md#bushes-and-tree-canopies). |
| `blockerMargin`, `blockerCost` | Room it keeps from them, and how strongly it avoids flying through (1 to 100). |
| `heuristicWeight` | 1 to 10. Higher finds paths faster, but less direct ones. |
| `maxExpansions` | How much of the map one search may cover before giving up. Too low, and an ARC inside a large building finds no way to another floor and waits. |
| `expansionsPerStep` | How much of that it does per 1/30 s. Higher is faster but costs more CPU. |

Raid logs where an ARC is each time it backs out of a tight spot as a `raid_arc_back_out` event, and when it is inside
something solid or went through a surface as a `raid_arc_inside` event.

## Contact with other ARCs

ARCs steer around each other and never overlap. In a collision, the lighter one is pushed more. `contact` can be left out.

| Field | Meaning |
| --- | --- |
| `radius` | Its size to other ARCs. |
| `avoidRadius` | Room it keeps when steering around them. 0 turns avoiding off. |
| `avoidLookAhead` | How far ahead it looks for them. |
| `avoidSeconds` | The same in time, for when they approach fast. The farther of the two counts. |
| `upBias` | How much it passes over rather than beside, 0 to 1. |
| `bounciness` | How much speed a collision gives back, 0 to 1. |
| `knockSpeed` | A bump that changes an idle ARC's speed by this much knocks it off its route, like a bullet does. |

A crash damages an ARC that is fighting or already hit, by its
[`collisionDamage`](arc-combat.md#damage-to-arcs). An idle ARC takes no crash damage.

## Physics

Its body, and the controller that keeps it in the air (`physics`). This takes over from idle flight when it's hit. The values
depend on each other, so change one at a time.

The Vaporizer's shape, its thrusters, its `speeds`, its `hitMultipliers` and how broken thrusters slow it down come from the game.
Its weight is worked out from its shape. The force of its thrusters and its `turnRate` are guesses, and what isn't known of how it steadies
itself is the Rocketeer's, as are its senses.

### Reaction to hits

| Field | Meaning |
| --- | --- |
| `hitMultipliers` | How hard it's pushed by each [bullet force](arc-combat.md#bullet-force). |
| `hitsPerSecond` | How many hits of each bullet force push it within a second. More hits only do damage. |
| `recoverySpeed` | Which of the `speeds` it recovers with. |
| `recoveryPush` | `true`: pushes itself back to where it was hit. |
| `calmSeconds` | Time without a hit before it goes back to idle flight. |
| `settledSpin`, `settledTilt` | It must also turn slower (°/s) and tilt less than this. |

### Body

| Field | Meaning |
| --- | --- |
| `mass` | In kg. |
| `centerOfMass` | `[x, y, z]`, X forward and Z up. |
| `inertia` | Resistance to rotation around each axis (kg·cm²). |
| `linearDamping`, `angularDamping` | How fast movement and rotation die down, per second. |
| `corners` | Optional. The outermost points of its body, `[x, y, z]`. It lies on them once it is dead or has fewer than three thrusters left; without them it lies on its `bodyRadius` sphere, which nothing stops from turning. |
| `wreckCorners` | Optional. The same for its wreck, once the parts that come off it are gone; without them the wreck lies on `corners`. It matters for a large ARC such as the Rocketeer: a wreck that lies too high is out of a raider's reach. |

### Controller

| Field | Meaning |
| --- | --- |
| `speeds` | Five presets, `verySlow` to `veryFast`: `maxLean`, `rotationSpeed` (**radians** per second) and `additionalForce` (extra push, cm/s²). |
| `tiltResponse`, `tiltRateResponse` | How fast it corrects its tilt, per second. |
| `yawRateResponse` | How fast its turning follows, per second. |
| `minLookAhead` | Distance to its destination from which it leans fully. |
| `minLiftShare` | Least share of its thrust that counts as lift when tilted. |

### Thrusters

Thrusters can be shot off. With too few left, the ARC falls.

| Field | Meaning |
| --- | --- |
| `thrusters` | Position of each thruster. |
| `thrusterBones` | The part each one belongs to, in the same order. |
| `thrusterResponse` | How fast each thruster's force changes, per second. |
| `maxThrusterForce` | The most one thruster can push (kg·cm/s²). |
| `downforceFactorAllow` | How much a thruster may pull down to help balance. 0: it only pushes. |
| `destroyedThrusterUnstableFactor` | How much broken thrusters make it wobble, 0 to 1. |
| `keptThrustShare` | With broken thrusters, the least thrust it keeps for lift while balancing, 0 to 1. |
| `omniDirectional` | `true`: with broken thrusters, it turns its nose away from the working ones. |
| `brokenThrusterSpeedMultipliers` | Slows its `speeds`: the first entry with one thruster broken, the second with two, and so on. |

## Rolling

`rolling` in `arcs/pop.json`, `arcs/fireball.json`, `arcs/comet.json` and `arcs/surveyor.json`: how a ball rolls over the
ground. The values of the Fireball, the Comet and the Surveyor are mostly the Pop's. It looks like a ball but moves like a wheel: it rolls about one axle, has to turn
that axle to change direction, and leans into turns. ARES simulates it as a solid ball with friction, so bumps, slopes, steps
and hits act on it by themselves. Idle, it rolls from place to place around where it spawned. In combat it chases its target,
and attacks once it is close: see [ARC combat](arc-combat.md). When it loses sight of its target, it goes on at its chase
speed to where it last knew it to be, and searches around there. It finds its way with the game's own ground navigation data.

**The useful ones for difficulty** are `chase.speed`, `turnRate` and `grip`.

### Speed

| Field | Meaning |
| --- | --- |
| `idle`, `alert`, `chase` | `speed`, and the most `acceleration` and `braking` (cm/s²), while it roams, searches and chases. It speeds up less the closer it gets to its speed (`wheel.driveGain`). |
| `stopBraking` | How hard it brakes to a stop, such as after it lands from its leap (cm/s²). |
| `turnRate` | Turn speed, in **radians** per second. |
| `grip` | Most sideways acceleration (cm/s²). Lower makes it turn wider at speed. |
| `minTurnFactor` | Least share of its speed it slows down to for a corner on its way, 0 to 1. |
| `head.flipAngle` | To set off more than this many degrees to the side, it brakes and its head turns over the top. Less, and it turns while it rolls. 90 to 180; 180 turns this off. |
| `head.flipSpeed` | How slow it must roll to turn over (cm/s). |
| `head.turnRate` | How fast its head turns, in degrees per second. |
| `head.easeSeconds` | How gently it ends turning over: longer slows down sooner. |
| `slopeFactors` | What its speed is multiplied by on a slope, by `degrees` (negative is downhill). |

### Rolling like a wheel

`wheel`. These shape how it feels more than how hard it is. `friction` and `balanceLag` are guesses.

| Field | Meaning |
| --- | --- |
| `friction` | How well it grips the ground: the most friction pushes, as a share of what presses it down. |
| `driveGain` | How hard it speeds up for each cm/s it is short of its speed. Higher reaches its speed sooner. |
| `effortGain` | How fast it tries harder while it stays too slow, such as up a slope. |
| `slopeAssist` | Share of a slope's pull its drive makes up for right away, 0 to 1. |
| `slowAngle` | Facing more than this many degrees off its way, it goes slower, down to nothing at `head.flipAngle`. |
| `spotTurnAngle` | Standing, it turns on the spot by at most this many degrees. To look farther around it rolls in a tight curve. |
| `pushHeight` | How far above its centre the push acts that takes it around a turn (cm). Higher leans it more into turns. |
| `balanceSeconds`, `balanceRate` | How long it aims to take to come upright, and the fastest it does (**radians** per second). |
| `balanceLag` | How slowly it answers to being tipped, in seconds. Longer leans it more. |
| `looseLean`, `looseSeconds` | After a turn it keeps leaning by up to this many degrees, 0 to 30, and how long it aims to take to come upright from there. |
| `stopSpring`, `stopDamping` | Stopping, it rolls a little too far and back: how hard it is pulled back (per second squared), and how fast that dies down (per second). A `stopSpring` of 0 stops it dead. |

`head`. How the ring around the ball tips and sways. Only for looks, and all estimates.

| Field | Meaning |
| --- | --- |
| `head.forwardTip` | How far it tips forward while it speeds up, and back while it brakes, in degrees for each 1000 cm/s². Set several times stronger than measured in the original game (about 1.5), so that it shows. |
| `head.swaySeconds`, `head.swayDamping` | How long the ring takes to sway forward and back once (0.3 to 10), and how soon that dies down: 0 never, 1 without swaying past level. |
| `head.tip`, `head.tipSeconds` | How far a knock, a leap or running into someone throws it off level, in degrees for each 100 cm/s its speed changes, and how long that takes. It levels again once the ball steers on. |

### Where it goes

| Field | Meaning |
| --- | --- |
| `roam.radius`, `roam.minDistance` | Farthest from its home it goes, and the shortest move. |
| `roam.maxSeconds` | Gives up on a place it hasn't reached after this long. |
| `roam.minPauseSeconds`, `roam.maxPauseSeconds` | How long it pauses between moves. |
| `roam.openSeconds` | Optional: in each pause it opens a side of its ball to scan for this long, as a Surveyor does. Left out: it stays closed. |
| `search.radius` | How far around the last known place it searches. |
| `search.lookSeconds`, `search.turnSeconds` | How long it looks around at each place, and the time between its turns there. |
| `search.watchesFirst` | Optional, `true`: a noise only makes it stop and look that way. It goes searching once it has fought someone. |
| `maxIdleDrop`, `maxChaseDrop` | Deepest ledge it drops off by choice, chasing or not. |
| `maxSlope`, `stepHeight` | Steepest ground and highest step it can roll up. |
| `stuckSeconds` | Counts as stuck after wanting to move for this long without getting anywhere. |
| `replanSeconds` | How often it looks for a new way to a moving target. |

### Its body

| Field | Meaning |
| --- | --- |
| `bodyRadius`, `mass` | Size of the ball, and its mass in kg. The mass is a guess; it only changes how far hits and other ARCs push it. |
| `hitMultipliers` | How hard it's pushed by each [bullet force](arc-combat.md#bullet-force). |
| `knockSeconds` | How long a hit leaves it rolling freely before it steers again. |
| `linearDamping`, `angularDamping` | Share of its speed it loses per second, and of its spin while it is off the ground. |
| `bounciness` | Share of its speed it bounces back with, 0 to 1. A guess. |
| `contact` | [Bumping into other ARCs](#contact-with-other-arcs), as for flying ones. Its `radius` is that of the ring, wider than the ball. A bump of `knockSpeed` or more leaves it rolling freely for `knockSeconds`. Rolling ARCs also spin each other where they touch, by `wheel.friction`. `bounciness` and `knockSpeed` are guesses. |

## Crawling

`crawling` in `arcs/tick.json`, `arcs/shredder.json` and `arcs/skulker.json`: how an ARC moves close over the ground. Many of
these values are guesses.

- A **Tick** walks, and climbs to a ceiling to wait there. When nobody is near, it looks for a ceiling close to where it
  spawned, walks below it, climbs up, turns over and stays. Where there is none, it roams on the ground. In combat it
  [jumps at its target](arc-combat.md#jumping-at-players), or runs after it when it can't.
- A **Shredder** hovers. It roams, and in combat it goes straight up to its target to
  [throw shrapnel](arc-combat.md#shrapnel). It leans ahead as it goes.
- A **Skulker** hovers too, but keeps its distance: it [shoots and hides](#shooting-and-hiding) by turns. Its body tilts with
  the ground, and leans to the side whose thrusters are shot off.

| Field | Meaning |
| --- | --- |
| `idleSpeed`, `alertSpeed`, `chaseSpeed` | Its top speed while it roams, on its way to a ceiling or a noise, and in combat. |
| `acceleration` | How fast it speeds up and slows down (cm/s²). |
| `turnRate` | Turn speed, in degrees per second. |
| `maxSlope`, `stepHeight` | Steepest ground and highest step it walks up. |
| `maxDrop` | Deepest step it walks down. |
| `stopDistance` | How near to its target it stops. |
| `replanSeconds` | How often it looks for a new way to a moving target. |
| `roam` | As for [rolling ARCs](#where-it-goes), without `openSeconds`. |
| `perch` | Optional: how it climbs to a ceiling. Left out: it never climbs. |
| `perch.radius` | How far from where it spawned its ceiling may be. 0: it never climbs. |
| `perch.minHeight`, `perch.maxHeight` | Lowest and highest ceiling it climbs to. |
| `perch.maxTilt` | How far from level the ceiling may be, in degrees. |
| `perch.climbSpeed` | How fast it climbs. |
| `perch.turnSeconds` | How long before the end of its climb it starts to turn over. |
| `perch.giveUpSeconds` | It gives up on a ceiling it doesn't get below within this long. |
| `gravity` | How fast it falls faster (cm/s²). |
| `uprightSeconds` | How long it takes to turn upright in the air. |
| `bodyRadius`, `mass`, `height` | Size of its body, its mass in kg, and how far its middle is from the surface it moves on. |
| `eyeHeight` | Optional: how far above its middle it sees from. |
| `hovers` | Optional, `true`: it hovers instead of walking on legs, and stays upright on slopes unless it has `tilt` or `lean`. |
| `brokenThrusterMultipliers` | Optional, with `hovers`: slows it down as its thrusters are shot off, or a leg with thrusters. The first entry is for one thruster lost, the second for two, and so on. |
| `brokenThrusterMultipliers[].speed` | Multiplies its top speeds and `acceleration`, 0 to 1. 0: it stays where it is. |
| `brokenThrusterMultipliers[].turnRate` | Multiplies its `turnRate`, 0 to 1. |
| `tilt` | Optional, with `hovers`: its body tilts with the ground, and to the side whose thrusters are shot off. Only the Skulker has it. |
| `tilt.thrusters` | Where each thruster is: `ahead` of its middle and to the `right`, at least one at each corner. The order is that of the ARC's parts; don't change it. |
| `tilt.reach` | How far above or below the slope it stands on the ground under a thruster may be to count. |
| `tilt.settleSeconds`, `tilt.rate` | How long the last bit of a tilt takes, and its fastest tilt in degrees per second. |
| `tilt.play` | How far off the ground's slope it may be before its thrusters push it back at once, in degrees. |
| `tilt.lostThrusterLeans` | How far it leans over with one thruster lost, with two, and so on, in degrees, 0 to 45. It doesn't lean with two lost at opposite corners, or with all lost. These are guesses. |
| `tilt.groundedHeight` | How far its middle is above the ground once all its thrusters are lost. A guess. |
| `lean` | Optional, with `hovers` and without `tilt`: it leans ahead on its way and comes upright where it stops. Only the Shredder has it. |
| `lean.slowest`, `lean.fastest` | How far it leans at `idleSpeed` and at `chaseSpeed`, in degrees, 0 to 45. |
| `lean.settleSeconds`, `lean.rate` | How long the last bit of a lean takes, and the fastest it leans in degrees per second. |

### Shooting and hiding

`skirmish` in a crawling ARC's file, for one that also has [`shooting`](arc-combat.md#shooting), such as `arcs/skulker.json`.
It stops where it sees its target and shoots. After each burst it slips out of its target's sight, waits there, then looks
for a place to shoot from again.

**The useful ones for difficulty** are `hide.chance`, `hide.minSeconds` and `hide.maxSeconds`.

| Field | Meaning |
| --- | --- |
| `minDistance`, `maxDistance` | Nearest and farthest from its target it looks for a place to shoot from. It also doesn't shoot from farther. |
| `facingAngle` | It shoots only at a target at most this many degrees off where it faces. |
| `targetHeight` | How far above its target's feet it looks to tell whether a place is in sight. |
| `patienceSeconds` | It leaves its place after this long without firing, or after half of it when it has no clear shot. |
| `moveSeconds` | It gives up on a place it doesn't reach within this long. |
| `hide.chance` | How often it hides after a burst, 0 to 1. Otherwise it goes straight to another place to shoot from. |
| `hide.minDistance`, `hide.maxDistance` | How far from where it is it looks for a hiding place. |
| `hide.minSeconds`, `hide.maxSeconds` | How long it waits there. |

## Walking

`walking` in `arcs/leaper.json`, `arcs/bastion.json`, `arcs/bombardier.json`, `arcs/queen.json`, `arcs/bully.json` and
`arcs/matriarch.json`: how an ARC walks on its legs. Each foot stands on the ground, then steps to where the body will need
it, and the body follows the ground under its feet. It roams along its spawner's `routes`, without the parts of them that it
can't reach, and turns back where a long part is missing. The slower an ARC turns, the more it slows down before a corner.

A Queen and a Matriarch walk differently. How they carry their weight, when they lift which foot, where they go and when they
use which attack all comes from the game data, so most of `walking` does nothing for them: only `bodyRadius`, `height`, `belly`,
`head` and `replanSeconds` count. Game data from an older version lacks that. Raid then
warns when it starts, and the two walk as the other fields say, come near their target, never stomp, and stand where they are
while they notice nobody. Extract the game data again to get the real thing.

**The Leaper, the Bastion and the Bombardier can also walk as they learned to** (`trained`): physics moves the body and legs, and a small
neural network of the game decides where the joints turn. Such an ARC stumbles, slips and catches itself,
stands up high on its legs where it stops, and drops while it is stunned or staggers. A Bastion and a Bombardier also walk
sideways and backward, so that their body faces the player they noticed, and their head sways on its neck. The game
data has to hold these networks, which needs [an older copy of the game](../game-data.md). Of the fields below,
only the speeds, `turnRate`, `stopDistance`, `replanSeconds`, `height`, `bodyRadius`, `head` and `maneuvers` count then, and
the networks decide themselves how near they get to the speeds. A Bastion and a Bombardier never learned to run: any speed
over 500 is 500 to them, and they hardly get faster than they are. `turnRate` does nothing for a Leaper, and for the other two
it only counts while they turn on the spot. Lost legs slow an ARC down by
themselves, and it stays where it is once the `speed` of `limps` is 0. Without the networks,
or with `trained` set to `false`, all three walk by the numbers below.

How the Leaper steps, stands and sways at a walk is measured on the original game's. Its steps at a run, how high it lifts
its feet, slopes over 30 degrees and how it limps are guesses. The size of the Bastion's legs comes from the game. Its speed,
its steps, how fast its head turns and how near it comes are measured on the original game's; how it walks up slopes and how
it limps are guesses. The Bombardier's speed, steps, slopes up to 30 degrees and how fast its head turns are measured on the
original game's while it roamed. That it is no faster in a fight, and how it limps, are guesses. The size of the Bully's legs
and its two speeds, a walk and a run once it noticed someone, come from the game. How it steps, turns, takes slopes and limps
are guesses; that it keeps so much of its speed with one, two or three legs lost follows from how far the game expects it to
get with them.

How a Bastion and a Bombardier roll from side to side as they walk, how much taller they stand than they walk, and how far
they lean to the outside of a turn are measured on the original game's. That a Bully and a Leaper lean as far as they do is a
guess.

The Queen's size and legs come from the game. Her walking speed, her steps at that speed, where her feet stand and how fast she
turns and turns her head are measured on the original game's while she was calm. Her speed in a fight (`chaseSpeed`), how fast she
gets there (`acceleration`) and the speed of her steps then follow from the game's own settings. How near she comes (`stopDistance`),
how high she lifts her feet in a fight, slopes and how she limps are guesses.

The Matriarch has the Queen's legs and walks like her. Where her feet stand and how high her body is are measured on the original
game's; the rest is the Queen's.

**The useful ones for difficulty** are `chaseSpeed` and `limps`.

| Field | Meaning |
| --- | --- |
| `trained` | Whether it walks as it learned to, where the game data holds how. `false` if left out. Not for an ARC with `stomp` or `trample`. |
| `idleSpeed`, `alertSpeed`, `chaseSpeed` | Its top speed on level ground while it roams, on its way to a noise, and in combat. |
| `acceleration` | How fast it speeds up and slows down (cm/s²). |
| `turnRate` | Turn speed, in degrees per second. |
| `stopDistance` | How near to its target it stops. |
| `replanSeconds` | How often it looks for a new way to a moving target. |
| `bodyRadius`, `mass`, `height` | Size of its body, its mass in kg, and how far its middle is above the ground it stands on. |
| `rise` | How much higher than `height` its middle is while it stands still, in centimetres. 0 if left out. |
| `lean` | How far its body leans to the outside of a turn: degrees for each degree per second it turns. 0 if left out. Times `turnRate` it has to stay below 45. |
| `belly` | How far its body reaches below its middle: it keeps that much room above the ground, and lies that high once it is dead. 60 if left out. |
| `ankleHeight` | How high above the ground its legs end, for an ARC with feet of their own below them. 0 if left out. |
| `stance` | Where each foot stands under it (`forward`, `right`), and when in its stride it steps (`phase`, 0 to 1). `bone` names the leg. |
| `strides` | How it steps at some speeds, slowest first. Between two of them it steps in between. |
| `strides[].seconds` | How long a stride takes, in which each foot steps once. |
| `strides[].standing` | Share of a stride that a foot stands. |
| `strides[].lift` | How high a foot is lifted. |
| `strides[].bob`, `strides[].sway` | How far its body goes up and down, and how many degrees it rolls from side to side: to its right in the first half of a stride, or to its left when `sway` is negative. |
| `climbs` | Its share of its speed (`share`) on some slopes in degrees (`slope`), from the steepest downhill, which is negative, to the steepest uphill. |
| `limps` | How it goes on after it lost legs: the first entry is for one leg lost, the second for two, and so on. |
| `limps[].speed` | Share of its speed and turn rate it keeps. 0: it stays where it is, low over the ground below it. |
| `limps[].height` | Share of its `height` it keeps. Without any leg left it lies on the ground, whatever this says. |
| `limps[].sag` | How much lower its body hangs where a leg is gone. |
| `head` | The head that turns on its body and carries its eyes and its gun. Leave it out for an ARC that looks where its body faces. |
| `head.bone`, `head.turnRate` | Which part that is, and how fast it turns, in degrees per second. A player who runs around it faster stays ahead of its gun. |
| `head.gunTilt` | How far the gun on it tilts up and down, in degrees, 0 to 90. It holds its fire at anyone higher or lower than that. A guess. |
| `head.slumpDegrees` | How far it hangs to its right while the ARC [staggers](arc-combat.md#staggering), in degrees, -90 to 90; to its left below 0. It doesn't hang when left out. |
| `maneuvers` | [What it does near its target](#near-its-target). Leave it out for an ARC that only stops there. |

### Near its target

`maneuvers` in the `walking` of `arcs/bully.json` and `arcs/bastion.json`: what an ARC does once it is within `stopDistance` of
its target. It stands there while it sees the target. Behind a wall, it looks for a place around the target from which it sees it,
and goes there. When there is none, such as for a player deep inside a building, it goes from place to
place until there is.

A Bully also draws back now and then, then comes back. Near its target it fires its shotgun, and farther away it lobs its
shells, which need a longer way (`shooting.start.minDistance`).

What makes a place good (`weights`), when an ARC looks for another one and when a Bully draws back follow the game's own
settings. How far from its target it looks for a place is a guess. A Bombardier has no `maneuvers`: on the original game's
servers it would rather stay behind cover than see its target. A Queen and a Matriarch have none either: what they do in a fight
comes from the game data.

**The useful ones for difficulty** are `retreat.restSeconds` and `pause.seconds`.

| Field | Meaning |
| --- | --- |
| `minDistance`, `maxDistance` | Nearest and farthest from its target it looks for a place. `maxDistance` is at least `stopDistance`. |
| `targetHeights` | How far above its target's feet it looks to tell whether a place is in sight: one height for a crouched player and one for a standing one. |
| `unseenSeconds` | How long its target must be out of sight before it looks for another place. |
| `weights` | What makes one place better than another. Each number is how much that counts; only how they compare matters. |
| `weights.inSight` | It sees its target from there. |
| `weights.aside` | The place is to the side as seen from its target. 0 when left out. |
| `weights.nearTarget`, `weights.nearSelf` | The place is near its target, or near the ARC. 0 when left out. |
| `retreat` | Optional: how it draws back. |
| `retreat.within` | It only does so when its target is this near, and turns back once it is farther away than this. |
| `retreat.minDistance`, `retreat.maxDistance` | How far from its target it goes. |
| `retreat.ahead` | While it still runs, it runs on past its target instead: to a place around a point this far beyond it. |
| `retreat.restSeconds` | How long after one such run the next one may start. |
| `pause` | Optional: how it stands for a moment while it sees its target. |
| `pause.within` | It only does so when its target is this near. |
| `pause.seconds`, `pause.restSeconds` | How long it stands, and how long after that it may do so again. |

## Standing

`standing` in `arcs/turret.json` and `arcs/sentinel.json`: how an ARC that never leaves its place turns its gun. It sees along
its gun, so it only notices players the gun points near to. Idle, it looks at its post's guard points by turns. Alert, it
turns to where it last noticed something, and in combat to its target. It shoots at most as far off its gun's direction as
its weapon allows, so a player who runs around it fast enough stays ahead of its gun.

`arcs/frigatecannon.json` has one too. That cannon hangs under the Frigate and turns to the places it
[shells](arc-combat.md#barrage), at `turnRates.combat`; its shells go there even when the gun isn't there yet. Its
`turnRates` come from the game, its `bodyRadius` and `mass` are guesses.

**The useful ones for difficulty** are `turnRates.combat` and `turnRates.idle`.

| Field | Meaning |
| --- | --- |
| `turnRates` | Fastest turn of its gun while `idle`, `alert` and in `combat`, in degrees per second. The ones for combat are guesses. |
| `guard.angle` | It has reached a guard point once its gun is this many degrees from it. |
| `guard.seconds` | How long it looks at a guard point before it goes on to the next. |
| `gunHeight` | Height of its gun and eye over the surface it stands on. |
| `bodyRadius`, `mass` | Size of the ball other ARCs bump into, and its mass in kg. Nothing moves it. |

## Floating

`floating` in `arcs/turbine.json`: how a Turbine moves. It comes in 80 metres above the ground, drifts from place to place 20 to
30 metres up, and leans and sways as it goes. After a while without a fight it looks for a wide, flat place under the open sky,
[lays its mines](arc-combat.md#mines-lightning-and-a-hot-hull) around it, comes down and stands on its four legs for three
minutes, or until somebody hurts it enough or touches it. In a fight it stays in the air. Who hurts it makes it faster, and it
keeps away from them for a while.

Its speeds, times, heights, distances, how it leans and the curves it comes down and takes off along are the game's. Guesses are
`bodyRadius`, `mass`, `landing.maxStep`, that the sway works like a spring, and that it goes toward its target in a fight.

**The useful ones for difficulty** are `takeoff.afterSeconds` and `takeoff.damage`: on the ground its cores are open.

| Field | Meaning |
| --- | --- |
| `bodyRadius`, `mass` | Size of the ball that collides with the map and other ARCs, in centimetres, and its mass in kg. |
| `standHeight` | How high its middle is above the ground it stands on, in centimetres. |
| `startHeight` | How high above the ground it comes into the raid, in centimetres. |
| `drift.speed`, `drift.hurtSpeed`, `drift.climbSpeed` | Its speed, its speed for `drift.hurtSeconds` after it was hurt, and its speed up and down, in centimetres per second. |
| `drift.easeDistance` | It slows down this near to where it goes. |
| `drift.response`, `drift.maxAcceleration` | How quickly its speed follows what it wants, and the most it changes by, in centimetres per second per second. Lower makes it heavier. |
| `turn.idle`, `turn.alert`, `turn.combat` | How fast it turns about itself, in degrees per second. Below zero is the other way round. |
| `turn.response` | How quickly it takes up another turn. |
| `lean.upShare` | How upright it stays at full speed, from 0 to 1. |
| `lean.stiffness`, `lean.damping` | How hard it is pulled back upright, and how soon it stops swinging. |
| `lean.swayFrequency`, `lean.restSway`, `lean.sway` | How fast it sways, and how hard while it hovers and at full speed. |
| `roam.minHeight`, `roam.maxHeight` | How high above the ground it floats. |
| `roam.radius`, `roam.combatRadius` | How far away the next place is at most, and in a fight. |
| `roam.arriveDistance`, `roam.waitSeconds` | It has arrived this near to a place, and waits there for so long. |
| `roam.keepAwaySeconds`, `roam.keepAwayRadius`, `roam.keepAwayHalfAngle` | For how long after it was hurt it keeps away from its target, how far from them the places lie, and how far to the side of the straight way, in degrees. |
| `landing.afterSeconds` | How long it is in the air before it lands. |
| `landing.radius`, `landing.openRadius`, `landing.maxStep` | How far away it looks for a place to land, how wide the place has to be, and how uneven at most. |
| `landing.legParts` | It only lands with this many of the eight upper and lower parts of its legs. |
| `landing.arriveDistance` | It starts to lay its mines and come down this near to being above the place. |
| `landing.speed`, `landing.curve` | How fast it comes down, and along which curve: the share of the way it is down after so many `seconds`. |
| `landing.reach`, `landing.settleSeconds` | It feels the ground from this far above, and sets down on it in this time. |
| `landing.upShare`, `landing.maxLean`, `landing.brokenLegLean` | How much it stays upright on a slope, how far it leans at most, and how far toward a broken leg, in degrees. |
| `landing.stuckSeconds` | It takes off again when something holds it up for this long. |
| `takeoff.afterSeconds` | How long it stands. |
| `takeoff.damage`, `takeoff.damageSeconds` | It leaves early after this much damage within that time. |
| `takeoff.touchSeconds` | It leaves early while somebody has touched it at most this long ago. |
| `takeoff.height`, `takeoff.speed`, `takeoff.curve` | How far up it goes at least, how fast, and along which curve: a multiple of the height after so many `seconds`. |
| `middleHeight` | How far the ball that collides is above the place the ARC is at, in centimetres. Left out, 0. |
| `ferry` | Only for a Reclaimer: [its way to the ship](#docking-at-the-frigate). |

### Docking at the Frigate

`floating` in `arcs/reclaimer.json` is how a Reclaimer moves. It has no legs: with `landing.settleSeconds` at 0 it sinks the last
bit to the ground by itself. It stands there for about half a minute. Up at the [ARC Frigate](map-conditions.md#arc-frigate) it takes
one of five places at the stern, hangs there for 15 seconds and leaves again.

A raider who holds **Disrupt** on one for three seconds turns it around: one on the ground puts up its
[shield](arc-combat.md#shield), takes off and carries everybody on it up to the ship, and one at the ship leaves. That can be done
again after 20 seconds. Without the hold it goes up and down by itself.

It has no weapon and sees nobody. It only notices who hurts it, touches it or stands on it. Then it alerts the ARCs within 100 metres,
lands, and takes off in a hurry for the ship after half a minute.

Its speeds, times and scores, the places and the way to them come from the game. Guesses are `mass`, `standHeight`, `bodyRadius`, `middleHeight`, the
heights and distances of `roam`, `landing.radius`, `landing.maxStep`, and in `ferry` the fields marked below. How it steers to its
place is built from the game's numbers, since the game files don't hold the steering itself.

**The useful ones for difficulty** are `ferry.arrivals.most` and `ferry.arrivals.everySeconds`: with `most` at 0 none come.

| Field of `ferry` | Meaning |
| --- | --- |
| `docking.approachSeconds`, `docking.speed`, `docking.turnSpeed` | It flies so fast that it would reach its place in this time, but no faster than this, and turns at most this many degrees per second. |
| `docking.behindDistance`, `docking.aboveDistance` | It first flies to this far behind and above its place, in centimetres. |
| `docking.entryDistance` | It asks for a place when it is this near to where ARCs fly in, in centimetres. |
| `docking.awayDistance`, `docking.shipRadius` | How far behind that it flies around the ship, and how far from the middle of the ship it lands and roams at least. Guesses. |
| `docking.settledDistance`, `docking.settledAngle` | It hangs at its place once it is this near to it, and turned this well, in degrees. |
| `habits.roamScore`, `habits.landScore`, `habits.shipScore` | How much it likes to float about, to land and to go to the ship. It does what it likes best. |
| `habits.landSeconds`, `habits.shipSeconds` | It likes landing and the ship fully again after so long. |
| `habits.shipCrowd`, `habits.shipFull` | From more than this many at the ship on it likes going there less, and not at all with this many. |
| `habits.standSpread` | It stands up to this much longer or shorter than `takeoff.afterSeconds`. |
| `habits.fightAirSeconds`, `habits.fightStandSeconds` | In a fight it lands after so long in the air, and takes off in a hurry after standing for so long. |
| `habits.dockedSeconds`, `habits.leastDockedSeconds` | How long it stays at the ship, and how long at least when it is breached there. |
| `habits.waitSeconds` | It gives up when it finds no place, or gets no farther on its way there, for this long. A guess. |
| `touch.distance`, `touch.height`, `touch.standDistance` | It feels a player this near to the point this high above it, and one who stands on it this near. `height` and `standDistance` are guesses. |
| `throw.within`, `throw.speed`, `throw.rise`, `throw.turn` | Destroyed this near to its place at the ship, it is thrown away from it this fast, this fast upward, and topples this fast, in degrees per second. |
| `arrivals.most`, `arrivals.everySeconds` | How many there are at most, and how long it takes until the next one comes. That one comes each time is a guess. |
| `arrivals.distance`, `arrivals.apart` | How far from the ship and from each other they come. |
| `arrivals.fromPlayers` | How far from every player they come at least. A guess. |

Raid logs each landing and docking as `raid_arc_ferry`, each take-off as `raid_arc_takeoff` and each breach as `raid_arc_breached`.
