# ARC combat

[All content files](README.md) · [ARC movement](arc-movement.md) · [ARC awareness](arc-awareness.md)

- [Shooting](#shooting): when and how ARCs fire
- [Flamethrower](#flamethrower): when and how a Firefly burns
- [Self-destruct](#self-destruct): when a Pop or a Comet blows itself up
- [Charging](#charging): when a Comet or a Surveyor rams its target
- [Shrapnel](#shrapnel): when a Shredder throws its fragments
- [Barrage](#barrage): how the Frigate's cannon shells the ground
- [Shotgun](#shotgun): when a Bully fires the shotgun it has next to its launcher
- [Walking into players](#walking-into-players): what the bodies and legs of walking ARCs do to players in their way
- [Throwing players off](#throwing-players-off): how some ARCs get rid of players who stand on them
- [Jumping at players](#jumping-at-players): when a Tick jumps, and how it holds on
- [Shockwaves and long jumps](#shockwaves-and-long-jumps): how a Leaper attacks
- [Lasers](#lasers): which laser a Queen or a Vaporizer fires, and when
- [Shield](#shield): when a Matriarch or a Vaporizer puts up a dome
- [Mines, lightning and a hot hull](#mines-lightning-and-a-hot-hull): what a Turbine does to players
- [Stomping](#stomping): when a Queen or a Matriarch stomps at a player
- [Trampling](#trampling): how the feet of a Queen and a Matriarch hurt
- [Calling others in](#calling-others-in): how a Snitch scans, alerts and calls, how a Spotter alerts, and whom a Bombardier and a Matriarch call
- [Damage to ARCs](#damage-to-arcs)
- [Staggering](#staggering): which broken parts stop a large ARC for a moment
- [Bullet force](#bullet-force): how hard your bullets push them

Each ARC ARES can spawn has its own file in `arcs/`, such as `arcs/wasp.json`. Wasps, Hornets, Rocketeers, Turrets, Sentinels,
Skulkers, Bastions, Bombardiers, Bullies, Queens and Matriarchs shoot. The others don't: Fireflies and Fireballs [burn](#flamethrower), a Pop [blows itself up](#self-destruct),
a Comet [charges](#charging) first, a Surveyor only charges, a Shredder [throws shrapnel](#shrapnel), a Tick
[jumps at players](#jumping-at-players), a Leaper [jumps and lets out shockwaves](#shockwaves-and-long-jumps), a Snitch
[calls others in](#calling-others-in) and a Spotter alerts them. A Queen and a Matriarch also [stomp](#stomping) at players and
[trample](#trampling) whoever is near their feet, a Queen [lets out a shockwave](#shockwaves-and-long-jumps)
and fires [lasers](#lasers), and a Matriarch [shields herself](#shield). Her gas, flashbangs and smoke are not in yet. A Vaporizer
only fires [lasers](#lasers), and [shields itself](#shield) when it is hurt. A Turbine [lays mines and throws lightning](#mines-lightning-and-a-hot-hull). The
Frigate's cannon [shells the ground](#barrage) below the ship.

## Shooting

`shooting` in an ARC's file sets when it fires and how well it aims. The weapon itself (damage, single shot or burst, bullet
speed and range) comes from the game data. To change how much damage players take, use `damageMultiplier` in
[`player-damage.json`](players.md#damage-and-death).

**To make ARCs easier to fight:** raise `aim.spreadDegrees` or `start.reengageSeconds`.

| Field | Meaning |
| --- | --- |
| `start.firstDelaySeconds` | Wait before the first burst of a fight, drawn between `min` and `max`. |
| `start.reengageSeconds` | Wait between bursts. |
| `start.sightRequired` | `true`: only starts a burst while it sees its target. |
| `start.maxTiltDegrees` | Doesn't start a burst while tilted more than this. |
| `start.maxFacingDegrees` | Only for a Wasp, a Hornet, a Rocketeer or a Vaporizer: doesn't fire while it faces further away from its target than this, to either side. 180, any direction, when left out. |
| `start.minPitchDegrees`, `start.maxPitchDegrees` | Only for a Wasp, a Hornet, a Rocketeer or a Vaporizer: how far down and up its gun reaches, in degrees from its body; negative is down. Doesn't fire at a target outside this. -90 and 90, any height, when left out. The Rocketeer's launcher hangs below it and reaches from 60 down to 10 up. That of a Vaporizer, 60 down to 30 up, is a guess. |
| `start.minDistance`, `start.maxDistance` | Only starts a burst on a target in this range. The nearest is 0 when left out. |
| `start.holdsPosition` | `true`: stops where it can fire at its target and stays there until it no longer can, instead of going nearer between its bursts. `false` when left out. |
| `timing.windUpExtraSeconds` | Added to the weapon's wind-up. |
| `timing.windDownExtraSeconds` | Added to the weapon's wind-down. |
| `aim.height` | Height above the target's feet it aims at. |
| `aim.spreadDegrees` | How far bullets stray from the aim. 0 is perfect. |
| `aim.trackInBurst` | `true`: aims every shot anew. `false`: the whole burst goes where it first aimed. |
| `aim.stampPerSecond` | Technical: rate of the turret aim's time stamp. It must be 30, the game's own: at any other rate the aim's time runs away from the raid's. |
| `target.radius`, `target.halfHeight` | Size of the capsule around the target that counts as a hit. |
| `audience.bulletEffectRange` | Players this close to the muzzle see the bullets. |
| `audience.impactEffectRange` | Players this close to an impact see it. |
| `grenades.radius` | Only for an ARC whose shells burst into grenades: radius of a grenade, in centimetres. In the game, grenades that lie close together also push each other apart; ARES leaves that out. |
| `grenades.bounciness` | Share of its speed a grenade keeps when it bounces, from 0 to 1. |
| `grenades.friction` | How quickly a grenade slows down along the ground. 0 never does. |
| `missiles.sockets` | Only for an ARC with homing missiles, which fires none without `missiles`, and Raid then warns when it starts: the places on its body they leave from in turn, those whose name starts with this. A Matriarch has four `Head_Dispenser` on her head that point up, and one `Weapon_Launcher` that points ahead. A name she has none of means all of them. |
| `missiles.speed` | How fast they leave, and the fastest they fly until they dive, in centimetres per second, up to 30000. Much faster ones fly past their target. |

A burst always stops when the ARC dies or loses its target or weapon. `interrupt` can also stop it when the target gets out
of sight:

| Field in `interrupt` | Meaning |
| --- | --- |
| `onSightLossInWindUp` | Stop while still winding up. |
| `onSightLossInBurst` | Stop while firing. |
| `sightLossGraceSeconds` | How long the target must be out of sight first. |

A Turret never stops by itself: it fires one burst after the other until something stops it, so keep `onSightLossInBurst`
on for it. `start.reengageSeconds` is then its wait after it was stopped.

A Skulker fires slower the farther its target is, which comes from the game data. Where it shoots from is in
[Shooting and hiding](arc-movement.md#shooting-and-hiding).

A Bastion walks on toward its target while it fires, up to `walking.stopDistance`, or [to where it sees it](arc-movement.md#near-its-target). It stands while its gun winds down, and
starts the next burst `start.reengageSeconds` later. Its gun follows its [head](arc-movement.md#walking), and it fires only
while that points at its target. Its barrel ends three meters ahead of its middle, so it can't hit anyone under it or right
beside it. Once its target is out of sight, or its gun couldn't point at it, for `interrupt.sightLossGraceSeconds`, it stops at
once, without winding down. How far its bullets stray and how fast it notices players are guesses.

A Bombardier lobs one shell at a time in a high arc, so it reaches players behind cover. Under a roof it only reaches one
near the edge. It stops as soon as it sees its target in range and has a way for its shell, and fires
until the target is out of sight or too far away. Its head turns ahead of a target that runs. It doesn't fire at anyone
nearer than `start.minDistance`, which is a guess, and so are its first delay and how fast it notices players. Anyone near
it is pushed away by its [shockwave](#shockwaves-and-long-jumps) instead.

A Bully lobs one shell at a time as well, which bursts in the air into eight small grenades. They bounce and roll before they
go off. How far away its target has to be, how long it waits between two shells and how its grenades bounce come from the
game. It fires while it runs as well as while it stands, and [draws back](arc-movement.md#near-its-target) from players near it, whom
its shells don't reach. That it fires on the run, its first delay and how fast it notices players are guesses.

A Queen lobs three grenades in a row from the launcher on her head, or six when she has four targets or more. They go off
where they land. The first goes to her target, the next ones to her other targets in turn, and each may come down farther off
than the one before, but not close to her. She doesn't have to see her target, but walls and roofs stop her grenades. Grenades,
range and the ten seconds she cools down come from the game. Her first delay, the wait after she has cooled down, that she
walks on meanwhile and that everyone she notices counts as a target are guesses.

A Matriarch fires three homing missiles one after the other at her target, or six when she has four targets or more. They climb,
turn over at the top and dive at the player, faster than they rose, and follow them until a second before they hit. They explode at the
first thing in their way, so a roof or a wall keeps them off, and shooting one makes it explode where it is. She only fires under open
sky and doesn't have to see her target. Damage, reach, flight, number and the pauses between missiles come from the game. How fast the
missiles leave and from where are guesses, and `missiles` sets both. Players see the missiles where
Raid has them, whatever is set there. Guesses too are her range, her first delay and the wait after she has cooled down.

Bullets take time to arrive and drop on the way, so a slow one can be dodged. They hit the first player in their path, not
only the one they were fired at. A Hornet's bolt also stuns: 1 second without shooting, reloading, jumping or using items,
then 3 seconds during which another bolt can't stun.

A Rocketeer fires missiles, which fly straight and explode in the player or on the surface they hit. The explosion hurts
players and other ARCs around it, less the farther they are, and not at all behind cover. Its damage and reach come from the
game data. Raid logs each one as a `raid_arc_missile` event.

Raid logs each burst as a `raid_arc_shot` event, with the shots aimed right at where the target stood.

## Flamethrower

`flame` in `arcs/firefly.json` and `arcs/fireball.json` sets when each uses its flamethrower and how it aims. The flames (length, reach, width)
and the burn come from the game data. Whoever stands in a flame burns, its target or not, and goes on burning for a moment
after they get out of it. Walls stop flames.

A Fireball stops beside its target, opens its armor and throws one long flame, which ends when its target gets out of range.

A dead Fireball leaves fire on the ground: small balls roll away from it, each becomes a flame, and whoever stands in one
burns. How many there are and how long they burn is fixed.

**To make Fireflies easier to fight:** lower `aim.turnRate`, or raise `start.reengageSeconds`.

| Field | Meaning |
| --- | --- |
| `start.firstDelaySeconds` | Wait before the first attack of a fight, drawn between `min` and `max`. |
| `start.reengageSeconds` | Wait between attacks, drawn between `min` and `max`. |
| `start.sightRequired` | `true`: only starts an attack while it sees its target. |
| `start.maxDistance` | Doesn't start an attack on a target farther than this. 0: never attacks. |
| `start.maxTiltDegrees` | Doesn't start an attack while tilted more than this. |
| `timing.windUpExtraSeconds`, `timing.windDownExtraSeconds` | Added to the flamethrower's wind-up and wind-down. |
| `timing.hitDelaySeconds` | Time from the start of a flame until it can burn anyone. |
| `timing.sightLossSeconds` | Stops the attack once it has not seen its target for this long. Left out: never. |
| `aim.height` | Height above the target's feet it aims at. |
| `aim.turnRate` | How fast the flame follows its target, in degrees per second. An estimate. |
| `aim.stampPerSecond` | Technical: rate of the turret aim's time stamp. It must be 30, the game's own: at any other rate the aim's time runs away from the raid's. |
| `target.radius`, `target.halfHeight` | Size of the capsule around a player that a flame must touch. |
| `burn.shieldBypass` | Extra damage each tick of the burn deals past the shield, ten times a second. An estimate, off at 0. |
| `groundFire.ballRadius` | Radius of the balls that spread the fire a dead Fireball leaves, in centimetres. An estimate. |
| `groundFire.pitchDegrees` | How steeply they are thrown up, in degrees, from `min` to `max`. An estimate. |
| `groundFire.bounciness` | Share of its speed a ball keeps when it bounces, from 0 to 1. An estimate. |

## Self-destruct

`selfDestruct` in `arcs/pop.json` sets when a Pop leaps at its target and blows up. The leap goes to where the target is when
it takes off, and it can't steer in the air: step aside and it lands past you, but it still explodes there. The explosion
itself (damage, reach and wind-up) comes from the game data. It hurts players and other ARCs. A Pop shot dead first doesn't
explode.

`selfDestruct` in `arcs/comet.json` is the same without the leap: a Comet stops beside its target and goes off there. Its
blast reaches much farther, and cover that hides only part of a player takes only part of the damage. When it starts is a
guess. Shot dead first, it doesn't explode either.

| Field | Meaning |
| --- | --- |
| `triggerDistance` | It starts when its target is this close. |
| `sensedSeconds` | Only on a target it saw at most this long ago, or heard if it has not seen it yet. |
| `windUpExtraSeconds` | Added to the explosion's wind-up. Raise it to leave players more time. |
| `leap.forwardSpeed`, `leap.upSpeed` | How far and how high it leaps (cm/s). It leaps about twice as high as in the original game. Leave `leap` out and it stops beside its target instead. |
| `leap.startSeconds` | Time from the leap to the start of the wind-up. |
| `carryOnWithoutTarget` | `true`: once started, it explodes even if its target gets away. `false`: it stops, and may start again. |

Raid logs each leap as a `raid_arc_leap` event: whether it took off, how fast, how high and how far.

## Charging

`ram` in `arcs/comet.json` sets when a Comet charges. Once each time it goes into combat it stops, faces its target and winds
up, then rolls straight at where the target is and on past it. It can't steer on the way, so step aside. It hits harder the
faster it is. How long it winds up, how long it charges and the damage come from the game data. The values here are guesses.

`ram` in `arcs/surveyor.json` is the same for a Surveyor, which has no other attack: it charges again and again, and rolls
away from its target in between, or when its target is too close to charge at. Its `minDistance` and `maxDistance` are the
game's own; its other values are guesses.

`ram` in `arcs/bully.json` is for a Bully, which runs at its target and about 20 metres past it. It hits nobody by charging,
but everyone within five metres of it burns, and its body and legs [hurt](#walking-into-players) whom it runs over. When it
charges is a guess.

| Field | Meaning |
| --- | --- |
| `minDistance`, `maxDistance` | It charges at a target it sees in this range, with nothing in the way. |
| `gait` | `speed`, and the most `acceleration` and `braking` (cm/s²) of the charge. It brakes for walls and ledges. Only for a rolling ARC: a walking one charges at its `chaseSpeed`. |
| `repeats` | Optional, `true`: it charges again each time it has wound down, not just once per fight. |
| `restSeconds` | Optional: how long after it has wound down it charges again at the earliest. |
| `awayDistance` | Optional, only for a rolling ARC: how far from its target it goes after a charge, and when its target is nearer than `minDistance`, on about the same height. With no way that far it goes as far as it can; with none beyond `minDistance` it goes after its target. Left out: it goes after its target. |

Raid logs each charge as a `raid_arc_ram` event, with how many players it hit.

## Shrapnel

`shrapnel` in `arcs/shredder.json` sets when a Shredder throws shrapnel. It does so once its target is near enough, and again
each time it has wound down. The fragments fly out to all sides in waves and hit players in their way, and each wave comes
with a shockwave that hurts whoever is close. Timing, fragments and damage come from the game data. Cover stops both.

**To make Shredders easier to fight:** lower `maxDistance`, or `chaseSpeed` in its [`crawling`](arc-movement.md#crawling).

| Field | Meaning |
| --- | --- |
| `maxDistance` | It throws at a target this close. |
| `sensedSeconds` | Only at a target it sensed at most this long ago. |
| `target.middleHeight`, `target.radius`, `target.halfHeight` | The capsule around a player that a fragment must hit: height of its middle above their feet, and its size. |
| `bulletEffectRange`, `impactEffectRange` | Players this close to it see the fragments, and this close to an impact see that. |

Raid logs each throw as a `raid_arc_shrapnel` event.

## Barrage

`arcs/frigatecannon.json` is the cannon of the Frigate, which the ARC Frigate map condition brings. Once the ship has come
down, the cannon lays a grid of 16 places over the players it finds below, marks them one after the other, then fires a shell at
each. It finds players who are 15 to 60 degrees below it and at most 200 m away, outdoors and in its sight; it needs no
awareness of them, so its `awareness` is empty. The grid stays where it was laid: whoever leaves it gets away. Places, timing,
range and damage come from the game data.

Which players it fires at when several groups are in the open isn't known. ARES takes the largest, and of two that are as
large the nearer.

| Field | Meaning |
| --- | --- |
| `barrage.target.middleHeight`, `barrage.target.radius`, `barrage.target.halfHeight` | The capsule around a player that a shell bursts on when it hits them on its way: height of its middle above their feet, and its size. |

Raid logs each barrage as a `raid_arc_barrage` event, and each shell that explodes as a `raid_arc_missile` event.

## Shotgun

`shotgun` in `arcs/bully.json` sets when a Bully fires the shotgun on its head, which it has next to its launcher. It does so
once its target is near enough, and again each time it has cooled down, also while it walks. It fires where its head points
by then. Its 25 pellets spread over a wide ellipse, but the game sees to it that a few of them hit: up to five at a player
right in front of it, two or three at one 30 m away. Timing, spread and damage come from the game data. Cover stops pellets.
The size of a player and who sees the pellets are those of its [`shooting`](#shooting).

| Field | Meaning |
| --- | --- |
| `maxDistance` | It fires at a target this close. |
| `sensedSeconds` | Only at a target it sensed at most this long ago. |

Raid logs each shot as a `raid_arc_shotgun` event.

## Walking into players

With `bodyHits` in `arcs/leaper.json`, `arcs/bastion.json`, `arcs/bombardier.json` and `arcs/bully.json`, the body and the
legs of an ARC that walks hurt and push players they run into. The faster the part that hits moves, the more it does: a leg
that stands does nothing. Only a Bully hurts much (17 at full speed): a Leaper and a Bastion hardly do, and a Bombardier only
pushes. After that no walking ARC's body hits the player
again for a moment. Damage, speeds, that moment and the shapes of the parts come from the game data. That a jumping Leaper
hits nobody on its way is a guess, and so is that an ARC leaves a player who stands on it alone.

**To make them harmless to walk under:** leave `bodyHits` out.

| Field | Meaning |
| --- | --- |
| `touchDistance` | How near a player counts as touched, in centimetres. A guess. |

## Throwing players off

`throwOff` in `arcs/bully.json`, `arcs/skulker.json`, `arcs/bastion.json` and `arcs/bombardier.json`: a player who stays on
top of one of these for long enough is thrown off. A Bully and a Skulker push everyone on them away at once. A Bastion and a
Bombardier shake their head and fling them off to its right halfway through; they only do so in a fight, and not while their
gun cools down. It does no damage by itself, but the fall may. Players who are down stay where they are.

The times, the push, the shake and how hard it flings come from the game data. How ARES knows that a player stands on an ARC,
with `reach`, is a guess, so it may miss one or take one beside it for one on it. The Queen and the Matriarch don't throw
players off yet.

**To let players ride along:** leave `throwOff` out.

| Field | Meaning |
| --- | --- |
| `onTopSeconds` | How long a player is on it before it throws them off. |
| `onTopDamage` | Optional: it also does once a player on it did this much damage to its body. |
| `forgetSeconds` | A player who is off it for this long starts anew. |
| `combatOnly` | `true`: only while it fights a target. `false` when left out. |
| `waitsForGun` | `true`: not while its gun cools down. `false` when left out. |
| `windUpSeconds`, `windDownSeconds` | Time before it, and after. |
| `reach` | How far from its middle a player can be, seen from above, and still be on it, in centimetres. A guess. |
| `push` | How hard it pushes everyone on it away: `verySmall`, `small`, `medium`, `heavy` or `veryHeavy`. It needs either this or `shake`. |
| `shake.delaySeconds`, `shake.seconds` | How long after its wind-up its head starts to shake, and for how long. |
| `shake.degrees` | How far its head rolls to each side. |
| `shake.throwSpeed`, `shake.throwRise` | How fast it flings players to the side and up, in centimetres per second. Together at most 2500. |

Raid logs each time as a `raid_arc_throw_off` event.

## Jumping at players

`pounce` in `arcs/tick.json` sets when a Tick jumps at its target, from its ceiling or from the ground, and how it holds on to
the player it lands on. It can't steer in the air. Holding on, it slows the player down and bites them, until it is destroyed,
the player does a dodge roll or goes down, or its time is up. The bites and the slowing are the original game's, and can't be
changed here.

**To make Ticks easier to fight:** lower `maxDistance` or `grab.maxSeconds`, or raise `windUpSeconds`.

| Field | Meaning |
| --- | --- |
| `minDistance`, `maxDistance` | It jumps at a target in this range. |
| `sensedSeconds` | Only at a target it sensed at most this long ago. |
| `windUpSeconds` | Time from its warning to the jump. |
| `windDownSeconds` | Time after it landed before it can jump again. |
| `climbWindDownSeconds` | The same after a climb or a drop. |
| `dropSeconds` | On its ceiling, it drops to the ground when it couldn't jump at its target for this long. |
| `flightSeconds` | How long a jump should take, within the speeds below. |
| `minSpeed`, `maxSpeed` | Slowest and fastest it takes off. |
| `maxAngle` | Farthest from its own up it takes off, in degrees. |
| `targetHeight` | How far above its target's feet it aims. |
| `grab.reach` | How near to a player's body it must pass to grab them. |
| `grab.playerRadius`, `grab.playerHeight` | Size of a player's body for that. |
| `grab.holdHeight`, `grab.holdDistance` | Where it holds on: height above the player's feet, and distance from the middle of their body. |
| `grab.maxSeconds` | It lets go after this long. |
| `grab.letGoSpeed` | How fast it is thrown off as it lets go. |

## Shockwaves and long jumps

A Leaper has two attacks. Near its target it stops, winds up and lets out a shockwave. Farther away it jumps, high and then
hard down onto where its target will be, and hurts everyone near where it lands. It can't steer in the air. Damage, reach and
wind-up come from the game data. When it attacks is set here, and derived from how the original game weighs its attacks.

A Bombardier only has the shockwave. It stops and warns for three seconds, then pushes everyone near it away.

A Queen has one too. It takes up to 200 off a shield, hurts nobody's health, and stuns for three seconds. Then three
seconds pass before anyone can be stunned again. She uses one attack at a time, so no shockwave comes during her grenades.

`shockwaves` in `arcs/leaper.json`, `arcs/bombardier.json` and `arcs/queen.json` has an entry for each shockwave the ARC uses
by itself:

| Field | Meaning |
| --- | --- |
| `capability` | The game's number for the shockwave. Leave it. |
| `maxDistance` | It starts when its target is this close. |
| `sensedSeconds` | Only for a target it sensed at most this long ago. |
| `againSeconds` | It waits this long after one before the next. No wait when left out. The Queen's is a guess. |
| `windUpExtraSeconds`, `windDownExtraSeconds` | Added to its wind-up and wind-down. Nothing when left out. |

`jump` sets when it jumps:

| Field | Meaning |
| --- | --- |
| `attack.minDistance`, `attack.maxDistance` | It jumps at a target in this range. |
| `attack.sensedSeconds` | Only at a target it sensed at most this long ago. |
| `gap` | The same for a jump to a target it would have to go a long way around for, or can't walk to. |
| `gapDetour` | How many times longer than the straight line its way must be for that. |
| `combatSeconds` | It fights this long before its first jump. |
| `afterShockwaveSeconds` | It doesn't jump at a target this soon after a shockwave. |
| `maxTilt` | It doesn't jump while its body is tilted more than this. |
| `windUpExtraSeconds`, `windDownExtraSeconds` | Added to a jump's wind-up and wind-down. Nothing when left out. |
| `stuck.distance`, `stuck.seconds` | It is stuck when it wants to go somewhere and stays within this distance for this long. It then jumps to some place around it, rather to one it can walk on from. With legs lost the distance is shorter, and without any it is never stuck. |
| `stuck.jumps` | After this many such jumps without getting free, it blows itself up. A guess. |
| `stuck.freeSeconds` | Once it hasn't been stuck for this long, it counts from none again. A guess. |

**To make Leapers easier to fight:** lower `attack.maxDistance`, or raise `combatSeconds`.

Raid logs each shockwave as a `raid_arc_shockwave` event and each landing as a `raid_arc_jump` event.

## Lasers

A Queen has three lasers in her head and uses one at a time, instead of her grenades. She aims for a while first, and then a
beam comes out for a few seconds:

- one that follows its target, slower than a player sprints,
- one that sweeps from one side of its target to the other,
- one that fires eight short beams in a row, each a little off its target.

A beam that follows or sweeps hurts whoever it touches ten times a second, and the ground it runs over glows and burns for a few
seconds: whoever stands there catches fire. Each short beam hits a player once. A beam ends at the first thing in its way, so
cover helps, and the cover of her core opens for a laser.
Aiming, damage, width, reach and speed come from the game data, and so does [when she uses which](#stomping). Of `lasers` in
`arcs/queen.json`, only `aimDegrees`, `spreadDegrees` and which lasers are in `choices` count. The scores and the seconds are for
game data from an older version, which lacks that: each laser and her grenades then get a score, and the highest wins.

A Vaporizer has one barrel under its nose and fires three lasers from it, one at a time, while it flies on:

- one that goes after its target for five seconds, hurts ten times a second and leaves the ground burning,
- a few short beams, a different number each time, at a target that is far away,
- Dead Eye: with two or more players ahead of it, it marks up to nine of them one after the other and then fires once at each, in
  the same order. It misses who runs, slides or rolls across its line of fire.

Damage, width, times and distances come from the game data, and the scores and seconds of `lasers` in `arcs/vaporizer.json` from the
game. Guesses are how hard a beam pushes it back, and that the speed of the two doesn't matter for which laser it picks.

**To take one of her or its lasers away:** delete its entry in `choices`, or `deadEye`.

| Field | Meaning |
| --- | --- |
| `leastScore` | It fires no laser with a lower score. A guess for the Queen. |
| `combatSeconds` | The scores reach their full height once it has fought for this long. |
| `startSeconds` | Optional: it fires no laser before it has fought for this long. |
| `againSeconds` | The score of an attack reaches its full height this long after it was last used. |
| `aimDegrees` | The Queen only starts a laser while her head points this near to her target. A guess. A Vaporizer goes by `start.maxFacingDegrees` of its [`shooting`](#shooting). |
| `spreadDegrees` | How far off its target each of several short beams may go. A guess. |
| `grenades` | Optional: the score of her grenades by the distance of her target: a list of `distance` and `score`, from 0 to 1. Between two entries it changes evenly. |
| `choices.….capability` | The game's number for the laser. Queen: 0 follows, 3 sweeps, 5 is the one with eight beams. Vaporizer: 0 follows, 1 is the one with short beams. |
| `choices.….scores` | Its score by distance, as for the grenades. |
| `choices.….maxUpAngle` | Optional: it isn't used on a target this far above the head, in degrees. |
| `choices.….leastScore` | Optional: another `leastScore` for this laser. |
| `deadEye` | Optional, only for a Vaporizer: `againSeconds`, `scores` and `leastScore` of Dead Eye. How many players it takes comes from the game data. |
| `recoilSpeed` | Optional, only for a Vaporizer: how fast each short beam pushes it back, in centimetres per second. A guess. |

Raid logs each laser as a `raid_arc_laser` event.

## Shield

While she fights, a Matriarch puts up a dome around herself for 20 seconds, over and over. What players shoot or launch at it
from outside ends there. It doesn't stop players: whoever walks in shoots her from inside, where the cover of her core is open
as long as the dome is up. She walks and attacks on meanwhile. An electric shock takes it down at once, and so
does a leg that breaks.

`shield` in `arcs/matriarch.json` sets when and for how long. All of it comes from the game except `combatSeconds` and
`sensedSeconds`, which are estimates.

**To fight her without it:** leave `shield` out. Her core then only opens while she is stunned.

| Field | Meaning |
| --- | --- |
| `windUpSeconds` | Time from her warning until the dome is up. |
| `seconds` | How long it stays. |
| `windDownSeconds` | Time after it before she can put it up again. |
| `combatSeconds` | She fights this long before she does it for the first time. |
| `sensedSeconds` | Only while she sensed her target at most this long ago. |
| `radius`, `height` | Size of the dome, and how far above her body its middle is, in centimetres. Players see the original size whatever is set here. |

A Vaporizer puts its dome up by itself, when it loses much health at once or when something thrown or launched comes near. It stops
shots, launched rounds and grenades, takes twenty of them, and each makes it last a little longer. No laser is fired while it is up, and
it doesn't go up during Dead Eye. So either wait for it to end, or break it with many quick hits.

`reactiveShield` in `arcs/vaporizer.json` sets how it works. All of it comes from the game except `objectDistance`. That
`damageShare` is a share of the health of its body is a guess too.

A Reclaimer has one too, in `arcs/reclaimer.json`. It also goes up when somebody [breaches it](arc-movement.md#docking-at-the-frigate) or
it takes off in a hurry.

**To fight it without a dome:** leave `reactiveShield` out.

| Field | Meaning |
| --- | --- |
| `hits` | How many hits it takes. |
| `leastHits` | It only goes up with at least this many left. |
| `refillSeconds` | While it is down, one hit comes back in this time. |
| `seconds`, `hitSeconds`, `mostSeconds` | How long it stays, how much longer for each hit, and how long at most. |
| `timeOutHits` | How many hits it loses when its time is over. |
| `cooldownSeconds` | Time after it went down before it can go up again. |
| `damageShare`, `damageSeconds` | It goes up after losing this share of its health, from 0 to 1, within that time. |
| `objectDistance`, `objectSpeed` | It goes up when something thrown or launched is this near to the dome, in centimetres, and at least this fast, in centimetres per second. |
| `radius` | Size of the dome, in centimetres. Players see the original size whatever is set here. |
| `height` | How far its middle is above the ARC's own place, in centimetres. Left out, 0. |

Raid logs each time it goes up or down as a `raid_arc_shield` event.

## Mines, lightning and a hot hull

A Turbine has no gun. It has these instead:

- **Lightning.** At a target 15 to 150 metres away it throws a pod up from its head, after two seconds of warning. The pod bursts
  into four seekers that fly to its target and around it. Each leaves a trail, and two and a half seconds later lightning runs along
  all of it: 50 shock damage and a short stun, half as much again at its end. So don't stand still, and keep off the trails.
- **Mines.** Before it lands it lays thirty around itself. A mine feels who moves fast within 11 metres and blows up a second after it
  has had enough, so crouch past it, or shoot it. What is left blows up 20 to 40 seconds after the Turbine took off or died.
- **Shock.** While it stands it pushes away everybody within 20 metres, every 21 seconds, after ten seconds of warning. That hurts no one.
- **Hot hull.** Whoever stands on top of it burns after three seconds, for twenty seconds. It also takes off at once then.
- **Alert.** It tells the ARCs within 250 metres whom it knows of.

Damage, numbers, distances and times come from the game data. `hazards` in `arcs/turbine.json` sets the little that is left.
An ARC without lightning, such as the Reclaimer, leaves `strike` and the two ranges out:

| Field | Meaning |
| --- | --- |
| `strike.sensedSeconds` | It only throws a pod at a target it sensed at most this long ago. |
| `strike.podRadius`, `strike.seekerRadius` | Size of the pod and the seekers when they hit something, in centimetres. A guess. |
| `strike.avoidDistance` | A seeker steers around what is less than this ahead. |
| `strike.reachedDistance`, `strike.stopDistance` | It only falls once it was this near to where it goes, and stays where it hits something this near to it. |
| `strike.targetHeight` | How far above a target's feet it aims. |
| `alert.againSeconds`, `alert.awareness` | It alerts others at most this often, and how much they then know, as in [ARC awareness](arc-awareness.md). |
| `bulletEffectRange`, `impactEffectRange` | How far away players are sent the mines it throws and where they land, in centimetres. |

Guesses are how sharply a seeker turns, how high a pod bounces, that the stun of the lightning lasts as long for other ARCs as that of a
Jolt Mine, that walls stop the shock, and that other ARCs set the mines off when they touch them.

Raid logs each pod as `raid_arc_strike`, each time it lays mines as `raid_arc_mines`, each mine that blows up and each trail as
`raid_arc_hazard`, each shock as `raid_arc_thump`, each take-off as `raid_arc_takeoff`, and each alert as `raid_arc_network_alert`.

## Stomping

A Queen or a Matriarch stops, raises the front foot nearest its target high up and brings it down on them. The foot follows
the target until shortly before that. Everyone around it is hurt, less the farther away they are, and whoever is right under it is
thrown away. She then stands two seconds before she takes the foot back. When her target is farther away than her leg reaches, the
foot comes down as near to it as it can, but not through a wall or a roof. She needs both front feet for it: with either shot off
she never stomps again. Damage, reach and times come from
the game data. How long she takes to put the foot back, and that it hurts no one on that way, are guesses.

A Queen and a Matriarch choose between all their attacks and moves: each gets a score by how far away their target is, how long they
have fought, when they last used it and more, and the highest wins. They then see it through before they choose again. The scores
come from the game data, so these fields of `stomp` do nothing for them, and neither do `maxDistance`, `sensedSeconds` and
`againSeconds` of the Queen's [shockwave](#shockwaves-and-long-jumps) and the scores and seconds of her [lasers](#lasers):

| Field in `stomp` | Meaning |
| --- | --- |
| `maxDistance` | How far her target may be from the foot, in centimetres. Her leg must reach there too, so more than this changes nothing. |
| `sensedSeconds` | Only for a target she sensed at most this long ago. |
| `againSeconds` | She waits this long after a stomp before the next. A guess. |

With game data from an older version neither of them stomps, and the scores are not there: the fields above count again then. Raid
warns about that when it starts.

Raid logs each stomp as a `raid_arc_stomp` event.

## Trampling

A foot of the Queen or the Matriarch that comes down hurts and pushes everyone near it, less the farther away they are. A foot on its way hits a
player it meets, harder the faster it is; after that her feet spare that player for two seconds. Damage, reach and strength
come from the game data. It counts even while she only walks past. Nobody behind a wall is hurt;
for a foot on its way that is a guess.

| Field in `trample` | Meaning |
| --- | --- |
| `originHeight` | How far above the ground under the foot the blow starts, in centimetres; 50 as in the original game. |

Without `trample` her feet hurt no one, except when she stomps.

## Calling others in

`reinforcement` in `arcs/snitch.json` sets how a Snitch works. It flies high and sweeps the ground with its scanner, and sees
only where the scanner points. Once it fights a player it alerts the ARCs around them. Close enough under open sky it stops,
calls and shoots up into the sky for good, and a few seconds later a group [drops in](arc-population.md#arrival) below. Shoot
it down before the call is out and
nobody comes. Without its head it can't alert, but it still calls.

`reinforcement` in `arcs/spotter.json` is a Spotter's. It alerts the ARCs around its target for as long as it sees it, and
never calls: it has no `call` and no `arrival`. It accompanies stronger ARCs, and flies away for good once it fights without
them, so one placed by itself leaves at the first fight.

`backup` in `arcs/bombardier.json` and `arcs/matriarch.json` is how these two call others to their side. They do so once they
fight, and go on fighting meanwhile. A Bombardier needs its head for it and calls two Spotters, which appear around it and leave as
soon as it is dead. When both were destroyed it calls two more after a while.

A Matriarch has three calls. Of those that are due she uses the one she has not used for the longest time, `mobility` first. What
they bring lands 50 m from her toward her target, on open ground and never within 10 m of where a player is when the call goes
out; one that finds no room does not come. Those that landed stay when she is dead, except her Spotters, which leave, and those
still on their way do not come. When few enough of all she called are left, she calls again. A stun breaks off a call that is not
out yet, and so does losing her target.

| Call | From | Brings | With her target 150 m away or more |
| --- | --- | --- | --- |
| `mobility` | the start of the fight | a Leaper, three Fireballs, two Hornets | three Wasps, two Hornets, a Rocketeer |
| `closeRange` | 10 seconds | a Bastion, three Wasps, six Ticks | six Wasps, a Rocketeer |
| `intimidating` | 30 seconds | a Bastion, a Rocketeer, a Leaper, a Bombardier | two Rocketeers, a Bombardier, two Spotters |

Whom a call brings, its times and how dangerous those left may be are from the game's files. Guesses are how the ARCs arrive and the 10 m they keep from players, that
the pause after a Matriarch's call counts for all three, that only ARCs she called herself count, and that she calls as soon as she
may. A fourth call the game has for her is not in: nothing in her files ever chooses it.

**To turn calls off:** set `call.callsPerArc` to 0, or leave out `backup`. **To leave players more time:** raise `call.holdSeconds` or
`call.windUpSeconds`.

| Field | Meaning |
| --- | --- |
| `roamRadius` | How far a Snitch placed by command, and the ARCs it calls, wander around while idle. |
| `scan.coneAngle` | How far ahead it scans, as an angle from straight down. |
| `scan.degreesPerSecond` | How fast the scan goes around its circle. |
| `scan.circles`, `scan.circleSize` | How many sizes of circle it goes through, and how much each adds. |
| `scan.response` | How fast the scanner turns to a new point. |
| `scan.stampPerSecond` | Technical: rate of the aim's time stamp. Leave it. |
| `alert.windUpSeconds`, `alert.windDownSeconds` | Time before an alert goes out, and after. |
| `alert.repeatSeconds` | Time from one alert to the next, drawn between `min` and `max`. |
| `alert.range` | ARCs this close to the player hear the alert. |
| `alert.awareness` | How aware of the player it makes them, up to 255. |
| `alert.alertsBeforeCall` | Alerts it sends before it calls. |
| `alert.maxTargetDistance` | Optional: it alerts only to a target this close. |
| `alert.needsSight` | Optional, `true`: it alerts only while it sees its target. |
| `call`, `arrival` | Leave both out for an ARC that never calls. |
| `call.callsPerArc` | Calls one Snitch makes. |
| `call.maxTargetDistance` | It calls only on a player this close, measured level. |
| `call.sensedSeconds` | Only on a player it saw or heard at most this long ago. |
| `call.needsOpenSky` | `true`: only with nothing above it. |
| `call.holdSeconds` | Time it hovers in place before the call. |
| `call.windUpSeconds`, `call.windDownSeconds` | Time before the call goes out, and after. |
| `arrival.delaySeconds` | Time from the call to each ARC's arrival, while its smoke trail falls, drawn between `min` and `max`. |
| `arrival.spacing`, `arrival.height` | Distance between the places they arrive at, and the height of flying ones above the ground. |
| `arrival.awareness` | How aware of the player they arrive. |
| `arrival.groups` | The groups a call can bring: a `weight` and how many of each ARC, by name. |
| `leave.hoverSpeed` | Which of its `speeds` it flies up at once the call is out: `verySlow`, `slow`, `normal`, `fast` or `veryFast`. |
| `leave.height` | How high it flies before it is gone. |
| `leave.maxSeconds` | It is gone after this long at the latest. |
| `leave.groupThreat` | Optional: it also leaves when it fights while the other ARCs of its group are together at most this dangerous. |

| Field in `backup` | Meaning |
| --- | --- |
| `windUpSeconds`, `windDownSeconds` | Time before a call goes out, and after. |
| `roamRadius` | How far around it the ARCs it calls wander while idle. Flying ones come along when it walks on. |
| `mostThreat` | How dangerous those left of all it called may be together for it to call again. The game rates each ARC: a Tick 2, a Spotter 5, a Fireball 6, a Wasp 8, a Hornet 14, a Leaper or a Bombardier 50, a Bastion 55, a Rocketeer 60. |
| `farDistance` | Only with `farGroups`: from which distance to its target on a call brings those. |
| `arrival` | The same as above, without `groups`. |
| `arrival.towardTarget` | Optional: they arrive this far from it toward its target instead of around it. Such a call breaks off when the target is lost before it is out. |
| `calls` | Its calls by name: `spotters` for a Bombardier; `mobility`, `closeRange` and `intimidating` for a Matriarch. It never uses one you leave out. |
| `calls.….firstSeconds` | How long it fights before it may use this call. |
| `calls.….groups`, `calls.….farGroups` | The groups the call can bring, as in `arrival.groups` above, and those it brings to a target far away. |
| `calls.….againSeconds` | Time it waits with this call once few enough of those it called are left. |
| `calls.….sameAgainSeconds` | Optional: time it waits on top of that when it used this call before. |
| `calls.….pauseSeconds` | Optional: time after this call before it calls again at all. |
| `calls.….mostOwnThreat` | Optional: how dangerous those left of the ones this call brought may be together for it to use the call again. |

What clients see of a finished call, `alertsBeforeCall`, `arrival.height`, `leave.height` and `leave.maxSeconds` are estimates. Raid logs each
alert, call and arrival as a `raid_arc_call` event.

## Damage to ARCs

`arc-damage.json` holds the damage rules the game files lack. Every ARC part belongs to a resistance group: `normal`,
`armor`, `sturdy`, `weak`, `critical` or `fragile`.

| Field | Meaning |
| --- | --- |
| `resistances` | Share of `physical`, `fire`, `electric` and `melee` damage each group ignores. 0.6 blocks 60 %, −0.5 adds 50 %. |
| `explosive` | Explosive resistance, worked out from the physical one: `1 − (1 − physical × factor) × scale`. |
| `propagation` | Share of a part's damage passed on to the `frame` and to the `parent` part, per group. |
| `preferParentPropagation` | The same, for parts the game marks as preferring their parent. Armor keeps its own values. |
| `ineffectiveShare` | A hit counts as ineffective when at most this share of its damage gets through. |
| `maxFalloff` | Highest multiplier a firearm's distance curve can give. |
| `largeArcBlastShare` | Share of an explosion's damage that an ARC larger than the blast takes, on its frame. An estimate: at 0.7, a Rocketeer takes 10 Hullcracker rounds. A Turbine counts as larger than every blast up to 9 m. Smaller ARCs take the full damage on every part. Large walking ARCs don't use it: see [Explosions on large walking ARCs](#explosions-on-large-walking-arcs). |
| `meleeFrameShare` | Share of a melee hit's damage that an ARC's frame takes, before its `melee` resistance. An estimate: the server does not know which part the weapon struck. |

Per ARC, `damage` in its own file:

| Field | Meaning |
| --- | --- |
| `collisionDamage` | Frame damage from crashing, by how hard: `verySmall` to `veryHeavy`. |
| `stuckSelfDestructSeconds` | A broken ARC stuck on the ground destroys itself after this long. |
| `upsideDownSelfDestructSeconds` | The same for an ARC lying upside down. |

### Explosions on large walking ARCs

A grenade, a mine, a launcher round or a lightning strike hurts a Leaper, Bastion, Bombardier, Bully, Queen or Matriarch where
it goes off, not everywhere at once. This comes from the game's own files and has no settings:

- The blast sends 15 lines to points on the parts within its radius, more of them to the nearer parts. Several ARCs in the same
  blast share 20 lines.
- The first part a line meets takes its share of the damage. So a part shields the ones behind it, which take very little, and a
  wall shields them all.
- The nearest part takes up to half as much again for its lines, but never more than the full damage. All parts together take
  about one to two times the damage, however many there are.
- Parts out of the radius take nothing themselves. Hurt parts still pass damage on, as `propagation` says.

With game data extracted before it had those points, each part's middle stands in for them. What ARCs do to each other with their
own explosions still counts for the whole ARC.

## Staggering

`staggers` in `arcs/bastion.json`, `arcs/bombardier.json`, `arcs/bully.json`, `arcs/queen.json` and `arcs/matriarch.json`: when
a player breaks one of these parts, the ARC staggers. It stands still, drops the attack it was in and starts no other until it
is over. It keeps its target meanwhile. The heads of a Bastion, a Bombardier and a Bully hang to one side, and a Queen and a
Matriarch have an animation for it.

A Bastion and a Bombardier stagger for 8 seconds when the weak point of the head breaks, for 6 when a leg's joint does and
for 3 when the upper half of a leg does. A Bully staggers for a second when it loses any half of a leg, a Queen and a Matriarch for 5
seconds in a fight. The parts and the times come from the game's own files. A shot at the open core of a Queen or a Matriarch
doesn't make her stagger yet.

**To make them never stagger:** leave `staggers` out.

The first entry that fits the part counts.

| Field | Meaning |
| --- | --- |
| `partTags` | Which parts: those with all of these tags in the game data. |
| `seconds` | How long it staggers. |
| `again` | `true`: also while it staggers already, from the start. `false`, the default: such a part changes nothing then. |
| `combatOnly` | `true`: only while it fights. `false` when left out. |

## Bullet force

`bullet-impacts.json` sets how hard each firearm's bullets push an ARC. It doesn't change damage.

| Field | Meaning |
| --- | --- |
| `firearms` | Force by firearm technical name: `verySmall`, `small`, `medium`, `heavy`, `veryHeavy` or `none`. A variant uses its base gun's force unless it is listed itself. Names must exist in the game data. |
| `default` | Force of any other firearm. |

How much an ARC reacts to each force, and how many hits a second push it, are
[`physics.hitMultipliers` and `physics.hitsPerSecond`](arc-movement.md#reaction-to-hits) in its own file.
